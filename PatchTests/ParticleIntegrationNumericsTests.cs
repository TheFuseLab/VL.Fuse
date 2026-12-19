using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Fuse;
using Fuse.compute;
using Fuse.function;
using Fuse.Particles;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.Core;

namespace PatchTests;

public partial class ParticleIntegrationTests
{
    // Use the VL links for stage dependencies and write order. Only the particle
    // storage and the inlay are replaced by test inputs. Run the Fuse shader on WARP.
    private sealed class AnalyticField : ShaderNode<Vector3>
    {
        public AnalyticField(NodeContext context, AbstractShaderNode position, AbstractShaderNode velocity,
            AbstractShaderNode offset) : base(context, "field") => SetInputs([position, velocity, offset]);

        protected override string SourceTemplate() =>
            $"float3 {ID} = sampleField({Ins[0].GetReference()}, {Ins[1].GetReference()}, t + {Ins[2].GetReference()});";
    }

    private static string IntegrationBody(string name)
    {
        var root = NodeContext.CurrentRoot;
        var contexts = new NodeSubContextFactory(root);
        var position = new FunctionParameter<Vector3>(root, null);
        var velocity = new FunctionParameter<Vector3>(root, null, theId: 1);
        var step = new FunctionParameter<float>(root, null, theId: 2);
        var mass = new FunctionParameter<float>(root, null, theId: 3);

        AbstractShaderNode Read(string patch, AbstractShaderNode force = null)
        {
            var process = Process(patch);
            var nodes = new Dictionary<XElement, AbstractShaderNode>();
            AbstractShaderNode Follow(XElement pin)
            {
                var value = LinkedSource(process, (string)pin.Attribute("Id"));
                while (value?.Name == "Pad" || value?.Name == "ControlPoint")
                    value = LinkedSource(process, (string)value.Attribute("Id"));
                if (value == null) throw new InvalidOperationException($"Disconnected input in {patch}: {pin}");
                var node = value.Parent;
                if (node.Name == "Patch")
                    return (string)value.Attribute("Name") switch
                    {
                        "Step Size" => step,
                        "Force" => force,
                        _ => throw new NotSupportedException(value.ToString())
                    };
                if (nodes.TryGetValue(node, out var saved)) return saved;

                AbstractShaderNode Get(string key) =>
                    Follow(node.Elements("Pin").Single(p => (string)p.Attribute("Name") == key));
                var context = contexts.NextSubContext();
                var op = Call(node);
                AbstractShaderNode[] Inputs() => node.Elements("Pin")
                    .Where(p => (string)p.Attribute("Kind") == "InputPin" &&
                        ((string)p.Attribute("Name")).StartsWith("Input", StringComparison.Ordinal) &&
                        LinkedSource(process, (string)p.Attribute("Id")) != null)
                    .Select(Follow).ToArray();

                AbstractShaderNode MathNode()
                {
                    var args = Inputs();
                    return args[0] is ShaderNode<float>
                        ? new Operator<float>(context, args, null, op)
                        : new Operator<Vector3>(context, args, null, op);
                }

                return nodes[node] = op switch
                {
                    "Position (Particle)" => position,
                    "Velocity (Particle)" => velocity,
                    "Mass (Particle)" => mass,
                    "ZERO" => new ConstantValue<float>(0),
                    "HALF" => new ConstantValue<float>(0.5f),
                    "TWO" => new ConstantValue<float>(2),
                    "SIX" => new ConstantValue<float>(6),
                    "Integrate" => new AnalyticField(context, Get("Position"), Get("Velocity"), Get("DeltaTime")),
                    "EulerAccel" => Read(op, Get("Force")),
                    "DivideByMass" => ParticleIntegration.DivideByMass(context,
                        (ShaderNode<Vector3>)Get("Input"), (ShaderNode<float>)Get("Mass")),
                    "DeclareValue" => new DeclareValue<Vector3>(context),
                    "+" or "-" or "*" or "/" => MathNode(),
                    "* (Scalar)" or "/ (Scalar)" => new Operator<Vector3>(context,
                        [Get("Input"), Get("Scalar")], null, op[..1]),
                    "Set" => new AssignValue<Vector3>(context, (ShaderNode<Vector3>)Get("The Target"),
                        (ShaderNode<Vector3>)Get("The Source")),
                    "Group (GpuVoid)" => new Group(context, Inputs()),
                    _ => throw new NotSupportedException(op)
                };
            }

            return Follow(process.Elements("Patch").Elements("Pin")
                .Single(p => (string)p.Attribute("Name") == "Output"));
        }

        var graph = Read(name + " (Region)");
        graph.PreOrderVisit(new UseCountVisitor());
        return graph.BuildSourceCode();
    }

    [TestCase("RungeKutta2Accel")]
    [TestCase("RungeKutta4Accel")]
    [TestCase("VerletAccel")]
    [TestCase("LeapFrogAccel")]
    [TestCase("EulerAccel")]
    [TestCase("RungeKutta2Forward")]
    [TestCase("RungeKutta4Forward")]
    public void IntegrationNumerics(string mode)
    {
        var forward = mode.EndsWith("Forward", StringComparison.Ordinal);
        var field = forward ? "float3(-2*p.x, 2, t)" : "float3(-9*p.x, 2, drag ? -2*v.z : t)";
        var shader = $$"""
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            static bool drag;
            float3 sampleField(float3 p, float3 v, float t) { return {{field}}; }
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                int n = int(cases[id.x].x);
                float arg_3 = cases[id.x].y;
                bool alternating = cases[id.x].w > 0;
                float3 arg_0 = float3(1, 0, 0);
                drag = cases[id.x].z > 0;
                float3 arg_1 = float3(0, 0, drag ? 1 : 0);
                [loop] for (int i = 0; i < n; i++)
                {
                    // Short and long frames add up to two nominal steps.
                    bool odd = (i & 1) != 0;
                    float arg_2 = (alternating ? (odd ? 1.5 : 0.5) : 1.0) / n;
                    float t = (i - (alternating && odd ? 0.5 : 0.0)) / n;
                    {{IntegrationBody(mode)}}
                }
                results[2 * id.x] = float4(arg_0, 0);
                results[2 * id.x + 1] = float4(arg_1, 0);
            }
            """;
        // Each dispatch thread runs one second with either uniform or alternating steps.
        var cases = (from mass in new[] { 0.5f, 1f, 2f, 4f }
                     from fps in new[] { 15, 30, 60, 120 }
                     from drag in forward ? new[] { false } : new[] { false, true }
                     from alternating in new[] { false, true }
                     where !alternating || (fps % 2 == 0 && mode != "EulerAccel")
                     select (mass, fps, drag, alternating)).ToArray();
        var input = cases.SelectMany(c => new[] { (float)c.fps, c.mass, c.drag ? 1f : 0f, c.alternating ? 1f : 0f }).ToArray();
        var result = ShaderTestRunner.RunFloat4(shader, 2 * cases.Length, input, cases.Length);
        for (int i = 0; i < cases.Length; i++)
        {
            var (mass, fps, drag, alternating) = cases[i];
            var h = (alternating ? 1.5 : 1.0) / fps; // maximum step and final step
            var w = 3 / Math.Sqrt(mass);
            var rk4 = mode.StartsWith("RungeKutta4", StringComparison.Ordinal);
            var euler = mode == "EulerAccel";
            void Check(int component, double expected, double truncation = 0) =>
                Assert.That(result[8 * i + component], Is.EqualTo(expected).Within(5e-6 * Math.Max(1, Math.Abs(expected)) + truncation),
                    $"{mode}, m={mass}, {fps} Hz, alternating={alternating}, drag={drag}, component={component}");

            if (forward)
            {
                // Velocity field, independent of mass. Stored velocity is the mean over the last step.
                Check(0, Math.Exp(-2), rk4 ? Math.Pow(h, 4) : h * h);
                var meanX = (Math.Exp(-2) - Math.Exp(-2 * (1 - h))) / h;
                Check(4, meanX, rk4 ? Math.Pow(h, 4) : h * h);
                Check(1, 2);
                Check(2, 0.5);
                Check(5, 2);
                Check(6, 1 - h / 2);
                continue;
            }

            // After one second, x'' = -9x/m and y'' = 2/m. Bound the phase error
            // by the method's global order, with a separate floor for float roundoff.
            double phase = euler ? w * h : rk4 ? w * Math.Pow(w * h, 4) / 80 : w * Math.Pow(w * h, 2) / 3;
            Check(0, Math.Cos(w), phase);
            Check(4, -w * Math.Sin(w), w * phase);
            Check(1, (euler ? 1 + h : 1) / mass);
            Check(5, 2.0 / mass);

            if (drag)
            {
                // The explicit Verlet and leapfrog samples use old and half-step
                // velocity, respectively. Neither is second order for velocity drag.
                var k = 2.0 / mass;
                var decay = Math.Exp(-k);
                var error = rk4 ? Math.Pow(k * h, 4) / 24 :
                    mode == "RungeKutta2Accel" ? Math.Pow(k * h, 2) / 3 : h;
                Check(2, (1 - decay) / k, error);
                Check(6, decay, error);
            }
            else
            {
                // z'' = t/m detects incorrect substep times. Symplectic Euler
                // uses the end of the interval for its force evaluation.
                Check(2, 1 / (6 * mass), (euler ? h : rk4 ? 0 : h * h / 6) / mass);
                Check(6, (euler ? 1 + h : 1) / (2 * mass));
            }
        }
    }
}
