using System;
using System.Collections.Generic;
using Fuse.compute;
using NUnit.Framework;
using Stride.Core.Mathematics;
using Stride.Rendering;
using VL.Lib.Collections;

namespace PatchTests;

[TestFixture]
public class ComputeRuntimeTests
{
    private sealed class Resource(string name, List<string> log) : IResourceBinding, IResourceGeneration
    {
        public long Generation { get; set; }
        public Int3 Size = new(100000, 1, 1);
        public void GetSize(out Int3 size) => size = Size;
        public void Prepare() => log.Add("prepare " + name);
        public void Finish() => log.Add("finish " + name);
    }

    private class Group(List<string> log, params Resource[] resources) : IStageBindings
    {
        public Resource[] Resources = resources;
        public bool FailBuild;
        public Action OnDraw;
        public void ProcessMainResource() => log.Add("resolve");
        public void CollectResources(ResourceRegistry registry)
        {
            foreach (var resource in Resources)
                registry.Register(resource, resource);
        }
        public void HandleAttributes() => log.Add("attributes");
        public void BuildComputeGraph()
        {
            log.Add("build");
            if (FailBuild) throw new InvalidOperationException();
        }
        public void SetPreGraphRenderer() => log.Add("pre");
        public void AddDispatchProvider() => log.Add("dispatch");
        public void DrawStage(RenderDrawContext context)
        {
            log.Add("draw");
            OnDraw?.Invoke();
        }
    }

    private sealed class MutableGroup(List<string> log, Resource resource) : Group(log, resource), IStageRevision
    {
        public int Revision;
        public void GetRevision(out int revision) => revision = Revision;
    }

    private readonly List<string> _log = new();
    private readonly List<IGraphicsRendererBase> _queue = new();
    private ComputeRuntime _runtime;

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _queue.Clear();
        _runtime = new ComputeRuntime(_queue.Add, renderer => _queue.Remove(renderer));
    }

    [TearDown]
    public void TearDown() => _runtime.Dispose();

    private void DrawFrame()
    {
        Assert.That(_queue.Count, Is.EqualTo(1));
        var renderer = _queue[0];
        _queue.Clear();
        renderer.Draw(null);
    }

    [Test]
    public void ReopeningThePatchRebuildsOnceEvenWithAnUnchangedTicket()
    {
        var stage = new MutableGroup(_log, new Resource("shared", _log));
        var inputs = new IComputeStageInput[] { stage }.ToSpread();
        foreach (var (force, expected) in new[] { (false, true), (false, false), (true, true), (false, false) })
        {
            _runtime.Update(inputs, out _, out var changed, out var count, ticket: 17, force: force);
            Assert.That(changed, Is.EqualTo(expected));
            Assert.That(count, Is.EqualTo(1));
            DrawFrame();
        }
        Assert.That(_log.FindAll(item => item == "build"), Has.Count.EqualTo(2));
    }

    [Test]
    public void ChangesOnAnyStageLinkInvalidateOnceWithoutAnExplicitTicket()
    {
        var buffer = new Resource("shared", _log);
        var first = new MutableGroup(_log, buffer);
        var second = new MutableGroup(_log, buffer);
        bool Run(params IComputeStageInput[] inputs)
        {
            _runtime.Update(inputs.ToSpread(), out _, out var changed, out var count);
            Assert.That(count, Is.EqualTo(1));
            DrawFrame();
            return changed;
        }

        Assert.That(Run(first), Is.True);
        Assert.That(Run(first), Is.False);
        first.Revision++;
        Assert.That(Run(first), Is.True);
        Assert.That(Run(first, second), Is.True);
        Assert.That(Run(first, second), Is.False);
        second.Revision++;
        Assert.That(Run(first, second), Is.True);
        Assert.That(Run(first, second), Is.False);
        // The sum of both tickets stays constant.
        first.Revision++;
        second.Revision--;
        Assert.That(Run(first, second), Is.True);
        Assert.That(Run(first, second), Is.False);
    }

    [Test]
    public void ComputeStagePinsSharePreparationAndDrawInPinOrder()
    {
        var buffer = new Resource("shared", _log);
        var first = new Group(_log, buffer) { OnDraw = () => _log.Add("first") };
        var second = new Group(_log, buffer) { OnDraw = () => _log.Add("second") };
        bool Run(params IComputeStageInput[] pins)
        {
            _runtime.Update(pins.ToSpread(), out _, out var changed, out var count);
            Assert.That(count, Is.EqualTo(1));
            DrawFrame();
            return changed;
        }
        Assert.That(Run(first, null, second), Is.True);
        Assert.That(_log, Is.EqualTo(new[] { "resolve", "resolve", "prepare shared", "attributes",
            "attributes", "finish shared", "build", "build", "pre", "pre", "dispatch", "dispatch",
            "draw", "first", "draw", "second" }));
        _log.Clear();
        Assert.That(Run(first, second), Is.False);
        Assert.That(_log, Is.EqualTo(new[] { "draw", "first", "draw", "second" }));
        Assert.That(Run(second, first), Is.True);
        Assert.That(_log[^1], Is.EqualTo("first"));
        _runtime.Update(Array.Empty<IComputeStageInput>().ToSpread(), out _, out var detached, out var resources);
        Assert.That(detached, Is.True);
        Assert.That(resources, Is.Zero);
        Assert.That(_queue, Is.Empty);
    }

    [Test]
    public void SharedResourcesArePreparedOnceAndStayBoundAcrossFrames()
    {
        var a = new Resource("A", _log);
        var b = new Resource("B", _log);
        var group = new Group(_log, a, b, a);
        _runtime.Update(group, 1, out _, out var changed, out var count);
        Assert.That(changed, Is.True);
        Assert.That(count, Is.EqualTo(2));
        DrawFrame();
        Assert.That(_log, Is.EqualTo(new[] { "resolve", "prepare A", "prepare B", "attributes",
            "finish A", "finish B", "build", "pre", "dispatch", "draw" }));
        _log.Clear();
        _runtime.Update(group, 1, out _, out changed, out _);
        Assert.That(changed, Is.False);
        DrawFrame();
        Assert.That(_log, Is.EqualTo(new[] { "draw" }));

        _log.Clear();
        group.Resources = [b, a];
        _runtime.Update(group, 2, out _, out changed, out _);
        Assert.That(changed, Is.True);
        Assert.That(_log, Is.EqualTo(new[] { "resolve", "prepare B", "prepare A", "attributes",
            "finish B", "finish A", "build", "pre", "dispatch" }));
        group.Resources = [b];
        _runtime.Update(group, 3, out _, out _, out count);
        Assert.That(count, Is.EqualTo(1));
        DrawFrame();
    }

    [Test]
    public void ReplacingOrDetachingAGroupInvalidatesTheScheduleEvenWithTheSameTicket()
    {
        _runtime.Update(new Group(_log), 0, out _, out _, out _);
        var replacement = new Group(_log, new Resource("C", _log));
        _runtime.Update(replacement, 0, out _, out var changed, out var count);
        Assert.That(changed, Is.True);
        Assert.That(count, Is.EqualTo(1));
        Assert.That(_queue.Count, Is.EqualTo(1));
        _runtime.Update(null, 0, out var renderer, out changed, out count);
        Assert.That(changed, Is.True);
        Assert.That(count, Is.Zero);
        Assert.That(_queue, Is.Empty);
        renderer.Draw(null);
        Assert.That(_log, Does.Not.Contain("draw"));
        _runtime.Update(null, 0, out _, out changed, out _);
        Assert.That(changed, Is.False);
    }

    [Test]
    public void DisabledAndExternalFramesDoNotQueueAnInternalDraw()
    {
        var group = new Group(_log);
        _runtime.Update(group, 1, out var renderer, out _, out _);
        _log.Clear();
        _runtime.Update(group, 1, out _, out _, out _, enabled: false);
        Assert.That(_queue, Is.Empty);
        renderer.Draw(null);
        Assert.That(_log, Is.Empty);
        _runtime.Update(group, 1, out _, out _, out _);
        _runtime.Update(group, 1, out _, out _, out _, externalScheduler: true);
        Assert.That(_queue, Is.Empty);
        renderer.Draw(null);
        Assert.That(_log, Is.EqualTo(new[] { "draw" }));
        _runtime.Update(group, 1, out _, out _, out _);
        _runtime.Dispose();
        Assert.That(_queue, Is.Empty);
        renderer.Draw(null);
        Assert.That(_log, Is.EqualTo(new[] { "draw" }));
        Assert.Throws<ObjectDisposedException>(() => _runtime.Update(group, 1, out _, out _, out _));
    }

    [Test]
    public void ResizeRebuildsImmediatelyEvenWhenTheStageTicketHasNotAdvanced()
    {
        var buffer = new Resource("A", _log);
        var group = new Group(_log, buffer);
        _runtime.Update(group, 1, out _, out _, out _);
        DrawFrame();
        _log.Clear();
        buffer.Size = new Int3(8192, 1, 1);
        _runtime.Update(group, 1, out _, out var changed, out _);
        Assert.That(changed, Is.True);
        Assert.That(_log, Does.Contain("build"));
        DrawFrame();
        _runtime.Update(group, 1, out _, out changed, out _);
        Assert.That(changed, Is.False);
    }

    [Test]
    public void SameSizeReallocationInvalidatesBindingsOnce()
    {
        var buffer = new Resource("A", _log);
        var group = new Group(_log, buffer);
        _runtime.Update(group, 1, out _, out _, out _);
        DrawFrame();
        _log.Clear();
        buffer.Generation++;
        _runtime.Update(group, 1, out _, out var changed, out _);
        Assert.That(changed, Is.True);
        DrawFrame();
        _runtime.Update(group, 1, out _, out changed, out _);
        Assert.That(changed, Is.False);
        Assert.That(_log.FindAll(item => item == "build").Count, Is.EqualTo(1));
    }

    [Test]
    public void ExternalDrawsCannotReuseAnEarlierPublication()
    {
        var state = new SelectionLifetime();
        var owner = new object();
        state.Bind(owner, new object(), 64, 0);
        var publish = true;
        var group = new Group(_log);
        group.OnDraw = () =>
        {
            Assert.That(state.Ready, Is.False);
            if (!publish) return;
            state.Publish(owner);
            Assert.That(state.Ready, Is.True);
        };
        _runtime.Update(group, 1, out var renderer, out _, out _, externalScheduler: true);
        renderer.Draw(null);
        Assert.That(state.Ready, Is.False);
        publish = false;
        renderer.Draw(null);
    }

    [Test]
    public void FailedDrawDoesNotLeaveAUsableGroupOrPublication()
    {
        var state = new SelectionLifetime();
        var owner = new object();
        state.Bind(owner, new object(), 8, 0);
        var group = new Group(_log);
        group.OnDraw = () =>
        {
            state.Publish(owner);
            throw new InvalidOperationException();
        };
        _runtime.Update(group, 4, out var renderer, out _, out _, externalScheduler: true);
        Assert.Throws<InvalidOperationException>(() => renderer.Draw(null));
        Assert.That(state.Ready, Is.False);
        Assert.DoesNotThrow(() => renderer.Draw(null));
        group.OnDraw = null;
        _runtime.Update(group, 4, out _, out var changed, out _);
        Assert.That(changed, Is.True);
        DrawFrame();
    }

    [Test]
    public void SkippedDrawDoesNotStallTheNextFrameOrCreateDuplicateDraws()
    {
        var group = new Group(_log);
        _runtime.Update(group, 1, out _, out _, out _);
        _queue.Clear();
        _runtime.Update(group, 1, out _, out _, out _);
        _runtime.Update(group, 1, out _, out _, out _);
        DrawFrame();
    }

    [Test]
    public void FailedRebuildCancelsOldDrawAndRetriesTheSameTicket()
    {
        var group = new Group(_log);
        _runtime.Update(group, 1, out var renderer, out _, out _);
        group.FailBuild = true;
        Assert.Throws<InvalidOperationException>(() => _runtime.Update(group, 2, out _, out _, out _));
        Assert.That(_queue, Is.Empty);
        renderer.Draw(null);
        Assert.That(_log, Does.Not.Contain("draw"));
        group.FailBuild = false;
        _runtime.Update(group, 2, out _, out var changed, out _);
        Assert.That(changed, Is.True);
        DrawFrame();
    }
}
