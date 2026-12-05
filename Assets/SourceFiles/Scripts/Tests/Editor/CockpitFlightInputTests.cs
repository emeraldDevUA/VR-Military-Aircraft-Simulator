using NUnit.Framework;
using UnityEngine;

public class CockpitFlightInputTests
{
    static FlightInput Map(Vector2 stick, float throttle, bool invertPitch = false)
    {
        var input = new FlightInput { rudder = 0.3f, trim = -0.2f };
        CockpitFlightInput.Apply(new CockpitControlState { stick = stick, throttle = throttle }, input, invertPitch);
        return input;
    }

    [Test]
    public void StickAndThrottleMapToFlightAxes()
    {
        FlightInput input = Map(new Vector2(0.4f, -0.6f), 0.75f);
        Assert.AreEqual(0.4f, input.aileron, 1e-6f);
        Assert.AreEqual(-0.6f, input.elevator, 1e-6f);
        Assert.AreEqual(0.75f, input.throttle, 1e-6f);
    }

    [Test]
    public void InvertPitchFlipsOnlyElevator()
    {
        FlightInput input = Map(new Vector2(0.4f, -0.6f), 0.75f, true);
        Assert.AreEqual(0.4f, input.aileron, 1e-6f);
        Assert.AreEqual(0.6f, input.elevator, 1e-6f);
    }

    [Test]
    public void RudderAndTrimAreLeftAlone()
    {
        FlightInput input = Map(Vector2.one, 1f);
        Assert.AreEqual(0.3f, input.rudder, 1e-6f);
        Assert.AreEqual(-0.2f, input.trim, 1e-6f);
    }

    [Test]
    public void OutOfRangeAndNaNAreCleaned()
    {
        FlightInput input = Map(new Vector2(3f, float.NaN), -2f);
        Assert.AreEqual(1f, input.aileron, 1e-6f);
        Assert.AreEqual(0f, input.elevator, 1e-6f);
        Assert.AreEqual(0f, input.throttle, 1e-6f);
    }

    [Test]
    public void StateReadsSwitchesById()
    {
        var state = new CockpitControlState { centreToggle = true, guardedSwitch = true };
        Assert.IsTrue(state.Get(CockpitSwitch.CentreToggle));
        Assert.IsFalse(state.Get(CockpitSwitch.GuardCover));
        Assert.IsTrue(state.Get(CockpitSwitch.GuardedSwitch));
    }
}
