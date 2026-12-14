using System;

public enum GearPosition { Up, Transit, DownAndLocked }

public class FlightData
{
    public double CalibratedAirspeedMps { get; private set; }
    public double Mach { get; private set; }
    public double TrueAirspeedMps { get; private set; }
    public double GroundSpeedMps { get; private set; }
    public double BaroAltitudeM { get; private set; }
    public double RadarAltitudeM { get; private set; }
    public double VerticalSpeedMps { get; private set; }
    public double HeadingRad { get; private set; }
    public double PitchRad { get; private set; }
    public double RollRad { get; private set; }
    public double SideslipRad { get; private set; }
    public double AngleOfAttackRad { get; private set; }
    public double NormalG { get; private set; }
    public double LateralG { get; private set; }

    public FlightData SetCalibratedAirspeed(double mps) { CalibratedAirspeedMps = mps; return this; }
    public FlightData SetMach(double mach)              { Mach = mach; return this; }
    public FlightData SetTrueAirspeed(double mps)       { TrueAirspeedMps = mps; return this; }
    public FlightData SetGroundSpeed(double mps)        { GroundSpeedMps = mps; return this; }
    public FlightData SetBaroAltitude(double m)         { BaroAltitudeM = m; return this; }
    public FlightData SetRadarAltitude(double m)        { RadarAltitudeM = m; return this; }
    public FlightData SetVerticalSpeed(double mps)      { VerticalSpeedMps = mps; return this; }
    public FlightData SetHeading(double rad)            { HeadingRad = rad; return this; }
    public FlightData SetPitch(double rad)              { PitchRad = rad; return this; }
    public FlightData SetRoll(double rad)               { RollRad = rad; return this; }
    public FlightData SetSideslip(double rad)           { SideslipRad = rad; return this; }
    public FlightData SetAngleOfAttack(double rad)      { AngleOfAttackRad = rad; return this; }
    public FlightData SetNormalG(double g)              { NormalG = g; return this; }
    public FlightData SetLateralG(double g)             { LateralG = g; return this; }
}

public class EngineData
{
    public double RpmFraction { get; private set; }
    public double FtitK { get; private set; }
    public double NozzlePositionFraction { get; private set; }
    public double OilPressurePa { get; private set; }
    public double FuelFlowKgPerS { get; private set; }
    public bool Afterburner { get; private set; }

    public EngineData SetRpm(double fraction)            { RpmFraction = fraction; return this; }
    public EngineData SetFtit(double kelvin)             { FtitK = kelvin; return this; }
    public EngineData SetNozzlePosition(double fraction) { NozzlePositionFraction = fraction; return this; }
    public EngineData SetOilPressure(double pa)          { OilPressurePa = pa; return this; }
    public EngineData SetFuelFlow(double kgPerS)         { FuelFlowKgPerS = kgPerS; return this; }
    public EngineData SetAfterburner(bool on)            { Afterburner = on; return this; }
}

public class FuelData
{
    public double ForwardKg { get; private set; }
    public double AftKg { get; private set; }
    public double LeftWingKg { get; private set; }
    public double RightWingKg { get; private set; }
    public double ExternalKg { get; private set; }
    public bool BingoWarning { get; private set; }

    public double InternalKg => ForwardKg + AftKg + LeftWingKg + RightWingKg;
    public double TotalKg => InternalKg + ExternalKg;

    public FuelData SetForward(double kg)     { ForwardKg = kg; return this; }
    public FuelData SetAft(double kg)         { AftKg = kg; return this; }
    public FuelData SetLeftWing(double kg)    { LeftWingKg = kg; return this; }
    public FuelData SetRightWing(double kg)   { RightWingKg = kg; return this; }
    public FuelData SetExternal(double kg)    { ExternalKg = kg; return this; }
    public FuelData SetBingoWarning(bool on)  { BingoWarning = on; return this; }
}

public class SystemsData
{
    public GearPosition Gear { get; private set; }
    public double SpeedBrakeFraction { get; private set; }
    public double LeadingEdgeFlapRad { get; private set; }
    public double TrailingEdgeFlaperonRad { get; private set; }
    public bool TailHookDown { get; private set; }
    public double HydraulicAPa { get; private set; }
    public double HydraulicBPa { get; private set; }
    public bool EpuRunning { get; private set; }
    public bool MasterCaution { get; private set; }

    public SystemsData SetGear(GearPosition gear)           { Gear = gear; return this; }
    public SystemsData SetSpeedBrake(double fraction)       { SpeedBrakeFraction = fraction; return this; }
    public SystemsData SetLeadingEdgeFlap(double rad)       { LeadingEdgeFlapRad = rad; return this; }
    public SystemsData SetTrailingEdgeFlaperon(double rad)  { TrailingEdgeFlaperonRad = rad; return this; }
    public SystemsData SetTailHookDown(bool down)           { TailHookDown = down; return this; }
    public SystemsData SetHydraulicA(double pa)             { HydraulicAPa = pa; return this; }
    public SystemsData SetHydraulicB(double pa)             { HydraulicBPa = pa; return this; }
    public SystemsData SetEpuRunning(bool running)          { EpuRunning = running; return this; }
    public SystemsData SetMasterCaution(bool on)            { MasterCaution = on; return this; }
}

public class State
{
    public FlightData Flight { get; private set; } = new();
    public EngineData Engine { get; private set; } = new();
    public FuelData Fuel { get; private set; } = new();
    public SystemsData Systems { get; private set; } = new();
    public DateTime TimestampUtc { get; private set; }
    

    public State SetFlight(FlightData flight)      { Flight = flight; return this; }
    public State SetEngine(EngineData engine)      { Engine = engine; return this; }
    public State SetFuel(FuelData fuel)            { Fuel = fuel; return this; }
    public State SetSystems(SystemsData systems)   { Systems = systems; return this; }
    public State SetTimestamp(DateTime utc)        { TimestampUtc = utc; return this; }
}