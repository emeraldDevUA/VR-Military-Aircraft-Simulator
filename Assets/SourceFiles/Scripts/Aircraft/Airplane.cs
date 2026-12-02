using UnityEngine;
using System.Collections.Generic;

public enum Pylon
{
    Central,
    FarRight,
    FarLeft
}

public enum WingRole
{
    Hull,
    RightWing,
    LeftWing,
    RudderWing,
    ElevatorWing
}

public enum ControlSurface
{
    LeftAileron,
    RightAileron,
    Rudder,
    Elevator
}

public enum FlapState
{
    Retracted,
    Takeoff,
    Landing
}

public enum LandingGearState
{
    Down,
    Up
}


public class Airplane
{
    // Dependencies
    private Engine engine;
    private readonly Gun gun;

    // Aircraft components
    private readonly Dictionary<WingRole, Wing> wings = new();
    private readonly Dictionary<ControlSurface, Transform> controlSurfaces = new();
    private readonly Dictionary<Pylon, Missile> missiles = new();

    // Physics
    private Rigidbody rigidbody;

    // Aircraft systems
    public FlapState Flaps { get; private set; }
        = FlapState.Retracted;

    public LandingGearState LandingGear { get; private set; }
        = LandingGearState.Down;

    public bool AirbrakeEnabled { get; private set; }

    private PIDController pitch_control_pid;
    private PIDController roll_control_pid;
    private PIDController yaw_control_pid;

    // Constructor
    public Airplane(Engine engine, Gun gun, Rigidbody rigidbody)
    {
        this.engine = engine;
        this.gun = gun;
        this.rigidbody = rigidbody;
    }

    // Component registration
    public void AddWing(WingRole role, Wing wing)
    {
        wings[role] = wing;
    }

    public void AddControlSurface(
        ControlSurface surface,
        Transform transform)
    {
        controlSurfaces[surface] = transform;
    }

    public void AttachMissile(Pylon pylon, Missile missile)
    {
        missiles[pylon] = missile;
    }

    public bool RemoveMissile(Pylon pylon)
    {
        return missiles.Remove(pylon);
    }

    // Flight controls

    public void SetThrottle(float throttle){
        engine.innerThrottle = throttle;
    }

    // Aircraft systems
    public void SetFlaps(FlapState state)
    {
        Flaps = state;
    }

    public void SetLandingGear(LandingGearState state)
    {
        LandingGear = state;
    }

    public void SetAirbrake(bool enabled)
    {
        AirbrakeEnabled = enabled;
    }

    // Physics
    public void ComputeForces(FlightInput input)
    {
        if (rigidbody == null)
            return;

        SetThrottle(input.throttle);
        float propulsionForce = (float)engine.computePropulsionForce();
        rigidbody.AddForce(rigidbody.rotation * Vector3.right * propulsionForce);

        wings[WingRole.LeftWing].ControlInput  =  input.aileron;
        wings[WingRole.RightWing].ControlInput = -input.aileron;
        wings[WingRole.ElevatorWing].ControlInput  =  input.elevator + input.trim;
        wings[WingRole.RudderWing].ControlInput    =  input.rudder;


        foreach (Wing wing in wings.Values)
        {
            wing.Apply(rigidbody);
        }

        // Engine thrust
        // Wing lift
        // Aerodynamic drag
        // Additional forces from aircraft systems
    }

    // Visual updates
    public void UpdateAnimations(FlightInput input)
    {
        AnimateControlSurface(ControlSurface.Rudder, input);
        AnimateControlSurface(ControlSurface.Elevator, input);
        AnimateControlSurface(ControlSurface.LeftAileron, input);
        AnimateControlSurface(ControlSurface.RightAileron, input);
    }


    private readonly Dictionary<ControlSurface, float> maxDeflection = new()
    {
        { ControlSurface.LeftAileron,  20f },
        { ControlSurface.RightAileron, 20f },
        { ControlSurface.Rudder,       25f },
        { ControlSurface.Elevator,     25f },
    };

    public void SetMaxDeflection(ControlSurface surface, float degrees)
    {
        maxDeflection[surface] = degrees;
    }

    public float GetMaxDeflection(ControlSurface surface)
    {
        return maxDeflection.TryGetValue(surface, out float deg) ? deg : 0f;
    }

    private readonly Dictionary<ControlSurface, Quaternion> restRotations = new();


    private void AnimateControlSurface(ControlSurface surface, FlightInput controlInput)
    {
        if (!controlSurfaces.TryGetValue(surface, out Transform t))
            return;

        float max = GetMaxDeflection(surface);
        float angle;

        Vector3 hingeAxis = Vector3.right;

        switch (surface)
        {
            case ControlSurface.LeftAileron:
                angle = controlInput.aileron * max;
                break;

            case ControlSurface.RightAileron:
                angle = -controlInput.aileron * max;   // opposite to the left one
                break;

            case ControlSurface.Rudder:
                angle = controlInput.rudder * max;
                hingeAxis = Vector3.up;
                break;

            case ControlSurface.Elevator:
                angle = controlInput.elevator * max;
                break;

            default:
                return;
        }

        Quaternion target = restRotations[surface] * Quaternion.AngleAxis(angle, hingeAxis);
        t.localRotation = Quaternion.RotateTowards(t.localRotation, target, 180f * Time.deltaTime);
    }


    static void Atmosphere(float altM, out float speedOfSound, out float density)
    {
        float h = Mathf.Clamp(altM, 0f, 11000f);                 // troposphere only
        float T = 288.15f - 0.0065f * h;
        speedOfSound = Mathf.Sqrt(1.4f * 287.05f * T);
        density = 1.225f * Mathf.Pow(T / 288.15f, 4.2559f);
    }


    double GetRadarAltitude()
    {
        if (Physics.Raycast(rigidbody.position, Vector3.down, out RaycastHit hit, 1500f, groundMask))
            return hit.distance;
        return double.NaN;                                       // out of range
    }

    [Header("State sources")]
    [SerializeField] LayerMask groundMask = ~0;          // exclude the aircraft's own layer
    [SerializeField] float internalFuelKg = 3200f;       // ~7000 lb, F-16 internal fuel
    [SerializeField] float bingoFuelKg = 400f;
    [SerializeField] GearPosition gearPosition = GearPosition.Up;

    float fuelKg;
    float hudGLat;
    float fuelFlowKgPerS;
    bool afterburner;
    private Vector3 hudWorldVel, hudLocalVel, hudLocalAngVelDeg;
    private Vector3 hudAccel, hudLastVel;
    private float hudSpeed, hudG, hudGSmooth, hudAoA, hudSideslip;

    public State GetState()
    {
        float alt = rigidbody.position.y;
        Atmosphere(alt, out float a, out float rho);

        // Orientation. Local +X forward, +Y up, +Z left (same as your HUD)
        Vector3 fwd  = rigidbody.rotation * Vector3.right;
        Vector3 up   = rigidbody.rotation * Vector3.up;
        Vector3 left = rigidbody.rotation * Vector3.forward;

        float heading = Mathf.Atan2(fwd.x, fwd.z);               // 0 = +Z (north), clockwise
        if (heading < 0f) heading += 2f * Mathf.PI;
        float pitch = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f));
        float roll  = Mathf.Atan2(left.y, up.y);                 // positive = right wing down

        // Speeds
        float tas = hudSpeed;
        float eas = tas * Mathf.Sqrt(rho / 1.225f);              // CAS ≈ EAS (ignores compressibility)
        float groundSpeed = new Vector2(hudWorldVel.x, hudWorldVel.z).magnitude;

        var state = new State().SetTimestamp(System.DateTime.UtcNow);

        state.Flight
            .SetCalibratedAirspeed(eas)
            .SetMach(tas / a)
            .SetTrueAirspeed(tas)
            .SetGroundSpeed(groundSpeed)
            .SetBaroAltitude(alt)
            .SetRadarAltitude(GetRadarAltitude())
            .SetVerticalSpeed(hudWorldVel.y)
            .SetHeading(heading)
            .SetPitch(pitch)
            .SetRoll(roll)
            .SetSideslip(hudSideslip * Mathf.Deg2Rad)
            .SetAngleOfAttack(hudAoA * Mathf.Deg2Rad)
            .SetNormalG(hudGSmooth)
            .SetLateralG(hudGLat);

        float throttle = (float)engine.innerThrottle;
        state.Engine
            .SetRpm(Mathf.Lerp(0.65f, 1.0f, throttle))           // idle ~65%
            .SetFtit(Mathf.Lerp(873f, 1073f, throttle))          // ~600-800 °C in K
            .SetNozzlePosition(afterburner ? 1f : Mathf.Lerp(0.1f, 0.5f, throttle))
            .SetOilPressure(310000.0)                            // ~45 psi
            .SetFuelFlow(fuelFlowKgPerS)
            .SetAfterburner(afterburner);

        state.Fuel
            .SetForward(fuelKg * 0.35)
            .SetAft(fuelKg * 0.35)
            .SetLeftWing(fuelKg * 0.15)
            .SetRightWing(fuelKg * 0.15)
            .SetExternal(0.0)
            .SetBingoWarning(fuelKg < bingoFuelKg);

        state.Systems
            .SetGear(gearPosition)
            .SetSpeedBrake(0.0)
            .SetLeadingEdgeFlap(0.0)
            .SetTrailingEdgeFlaperon(0.0)
            .SetTailHookDown(false)
            .SetHydraulicA(20.7e6)                               // ~3000 psi
            .SetHydraulicB(20.7e6)
            .SetEpuRunning(false)
            .SetMasterCaution(fuelKg < bingoFuelKg);

        return state;
    }

    public Dictionary<Pylon, Missile> GetMissileLoad()
    {
        return missiles;
    }
    
}