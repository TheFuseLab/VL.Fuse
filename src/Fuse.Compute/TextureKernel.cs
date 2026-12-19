using System;
using Fuse.compute;
using Fuse.ComputeSystem;
using Stride.Graphics;
using Stride.Rendering;
using VL.Core;
using VL.Core.Import;
using VL.Model;
using VL.Stride.Rendering.ComputeEffect;

[assembly: ImportType(typeof(TextureKernel), Category = "Fuse.Compute.Experimental")]
[assembly: ImportType(typeof(ITextureStageHost), Category = "Fuse.Compute.Experimental")]

namespace Fuse.compute;

/// <summary>VL owns the named textures and the group's ticket sequence.</summary>
public interface ITextureStageHost
{
    void NextTicket(out int ticket);
    void DeclareField(IAttribute attribute);
    void GetTexture(string key, out Texture texture);
    /// <summary>Read the inactive side of a double-buffered field without publishing it.</summary>
    void GetTexturePartner(string key, out Texture texture);
    void SwapTextures(string key);
}

/// <summary>Execute an editable graph on the texture resource supplied by a VL stage group.</summary>
[ProcessNode(HasStateOutput = true, FragmentSelection = FragmentSelection.Explicit)]
public sealed class TextureKernel : IDisposable
{
    private readonly NodeContext _context;
    private readonly KernelDispatcher _dispatcher = new();
    private ITextureStageHost _host;
    private ComputeStageSource _source;
    private float _frameDelta;
    private TextureFields _fields;
    private VLComputeEffectShader _effect;
    private string _shader = string.Empty;
    private bool _fullWrite;
    private int _ticket;
    private long _generation;
    private bool _disposed;

    [Fragment(Order = 0)]
    public TextureKernel([Pin(Visibility = PinVisibility.Hidden)] NodeContext nodeContext) => _context = nodeContext;

    [Fragment(Order = 1)]
    public void Update(ComputeStageSource source, ITextureStageHost host, out int ticket,
        out bool enabled, out string name, out string lastError, out string shaderCode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(host);
        if (!ReferenceEquals(_host, host) || source.NeedsRebuild(_source))
        {
            var next = source.Graph == null ? null : new TextureFields(source);
            Release();
            _fields = next;
            _host = host;
            host.NextTicket(out _ticket);
        }
        _source = source;
        _frameDelta = (float)(VL.Lib.Animation.Clocks.FrameClock?.TimeDifference ?? 0);
        ticket = _ticket;
        enabled = source.Enabled && source.Graph != null;
        name = source.Name ?? string.Empty;
        lastError = _effect?.LastError ?? string.Empty;
        shaderCode = _shader;
        if (source.Diagnostics is { } diagnostics)
        {
            diagnostics.LastError = lastError;
            diagnostics.ShaderCode = shaderCode;
        }
    }

    public void Declare() => _fields?.Declare(_host);

    public void Bind()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Release();
        if (_fields == null) return;
        try
        {
            _generation = ResourceRegistry.GenerationOf(_host);
            _fields.Bind(_context, _host, (graph, plan) =>
            {
                _dispatcher.Groups = plan.Groups;
                _effect = _dispatcher.Compile(_context, graph, _source.EffectName,
                    plan.Threads, out _shader);
                _fullWrite = _fields.ReachesStores && TextureWriteCoverage.HasNoEarlyExit(_shader);
            });
            if (_generation != ResourceRegistry.GenerationOf(_host))
                throw new InvalidOperationException("The texture allocation changed during binding.");
        }
        catch
        {
            Release();
            throw;
        }
    }

    public void Dispatch(RenderDrawContext context)
    {
        if (_effect == null || !_source.Enabled) return;
        for (var i = 0; i < _source.IterationCount; ++i)
        {
            DispatchOnce(context, i);
            if (!string.IsNullOrEmpty(_effect.LastError)) break;
        }
    }

    private void DispatchOnce(RenderDrawContext context, int iteration)
    {
        // The VL provider can replace its textures without changing the group ticket.
        if (_generation != ResourceRegistry.GenerationOf(_host) || !Prepare(context))
        {
            Bind();
            if (!Prepare(context))
            {
                Release();
                throw new InvalidOperationException("The texture resource changed during binding.");
            }
        }
        _fields.SetDispatchGlobals(iteration, _frameDelta);
        _fields.Renderers.Before(context);
        _effect.Draw(context);
        if (!string.IsNullOrEmpty(_effect.LastError)) return;
        _fields.Publish(_host);
        _fields.Renderers.After(context);
    }

    private bool Prepare(RenderDrawContext context) => _fields.TryPrepare(_host, context.CommandList,
        _source.MustPreserveTextureContents(_fullWrite));

    private void Release()
    {
        _fullWrite = false;
        _effect?.Dispose();
        _effect = null;
        _fields?.Release();
        _shader = string.Empty;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Release();
    }
}
