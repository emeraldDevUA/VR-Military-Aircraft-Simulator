using NUnit.Framework;

public class CockpitControlStateTests
{
    [Test]
    public void StateReadsSwitchesById()
    {
        var state = new CockpitControlState { centreToggle = true, guardedSwitch = true };
        Assert.IsTrue(state.Get(CockpitSwitch.CentreToggle));
        Assert.IsFalse(state.Get(CockpitSwitch.GuardCover));
        Assert.IsTrue(state.Get(CockpitSwitch.GuardedSwitch));
    }
}
