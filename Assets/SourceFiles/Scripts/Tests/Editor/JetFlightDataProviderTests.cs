using NUnit.Framework;
using UnityEngine;

public class JetFlightDataProviderTests
{
    [Test]
    public void NorthLevelFlightComputesSpeedsAndHeading()
    {
        Quaternion facingNorth = Quaternion.Euler(0f, -90f, 0f);
        FlightDataSnapshot snap = JetFlightDataProvider.Snapshot(facingNorth, new Vector3(0f, 0f, 200f), 1000f, 1f, 0.5f);

        Assert.AreEqual(0f, snap.HeadingDegrees, 0.01f);
        Assert.AreEqual(0f, snap.PitchDegrees, 0.01f);
        Assert.AreEqual(0f, snap.RollDegrees, 0.01f);
        Assert.AreEqual(3280.84f, snap.AltitudeFeet, 0.1f);
        Assert.AreEqual(0.5945f, snap.MachNumber, 0.001f);
        Assert.AreEqual(370.3f, snap.IndicatedAirspeedKnots, 0.5f);
        Assert.AreEqual(0f, snap.VerticalSpeedFeetPerMinute, 0.01f);
        Assert.AreEqual(0.5f, snap.Throttle01, 1e-6f);
        Assert.AreEqual(EngineState.Running, snap.Engine);
    }

    [Test]
    public void HeadingEastAndPitchFromNoseUp()
    {
        FlightDataSnapshot snap = JetFlightDataProvider.Snapshot(Quaternion.Euler(0f, 0f, 30f), Vector3.zero, 0f, 1f, 0.5f);
        Assert.AreEqual(90f, snap.HeadingDegrees, 0.01f);
        Assert.AreEqual(30f, snap.PitchDegrees, 0.01f);
    }

    [Test]
    public void RollMatchesFlightModelConvention()
    {
        FlightDataSnapshot snap = JetFlightDataProvider.Snapshot(Quaternion.Euler(10f, 0f, 0f), Vector3.zero, 0f, 1f, 0.5f);
        Assert.AreEqual(-10f, snap.RollDegrees, 0.01f);
    }

    [Test]
    public void VerticalSpeedAndAfterburner()
    {
        FlightDataSnapshot snap = JetFlightDataProvider.Snapshot(Quaternion.identity, new Vector3(0f, 5f, 0f), 0f, 1f, 1f);
        Assert.AreEqual(984.25f, snap.VerticalSpeedFeetPerMinute, 0.1f);
        Assert.AreEqual(EngineState.Afterburner, snap.Engine);
    }

    [Test]
    public void SinkingAndSlippingRightGiveAngleOfAttackAndSideslip()
    {
        FlightDataSnapshot snap = JetFlightDataProvider.Snapshot(Quaternion.identity, new Vector3(200f, -20f, -10f), 0f, 1f, 0.5f);
        Assert.AreEqual(5.71f, snap.AngleOfAttackDegrees, 0.01f);
        Assert.AreEqual(2.86f, snap.SideslipDegrees, 0.01f);
    }

    [Test]
    public void StratosphereUsesIsothermalAtmosphere()
    {
        Quaternion facingNorth = Quaternion.Euler(0f, -90f, 0f);
        FlightDataSnapshot snap = JetFlightDataProvider.Snapshot(facingNorth, new Vector3(0f, 0f, 295.08f), 15000f, 1f, 0.5f);
        Assert.AreEqual(1f, snap.MachNumber, 0.002f);
        Assert.AreEqual(228.1f, snap.IndicatedAirspeedKnots, 0.5f);
    }

    [Test]
    public void ClampsThrottleAndSurvivesBadValues()
    {
        FlightDataSnapshot snap = JetFlightDataProvider.Snapshot(Quaternion.identity, Vector3.zero, -100f, 0f, 1.5f);
        Assert.AreEqual(1f, snap.Throttle01, 1e-6f);
        Assert.IsFalse(float.IsNaN(snap.IndicatedAirspeedKnots));
        Assert.IsFalse(float.IsNaN(snap.MachNumber));
    }
}
