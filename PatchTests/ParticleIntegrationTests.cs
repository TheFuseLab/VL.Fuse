using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Fuse;
using Fuse.Calculus;
using Fuse.function;
using Fuse.Particles;
using NUnit.Framework;
using Stride.Core.Mathematics;
using VL.App.ConsoleHost;
using VL.Core;

namespace PatchTests;

[TestFixture]
public partial class ParticleIntegrationTests
{
    private ConsoleAppHost host;
    private IDisposable scope;

    [SetUp]
    public void SetUp()
    {
        host = new ConsoleAppHost(_ => new object(), state => state);
        scope = host.MakeCurrent();
    }

    [TearDown]
    public void TearDown()
    {
        scope.Dispose();
        host.Dispose();
    }

    private sealed class SampleBody : IDisposable
    {
        public int Disposals { get; private set; }
        public void Dispose() => Disposals++;
    }

    [Test]
    public void IntegrationSamplesReuseDistinctBodiesAcrossModeChanges()
    {
        int calls = 0;
        var samples = ParticleIntegration.CreateSamples(() =>
        {
            calls++;
            return new SampleBody();
        });

        SampleBody[] Step(int count)
        {
            ParticleIntegration.BeginSamples(samples);
            return Enumerable.Range(0, count).Select(_ => ParticleIntegration.NextSample(samples)).ToArray();
        }

        var pair = Step(2);
        Assert.That(calls, Is.EqualTo(2));
        var four = Step(4);
        Assert.That(four.Distinct().Count(), Is.EqualTo(4));
        Assert.That(four.Take(2), Is.EqualTo(pair));
        Assert.Throws<InvalidOperationException>(() => ParticleIntegration.NextSample(samples));
        Assert.That(Step(1).Single(), Is.SameAs(pair[0]));
        Assert.That(Step(4), Is.EqualTo(four));
        Assert.That(calls, Is.EqualTo(4));
        samples.Dispose();
        samples.Dispose();
        Assert.That(four.Select(body => body.Disposals), Is.All.EqualTo(1));
        Assert.Throws<ObjectDisposedException>(() => ParticleIntegration.NextSample(samples));
    }

    [Test]
    public void RegionAndStageHaveIndependentPassesAndKeepTheClockLive()
    {
        var region = Process("Integrate (Region)");
        var passes = region.Element("Canvas").Elements("Node").Where(n => Call(n) == "IntegrationPass").ToArray();
        Assert.That(passes, Has.Length.EqualTo(2));
        Assert.That(passes.Select(p => (string)Source(region, p, "Integration Mode").Attribute("Name")),
            Is.EquivalentTo(new[] { "Update", "UpdateStage" }));
        Assert.That(Process("IntegrationStage (Region)").Element("Canvas").Elements("Node").Select(Call),
            Does.Contain("UpdateStage"));

        var process = Process("IntegrationPass");
        var nodes = process.Element("Canvas").Elements("Node").ToArray();
        var update = nodes.Single(n => Call(n) == "Update");
        Assert.That(Call(Source(process, update, "~Force")), Is.EqualTo("Begin"));
        Assert.That(Call(Source(process, update, "Input")), Is.EqualTo("Switch"));
        Assert.That(Call(Source(process, nodes.Single(n => Call(n) == "GPUIn"), "Input")),
            Is.EqualTo("TimeDifference (Float32)"));
        var group = nodes.Single(n => Call(n) == "Group (GpuVoid)");
        Assert.That(Source(process, group, "Input"), Is.SameAs(update));
        Assert.That(Call(Source(process, group, "Input 2")), Is.EqualTo("IntegrateAge"));
    }

    [TestCase("RungeKutta2Forward", 2)]
    [TestCase("RungeKutta4Forward", 4)]
    [TestCase("RungeKutta2Accel", 2)]
    [TestCase("RungeKutta4Accel", 4)]
    [TestCase("VerletAccel", 2)]
    [TestCase("LeapFrogAccel", 2)]
    public void RegionEvaluatesEveryForceSampleOutsideTheCaches(string name, int count)
    {
        var process = Process(name + " (Region)");
        var calls = process.Element("Canvas").Elements("Node").Where(n => Call(n) == "Integrate").ToArray();
        Assert.That(calls, Has.Length.EqualTo(count));
        foreach (var call in calls)
            Assert.That(Input(process, call, "Position"), Is.Not.Null);
    }

    [Test]
    public void InvalidMassContributesZeroAndValidMassRetainsItsScale()
    {
        var context = NodeContext.CurrentRoot;
        var factory = new NodeSubContextFactory(context);
        var force = new FunctionParameter<Vector3>(context, null);
        var dt = new FunctionParameter<float>(context, null, theId: 1);
        var mass = new FunctionParameter<float>(context, null, theId: 2);
        var vector = ParticleIntegration.DivideByMass(factory.NextSubContext(), force, mass);
        var scalar = ParticleIntegration.DivideByMass(factory.NextSubContext(), dt, mass);
        var shader = $$"""
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float3 {{force.ID}} = cases[id.x].xyz;
                float {{dt.ID}} = 0.125;
                float {{mass.ID}} = cases[id.x].w;
                {{vector.BuildSourceCode()}}
                {{scalar.BuildSourceCode()}}
                results[id.x] = float4({{vector.ID}}, {{scalar.ID}});
            }
            """;
        float[] masses = [0, -0.0f, -2, float.Epsilon, float.NaN, float.PositiveInfinity, float.NegativeInfinity,
            1, 2, 0.25f, 1f / 1048576];
        var input = masses.SelectMany(m => new[] { 4f, -2f, 0f, m }).ToArray();
        var output = ShaderTestRunner.RunFloat4(shader, masses.Length, input, masses.Length);
        for (int i = 0; i < masses.Length; i++)
        {
            float m = masses[i];
            float[] expected = float.IsNormal(m) && m > 0 ? [4 / m, -2 / m, 0, 0.125f / m] : [0, 0, 0, 0];
            Assert.That(output[(4 * i)..(4 * i + 4)], Is.EqualTo(expected), $"mass = {m}");
        }
    }

    [Test]
    public void StrideCanParseMassGuardBeforeHlslCompilation()
    {
        var context = NodeContext.CurrentRoot;
        var force = new FunctionParameter<Vector3>(context, null);
        var mass = new FunctionParameter<float>(context, null, theId: 1);
        var node = ParticleIntegration.DivideByMass(context, force, mass);
        var source = $$"""
            shader ParticleMassTest
            {
                float3 Acceleration(float3 {{force.ID}}, float {{mass.ID}})
                {
                    {{node.BuildSourceCode()}}
                    return {{node.ID}};
                }
            };
            """;
        Stride.Shaders.Parser.StrideShaderParser.Parse(source, "ParticleMassTest.sdsl");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void DirectVelocityMovesWithTheSelectedVelocityInTheSameStep(bool connected)
    {
        var context = NodeContext.CurrentRoot;
        var position = new FunctionParameter<Vector3>(context, null);
        var velocity = new FunctionParameter<Vector3>(context, null, theId: 1);
        var input = new FunctionParameter<Vector3>(context, null, theId: 2);
        var dt = new FunctionParameter<float>(context, null, theId: 3);
        var stage = ParticleIntegration.IntegrateVelocity(context, connected ? input : null, position, velocity, dt);
        var body = stage.BuildSourceCode();
        Assert.That(body, Does.Not.Contain("/"));
        var shader = $$"""
            StructuredBuffer<float4> cases : register(t0);
            RWStructuredBuffer<float4> results : register(u0);
            [numthreads(1,1,1)]
            void main(uint3 id : SV_DispatchThreadID)
            {
                float3 {{position.ID}} = float3(1,-2,0.75);
                float3 {{velocity.ID}} = float3(-0.5,0.75,1);
                float3 {{input.ID}} = cases[id.x].xyz;
                float {{dt.ID}} = cases[id.x].w;
                {{body}}
                results[2 * id.x] = float4({{velocity.ID}}, 0);
                results[2 * id.x + 1] = float4({{position.ID}}, 0);
            }
            """;
        float[] cases = [3, 4, 0, 1f / 60, 2.1f, 2.8f, 0, 1f / 60, 0, 0, 0, 0.5f, -4, 3, 2, 0];
        var output = ShaderTestRunner.RunFloat4(shader, 8, cases, 4);
        for (int i = 0; i < 4; i++)
        {
            float[] v = connected ? cases[(4 * i)..(4 * i + 3)] : [-0.5f, 0.75f, 1];
            float step = cases[4 * i + 3];
            float[] expected = [.. v, 0, 1 + step * v[0], -2 + step * v[1], 0.75f + step * v[2], 0];
            Assert.That(output[(8 * i)..(8 * i + 8)], Is.EqualTo(expected).Within(1e-6));
        }
    }

    private static XElement Process(string name)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Particles.vl");
        return XDocument.Load(path).Descendants("Node").Single(n => (string)n.Attribute("Name") == name).Element("Patch");
    }

    private static string Call(XElement node) => (string)node.Element(XName.Get("NodeReference", "property"))?
        .Elements("Choice").LastOrDefault()?.Attribute("Name");

    private static XElement Input(XElement process, XElement target, string pin)
    {
        var id = target.Elements("Pin").Single(p => (string)p.Attribute("Name") == pin).Attribute("Id").Value;
        return LinkedSource(process, id);
    }

    private static XElement LinkedSource(XElement process, string id)
    {
        var source = process.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(','))
            .SingleOrDefault(ids => ids.Last() == id)?.First();
        return source == null ? null : process.Descendants().Single(e => (string)e.Attribute("Id") == source);
    }

    private static XElement Source(XElement process, XElement target, string pin) =>
        Input(process, target, pin).Parent;

    [TestCase("Particles", "Wander")]
    [TestCase("Core", "NormScale")]
    public void NormalizingAStationaryParticleUsesTheFiniteBranch(string module, string name)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, $"../../../../vl/Fuse.{module}.vl");
        var process = XDocument.Load(path).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == name).Element("Patch");
        var normalize = process.Element("Canvas").Elements("Node").Single(n => Call(n) == "Normalize");
        var used = process.Elements("Link").Select(l => l.Attribute("Ids").Value.Split(',')[0]).ToHashSet();
        var outputs = normalize.Elements("Pin").Where(p => used.Contains((string)p.Attribute("Id")));
        Assert.That(outputs.Select(p => (string)p.Attribute("Name")), Is.EqualTo(new[] { "NanSafe" }));
    }

    [Test]
    public void DragCachesTheMassBranchWithoutFreezingDeltaTimeOrEnabled()
    {
        var process = Process("Drag");
        var cache = process.Element("Canvas").Elements("Node").Single(n => Call(n) == "Cache");
        AssertUnforced(process, cache);
        var branch = cache.Descendants("Node").Single(n => Call(n) == "If");
        Assert.That(branch.Descendants("Node").Count(n => Call(n) == "DivideByMass"), Is.EqualTo(1));

        XElement Upstream(XElement pin) => LinkedSource(process, (string)pin.Attribute("Id"));
        var condition = Input(process, branch, "Condition");
        Assert.That(condition.Parent, Is.SameAs(cache));
        Assert.That((string)Upstream(Upstream(condition)).Attribute("Name"), Is.EqualTo("Mass Enabled"));
        var branchInput = branch.Elements("ControlPoint").Single(p => (string)p.Attribute("Alignment") == "Top");
        var product = Upstream(branchInput);
        Assert.That(product.Parent, Is.SameAs(cache));
        var multiply = Upstream(product).Parent;
        Assert.That(Call(multiply), Is.EqualTo("*"));
        Assert.That((string)Upstream(Input(process, multiply, "Input")).Attribute("Name"), Is.EqualTo("Coefficient"));
        Assert.That(Call(Source(process, multiply, "Input 2")), Is.EqualTo("DeltaTime (Global)"));
        var selector = process.Element("Canvas").Elements("Node").Single(n => Call(n) == "Switch (Boolean)");
        Assert.That((string)Upstream(Input(process, selector, "In Check")).Attribute("Name"), Is.EqualTo("Enabled"));
    }

    [Test]
    public void ForceAndVelocityShareACacheKeyIncludingBothModesAndStrength()
    {
        var process = Process("ApplyToForceOrVelocity");
        var cache = process.Element("Canvas").Elements("Node").Single(n => Call(n) == "Cache");
        AssertUnforced(process, cache);
        var inputs = cache.Elements("ControlPoint").Where(p => (string)p.Attribute("Alignment") == "Top")
            .Select(p => LinkedSource(process, (string)p.Attribute("Id")))
            .Select(p => (string)LinkedSource(process, (string)p.Attribute("Id")).Attribute("Name"));
        Assert.That(inputs, Is.EquivalentTo(new[]
            { "Vector", "Strength", "Enabled", "Apply to Velocity", "Relative Force", "Additive Velocity" }));
        var selector = cache.Descendants("Node").Single(n => Call(n) == "Switch (Boolean)");
        Assert.That(Call(Source(process, selector, "Input")), Is.EqualTo("ApplyForce"));
        Assert.That(Call(Source(process, selector, "Input 2")), Is.EqualTo("ApplyVelocity"));
    }

    private static void AssertUnforced(XElement process, XElement cache)
    {
        Assert.That(Input(process, cache, "Force"), Is.Null);
        Assert.That((string)cache.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Force")
            .Attribute("DefaultValue"), Is.Null.Or.EqualTo("False").IgnoreCase);
    }

    [Test]
    public void IntegrateCachesTheShaderGraphWhileTheFrameClockKeepsUpdating()
    {
        var process = Process("Integrate");
        var nodes = process.Element("Canvas").Elements("Node").ToArray();
        var cache = nodes.Single(n => Call(n) == "Cache");
        // Forcing this region every frame recreates the mass/velocity nodes and
        // changes the ticket of the entire ComputeSystem, even with fixed inputs.
        AssertUnforced(process, cache);

        // The operation pin may connect through its own control point.
        string InputName(XElement border)
        {
            var source = LinkedSource(process, (string)border.Attribute("Id"));
            if (source?.Name == "ControlPoint")
                source = LinkedSource(process, (string)source.Attribute("Id"));
            return (string)source?.Attribute("Name");
        }

        var inputs = cache.Elements("ControlPoint").Where(p => (string)p.Attribute("Alignment") == "Top")
            .Select(InputName);
        Assert.That(inputs, Is.EquivalentTo(new[] { "Force", "Step Size", "Step Size Age", "Integration Mode" }));
        var clock = nodes.Single(n => Call(n) == "GPUIn");
        Assert.That(Call(Source(process, clock, "Input")), Is.EqualTo("TimeDifference (Float32)"));
        Assert.That(cache.Descendants("Node").Any(n => Call(n) == "CheckDefault (ShaderNode)" &&
            Input(process, n, "Default")?.Parent == clock), Is.True);
    }

    [TestCase("Reference Wander", 1, true)]
    [TestCase("HowTo FlowFieldFollow", 1, false)]
    [TestCase("HowTo Seek And Flee", 1, false)]
    [TestCase("HowTo Set Probes", 1, true)]
    [TestCase("HowTo Set Density Follow", 1, true)]
    [TestCase("Example SlimeMold", 1, false)]
    [TestCase("Example Wanderer Trails", 2, true)]
    public void SteeringUsesDirectVelocityAndPreservesSpeedLimits(string example, int count, bool limited)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, $"../../../../help/Particles/Steering/{example}.vl");
        var patch = XDocument.Load(path).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        Assert.That(nodes.Select(Call), Does.Not.Contain("SimulationStage"));
        var stages = nodes.Where(n => Call(n) == "IntegrationStage").ToArray();
        Assert.That(stages, Has.Length.EqualTo(count));
        foreach (var stage in stages)
        {
            var mode = stage.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Integration Mode");
            Assert.That((string)mode.Attribute("DefaultValue"), Is.EqualTo("DirectVelocity"));
            Assert.That(Input(patch, stage, "Integration Mode"), Is.Null);
            Assert.That(Input(patch, stage, "Force"), Is.Null);
        }
        // The extra trail stage has no steering input of its own.
        Assert.That(stages.Count(stage => Input(patch, stage, "Pre Integration") != null), Is.EqualTo(1));
        if (!limited) return;

        var clamp = nodes.Single(n => Call(n) == "Limit" && Input(patch, n, "MaxLength") != null);
        Assert.That(Input(patch, clamp, "Input"), Is.Not.Null);
        Assert.That(nodes.Any(n => Call(n) == "Set" && Input(patch, n, "The Source")?.Parent == clamp), Is.True);
    }

    [Test]
    public void ComputeStagePublishesTheFrameDeltaOnEveryUpdate()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../vl/Fuse.Compute.vl");
        var stage = XDocument.Load(path).Descendants("Node")
            .Single(n => (string)n.Attribute("Name") == "ComputeStage").Element("Patch");
        var nodes = stage.Element("Canvas").Elements("Node").ToArray();
        var publish = nodes.Single(n => Call(n) == "Set" && Call(Source(stage, n, "The Target")) == "DeltaTime (Global)");
        var slot = (string)Input(stage, publish, "The Source").Attribute("SlotId");
        Assert.That(slot, Is.Not.Null);
        var write = nodes.Single(n => Call(n) == "SetValue" && (string)Input(stage, n, "Input")?.Attribute("SlotId") == slot);
        var clock = Source(stage, write, "Value");
        Assert.That(Call(clock), Is.EqualTo("TimeDifference (Float32)"));

        // The write has no consumers of its own. It must participate even when the graph is cached.
        var update = stage.Elements("Patch").Single(p => (string)p.Attribute("Name") == "Update");
        var participants = ((string)update.Attribute("ParticipatingElements") ?? "").Split(',');
        Assert.That(participants, Does.Contain((string)write.Attribute("Id")));
    }

    [Test]
    public void SeekAndFleeAppliesBothSteeringVectorsToVelocity()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../help/Particles/Steering/HowTo Seek And Flee.vl");
        var patch = XDocument.Load(path).Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
        var stage = patch.Element("Canvas").Elements("Node").Single(n => Call(n) == "IntegrationStage");
        var group = Source(patch, stage, "Pre Integration");
        var set = Source(patch, group, "Input");
        Assert.That(Call(set), Is.EqualTo("Set"));
        Assert.That(Call(Source(patch, set, "The Target")), Is.EqualTo("Velocity (Particle)"));

        var sum = Source(patch, set, "The Source");
        Assert.That(Call(sum), Is.EqualTo("+"));
        var terms = sum.Elements("Pin")
            .Select(pin => (string)pin.Attribute("Name"))
            .Where(name => name.StartsWith("Input", StringComparison.Ordinal))
            .Select(name => Source(patch, sum, name)).ToArray();
        Assert.That(terms.Select(Call), Is.EquivalentTo(new[] { "Velocity (Particle)", "* (Scalar)", "FleeEvade" }));

        var scaled = terms.Single(n => Call(n) == "* (Scalar)");
        var seek = Source(patch, scaled, "Input");
        Assert.That(Call(seek), Is.EqualTo("SeekPursuit"));
        Assert.That(Call(Source(patch, scaled, "Scalar")), Is.EqualTo("DeltaTime (Global)"));
        Assert.That(Input(patch, seek, "Min Distance"), Is.Null, "Pursuit must work from outside the flee radius");
        Assert.That((string)Input(patch, seek, "Arrive")?.Attribute("Value"), Is.EqualTo("1.18"));
        var flee = terms.Single(n => Call(n) == "FleeEvade");
        Assert.That((string)Input(patch, flee, "Min Distance")?.Attribute("Value"), Is.EqualTo("1.08"));
    }

    [TestCase("SeekPursuit")]
    [TestCase("FleeEvade")]
    public void SteeringUsesFiniteDirectionsAndKeepsTheOriginalTimeConvention(string name)
    {
        var process = Process(name);
        var nodes = process.Descendants("Node").ToArray();
        var direction = nodes.Single(n => Call(n) == "Normalize");
        var scale = nodes.Single(n => Call(n) == "* (Scalar)" && Input(process, n, "Input")?.Parent == direction);
        Assert.That((string)Input(process, scale, "Input").Attribute("Name"), Is.EqualTo("NanSafe"));
        var timeFactors = nodes.Where(n => Call(n) == "* (Scalar)" &&
            Input(process, n, "Scalar")?.Parent is { } source && Call(source) == "DeltaTime (Global)").ToArray();
        Assert.That(timeFactors, Has.Length.EqualTo(name == "FleeEvade" ? 1 : 0));
        if (timeFactors.Length == 1)
            Assert.That(Source(process, timeFactors[0], "Input"), Is.SameAs(scale));
    }

    [Test]
    public void SeekArrivalDividesDistanceByRadiusOnlyInsideTheArrivalZone()
    {
        var process = Process("SeekPursuit");
        var divide = process.Descendants("Node").Single(n => Call(n) == "/");
        var condition = divide.Ancestors("Node").First(n => Call(n) == "If (Fuse)");
        var inside = Source(process, condition, "Condition");
        Assert.That(Call(inside), Is.EqualTo("<"));
        var distance = Input(process, inside, "x");
        var radius = Input(process, inside, "y");
        Assert.That(Call(distance.Parent), Is.EqualTo("Length"));
        Assert.That((string)LinkedSource(process, (string)radius.Attribute("Id")).Attribute("Name"), Is.EqualTo("Arrive"));
        // Length is nonnegative, so the strict comparison also excludes a zero divisor.
        Assert.That(Input(process, divide, "Input"), Is.SameAs(distance));
        Assert.That(Input(process, divide, "Input 2"), Is.SameAs(radius));
    }

    [Test]
    public void ReferenceIntegrationAdvancesAgeOnceAfterTheMotionSwitch()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../help/Particles/Simulation/Reference Integration.vl");
        var patch = XDocument.Load(path).Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
        var stage = patch.Element("Canvas").Elements("Node").Single(n => Call(n) == "ComputeStage (StructuredBuffer)");
        var group = Source(patch, stage, "ShaderNode");
        Assert.That(Call(group), Is.EqualTo("Group (GpuVoid)"));

        var motion = Source(patch, group, "Input");
        var age = Source(patch, group, "Input 2");
        Assert.That(Call(motion), Is.EqualTo("Switch"));
        Assert.That(Call(age), Is.EqualTo("IntegrateAge"));
        Assert.That(Call(Source(patch, age, "Step Size")), Is.EqualTo("TimeDifference (Float32)"));

        Assert.That(Call(Source(patch, motion, "Input")), Is.EqualTo("Set"));
        Assert.That(Call(Source(patch, motion, "Input 2")), Is.EqualTo("SymplecticEuler (Integrator)"));
        Assert.That(Call(Source(patch, motion, "Input 3")), Is.EqualTo("ExponentionDrag (Integrator)"));
        var integrate = Source(patch, motion, "Input 4");
        Assert.That(Call(integrate), Is.EqualTo("Integrate"));
        Assert.That(Input(patch, integrate, "Step Size"), Is.Null, "Motion uses the frame time");
        var localAge = Input(patch, integrate, "Step Size Age");
        Assert.That((string)localAge?.Attribute("Value"), Is.EqualTo("0"),
            "Index 3 must leave aging to the shared IntegrateAge");
        Assert.That(LinkedSource(patch, (string)localAge.Attribute("Id")), Is.Null);
    }

    [Test]
    public void RungeKutta2ForwardSamplesAtHalfStepButAdvancesByFullStep()
    {
        var process = Process("RungeKutta2Forward (Region)");
        var step = process.Elements("Patch").Elements("Pin").Single(p => (string)p.Attribute("Name") == "Step Size");

        // Follow the region's parameter pins and named intermediate values through the canvas.
        XElement Origin(XElement node, string pin)
        {
            var value = Input(process, node, pin);
            Assert.That(value, Is.Not.Null, $"{Call(node)}.{pin} is disconnected");
            if (value.Name == "ControlPoint" || value.Name == "Pad")
                value = LinkedSource(process, (string)value.Attribute("Id"));
            Assert.That(value?.Name.LocalName, Is.EqualTo("Pin"), $"{Call(node)}.{pin} source");
            return value;
        }

        // Both positions must be computed from the original position, with different offsets.
        XElement Offset(XElement addition)
        {
            Assert.That(Call(addition), Is.EqualTo("+"));
            Assert.That(Call(Source(process, addition, "Input")), Is.EqualTo("Position (Particle)"));
            var offset = Source(process, addition, "Input 2");
            Assert.That(Call(offset), Is.EqualTo("* (Scalar)"));
            return offset;
        }

        var writes = process.Descendants("Node").Where(n => Call(n) == "Set").ToArray();
        var position = writes.Single(n => Call(Source(process, n, "The Target")) == "Position (Particle)");
        var velocity = writes.Single(n => Call(Source(process, n, "The Target")) == "Velocity (Particle)");
        var displacement = Offset(Source(process, position, "The Source"));
        Assert.That(Origin(displacement, "Scalar"), Is.SameAs(step));

        var k2 = Origin(displacement, "Input");
        Assert.That(k2, Is.SameAs(Origin(velocity, "The Source")));
        Assert.That(Call(k2.Parent), Is.EqualTo("Integrate"));
        var offset = Offset(Origin(k2.Parent, "Position").Parent);
        var k1 = Origin(offset, "Input");
        Assert.That(Call(k1.Parent), Is.EqualTo("Integrate"));
        Assert.That(Call(Source(process, k1.Parent, "Position")), Is.EqualTo("Position (Particle)"));
        Assert.That(Call(Source(process, k1.Parent, "DeltaTime")), Is.EqualTo("ZERO"));

        var halfStep = Origin(offset, "Scalar");
        Assert.That(Origin(k2.Parent, "DeltaTime"), Is.SameAs(halfStep));
        Assert.That(Call(halfStep.Parent), Is.EqualTo("*"));
        Assert.That(Call(Source(process, halfStep.Parent, "Input")), Is.EqualTo("HALF"));
        Assert.That(Origin(halfStep.Parent, "Input 2"), Is.SameAs(step));
    }

    [TestCase("Using Fluid3D with Particles")]
    [TestCase("Dissolve Particles Spheres")]
    public void FluidExamplesEmitThenApplyWorldVelocityAndSkipDeadParticles(string example)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../help/Fluid/3d", $"Example {example}.vl");
        var patch = XDocument.Load(path).Descendants("Node").Single(n => (string)n.Attribute("Name") == "Application").Element("Patch");
        var nodes = patch.Element("Canvas").Elements("Node").ToArray();
        var group = nodes.Single(n => Call(n) == "Group (ComputeStage)");
        Assert.That(Call(Source(patch, group, "Compute Stage")), Is.EqualTo("EmissionStage"));
        var stage = Source(patch, group, "Compute Stage 2");
        Assert.That(Call(stage), Is.EqualTo("IntegrationStage"));
        Assert.That((string)Input(patch, stage, "Integration Mode").Attribute("Value"), Is.EqualTo("DirectVelocity"));
        Assert.That(Input(patch, stage, "Force"), Is.Null);
        var velocity = Source(patch, stage, "Pre Integration");
        Assert.That(Call(velocity), Is.EqualTo("ApplyVelocity"));
        Assert.That((string)Input(patch, velocity, "Strength").Attribute("Value"), Is.EqualTo("1"));
        Assert.That(Input(patch, velocity, "Additive"), Is.Null);
        Assert.That((string)velocity.Elements("Pin").Single(p => (string)p.Attribute("Name") == "Additive")
            .Attribute("DefaultValue"), Is.EqualTo("False"));
        var sample = Source(patch, velocity, "Vector");
        if (example == "Dissolve Particles Spheres")
        {
            Assert.That(Call(sample), Is.EqualTo("Limit"));
            Assert.That((string)Input(patch, sample, "MaxLength").Attribute("Value"), Is.EqualTo("3.5"));
            sample = Source(patch, sample, "Input");
            var enabled = Input(patch, stage, "Enabled").Attribute("SlotId").Value;
            Assert.That((string)patch.Elements("Slot").Single(s => (string)s.Attribute("Id") == enabled)
                .Attribute("Name"), Is.EqualTo("Update Simulation"));
        }
        Assert.That(Call(sample), Is.EqualTo("SampleFluidVelocity"));
        Assert.That(Call(Source(patch, sample, "Grid Space")), Is.EqualTo("GridSpace (3D)"));
        Assert.That(Call(Source(patch, sample, "Position")), Is.EqualTo("Position (Particle)"));
        var renderer = nodes.Single(n => Call(n) is "Sprite (Effect)" or "SphereImposter (MaterialExtension)");
        var skip = Input(patch, renderer, "Skip");
        Assert.That(Call(skip.Parent), Is.EqualTo("IsAlive"));
        Assert.That((string)skip.Attribute("Name"), Is.EqualTo("Not"));
    }

    [Test]
    public void IntegrationModeKeepsSavedIndicesAndAdvancesAgeAfterTheSelectedUpdate()
    {
        Assert.That((int)ComputeIntegrationMode.EulerForward, Is.EqualTo(0));
        Assert.That((int)ComputeIntegrationMode.EulerAccel, Is.EqualTo(1));
        Assert.That((int)ComputeIntegrationMode.VerletAccel, Is.EqualTo(2));
        Assert.That((int)ComputeIntegrationMode.DirectVelocity, Is.EqualTo(3));

        var stage = Process("IntegrationStage");
        var mode = stage.Elements("Patch").Elements("Pin").Single(p => (string)p.Attribute("Name") == "Integration Mode");
        Assert.That((string)mode.Attribute("DefaultValue"), Is.EqualTo("EulerAccel"));
        var process = Process("Integrate");
        var group = process.Descendants("Node").Single(n => Call(n) == "Group (GpuVoid)");
        var selector = Source(process, group, "Input");
        Assert.That(Call(Source(process, group, "Input 2")), Is.EqualTo("IntegrateAge"));
        Assert.That(Call(Source(process, selector, "Input")), Is.EqualTo("EulerForward"));
        Assert.That(Call(Source(process, selector, "Input 2")), Is.EqualTo("EulerAccel"));
        Assert.That(Call(Source(process, selector, "Input 3")), Is.EqualTo("Verlet"));
        var direct = Source(process, selector, "Input 4");
        Assert.That(Call(direct), Is.EqualTo("IntegrateVelocity"));
        Assert.That(Call(Source(process, direct, "Position")), Is.EqualTo("Position (Particle)"));
        Assert.That(Call(Source(process, direct, "Velocity")), Is.EqualTo("Velocity (Particle)"));
        Assert.That(Source(process, direct, "Step Size"),
            Is.SameAs(Source(process, Source(process, selector, "Input"), "Step Size")));
    }

    [TestCase("EulerForward", 1)]
    [TestCase("EulerAccel", 1)]
    [TestCase("Verlet", 1)]
    [TestCase("EulerRelative", 1)]
    [TestCase("EulerDamped", 1)]
    [TestCase("RungeKutta2Accel (Region)", 2)]
    [TestCase("RungeKutta4Accel (Region)", 4)]
    [TestCase("VerletAccel (Region)", 2)]
    [TestCase("LeapFrogAccel (Region)", 2)]
    [TestCase("ApplyForce (Advanced)", 2)]
    [TestCase("Drag", 1)]
    [TestCase("ConformToSphere", 1)]
    [TestCase("ConformToSDF", 1)]
    public void MassDivisionsUseTheGuardedOperation(string name, int count)
    {
        var process = Process(name);
        var divisions = process.Descendants("Node").Where(n => Call(n) == "DivideByMass").ToArray();
        Assert.That(divisions, Has.Length.EqualTo(count));
        if (name == "ConformToSDF") return; // Optional Mass pin instead of the particle attribute.
        foreach (var division in divisions)
        {
            var mass = Input(process, division, "Mass");
            if (name is "EulerForward" or "EulerAccel" or "Verlet"
                or "RungeKutta2Accel (Region)" or "RungeKutta4Accel (Region)"
                or "VerletAccel (Region)" or "LeapFrogAccel (Region)")
            {
                var cache = division.Ancestors("Node").First();
                Assert.That(Call(cache), Is.EqualTo("Cache"));
                AssertUnforced(process, cache);
                Assert.That(mass.Parent, Is.SameAs(cache));
                mass = LinkedSource(process, (string)mass.Attribute("Id"));
                var force = Input(process, division, "Input");
                Assert.That(force.Parent, Is.SameAs(cache));
                if (name.EndsWith("(Region)", StringComparison.Ordinal))
                    Assert.That(Call(LinkedSource(process, (string)force.Attribute("Id")).Parent), Is.EqualTo("Integrate"));
            }
            Assert.That(Call(mass.Parent), Is.EqualTo("Mass (Particle)"));
        }
    }
}
