using System;
using Fuse.compute;
using NUnit.Framework;

namespace PatchTests;

[TestFixture]
public class SelectionLifetimeTests
{
    [Test]
    public void SecondProducerCannotInvalidateTheLiveOwnerEvenWithAnEmptyBuffer()
    {
        var state = new SelectionLifetime();
        var owner = new object();
        var resource = new object();
        var other = new object();
        state.Bind(owner, resource, 256, 0);
        var version = state.Version;
        state.Publish(owner);
        Assert.Throws<InvalidOperationException>(() => state.Bind(other, resource, 256, 0));
        Assert.Throws<InvalidOperationException>(() => state.Bind(other, new object(), 8, 0));
        Assert.Throws<InvalidOperationException>(() => state.Bind(other, null, 0, 0));
        Assert.Throws<InvalidOperationException>(() => state.Publish(other));
        Assert.That(state.Release(other), Is.False);
        Assert.That(state.CanRead(version, resource, 256, 0), Is.True);
    }

    [Test]
    public void ConsumersRequireTheCurrentResourceAndBindingVersion()
    {
        var state = new SelectionLifetime();
        var owner = new object();
        var first = new object();
        var second = new object();
        state.Bind(owner, first, 256, 1);
        var version = state.Version;
        Assert.That(state.Ready, Is.False);
        state.Publish(owner);
        Assert.That(state.CanRead(version, first, 256, 1), Is.True);
        Assert.That(state.CanRead(version, first, 256, 1), Is.True);
        Assert.That(state.CanRead(version, second, 256, 1), Is.False);
        Assert.That(state.CanRead(version, first, 128, 1), Is.False);
        Assert.That(state.CanRead(version, first, 256, 2), Is.False);
        state.Invalidate();
        Assert.That(state.CanRead(version, first, 256, 1), Is.False);
        state.Bind(owner, second, 256, 1);
        state.Publish(owner);
        Assert.That(state.CanRead(version, second, 256, 1), Is.False);
        var next = state.Version;
        Assert.That(state.CanRead(next, second, 256, 1), Is.True);
        state.Bind(owner, second, 256, 1);
        Assert.That(state.Ready, Is.False);
        state.Publish(owner);
        Assert.That(state.CanRead(next, second, 256, 1), Is.False);
    }

    [Test]
    public void NestedExecutionRestoresTheEnclosingPublication()
    {
        var state = new SelectionLifetime();
        var owner = new object();
        state.Bind(owner, new object(), 1, 0);
        using (new ComputeExecution())
        {
            state.Publish(owner);
            using (new ComputeExecution())
                Assert.That(state.Ready, Is.False);
            Assert.That(state.Ready, Is.True);
        }
        Assert.That(state.Ready, Is.False);
    }

    [Test]
    public void ZeroCapacityReleaseAndTransferInvalidateOldConsumers()
    {
        var state = new SelectionLifetime();
        var owner = new object();
        var resource = new object();
        state.Bind(owner, resource, 10, 0);
        var version = state.Version;
        state.Publish(owner);
        state.Bind(owner, null, 0, 0);
        Assert.That(state.Ready, Is.False);
        Assert.Throws<InvalidOperationException>(() => state.Publish(owner));
        Assert.That(state.Release(owner), Is.True);
        Assert.That(state.Release(owner), Is.False);
        var next = new object();
        state.Bind(next, resource, 10, 0);
        state.Publish(next);
        Assert.That(state.CanRead(version, resource, 10, 0), Is.False);
        Assert.That(state.Release(owner), Is.False);
        Assert.That(state.Ready, Is.True);
    }
}
