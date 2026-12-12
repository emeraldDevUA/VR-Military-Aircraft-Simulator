using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class FlightInputRouterTests
{
    private class FakeProvider : IFlightInputProvider
    {
        private readonly Dictionary<FlightControl, float> values = new Dictionary<FlightControl, float>();

        public FakeProvider(int priority) => Priority = priority;

        public int Priority { get; }

        public FakeProvider Set(FlightControl control, float value)
        {
            values[control] = value;
            return this;
        }

        public FakeProvider Remove(FlightControl control)
        {
            values.Remove(control);
            return this;
        }

        public bool TryRead(FlightControl control, out float value) => values.TryGetValue(control, out value);
    }

    private class FakeBehaviourProvider : MonoBehaviour, IFlightInputProvider
    {
        public int Priority => 10;

        public bool TryRead(FlightControl control, out float value)
        {
            value = 0.8f;
            return control == FlightControl.Roll;
        }
    }

    private FlightInputRouter router;

    [SetUp]
    public void SetUp() => router = new GameObject("router").AddComponent<FlightInputRouter>();

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(router.gameObject);

    [Test]
    public void HigherPriorityProviderWins()
    {
        router.Register(new FakeProvider(0).Set(FlightControl.Roll, 0.2f));
        router.Register(new FakeProvider(10).Set(FlightControl.Roll, -0.5f));
        router.Compose();
        Assert.AreEqual(-0.5f, router.Output.aileron, 1e-6f);
    }

    [Test]
    public void UnprovidedControlFallsThrough()
    {
        router.Register(new FakeProvider(10).Set(FlightControl.Roll, 0.9f));
        router.Register(new FakeProvider(0).Set(FlightControl.Pitch, 0.4f).Set(FlightControl.Yaw, -0.3f));
        router.Compose();
        Assert.AreEqual(0.9f, router.Output.aileron, 1e-6f);
        Assert.AreEqual(0.4f, router.Output.elevator, 1e-6f);
        Assert.AreEqual(-0.3f, router.Output.rudder, 1e-6f);
    }

    [Test]
    public void ThrottleAndTrimHoldWhenUnprovidedAxesReset()
    {
        var provider = new FakeProvider(0)
            .Set(FlightControl.Roll, 1f)
            .Set(FlightControl.Throttle, 0.7f)
            .Set(FlightControl.Trim, -0.1f);
        router.Register(provider);
        router.Compose();

        provider.Remove(FlightControl.Roll).Remove(FlightControl.Throttle).Remove(FlightControl.Trim);
        router.Compose();

        Assert.AreEqual(0f, router.Output.aileron, 1e-6f);
        Assert.AreEqual(0.7f, router.Output.throttle, 1e-6f);
        Assert.AreEqual(-0.1f, router.Output.trim, 1e-6f);
    }

    [Test]
    public void CleansNaNAndClamps()
    {
        router.Register(new FakeProvider(0)
            .Set(FlightControl.Roll, 3f)
            .Set(FlightControl.Pitch, float.NaN)
            .Set(FlightControl.Throttle, -2f));
        router.Compose();
        Assert.AreEqual(1f, router.Output.aileron, 1e-6f);
        Assert.AreEqual(0f, router.Output.elevator, 1e-6f);
        Assert.AreEqual(0f, router.Output.throttle, 1e-6f);
    }

    [Test]
    public void DisabledBehaviourProviderIsSkipped()
    {
        FakeBehaviourProvider behaviour = router.gameObject.AddComponent<FakeBehaviourProvider>();
        router.Register(behaviour);
        router.Register(new FakeProvider(0).Set(FlightControl.Roll, 0.1f));

        behaviour.enabled = false;
        router.Compose();
        Assert.AreEqual(0.1f, router.Output.aileron, 1e-6f);

        behaviour.enabled = true;
        router.Compose();
        Assert.AreEqual(0.8f, router.Output.aileron, 1e-6f);
    }

    [Test]
    public void UnregisterRemovesProvider()
    {
        var provider = new FakeProvider(10).Set(FlightControl.Roll, 0.6f);
        router.Register(provider);
        router.Compose();
        Assert.AreEqual(0.6f, router.Output.aileron, 1e-6f);

        router.Unregister(provider);
        router.Compose();
        Assert.AreEqual(0f, router.Output.aileron, 1e-6f);
    }
}
