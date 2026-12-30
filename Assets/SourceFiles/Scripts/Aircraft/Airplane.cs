using UnityEngine;
using System.Collections.Generic;

public enum PylonType
{
    Pylon_far_right = 0,
    Pylon_far_left = 1,
    Pylon = 2,
    Pylon1 = 3,
    Pylon2 = 4,
    Pylon3 = 5,
    Pylon4 = 6,
    Pylon5 = 7,
    Pylon6 = 8,
    Pylon7 = 9,
    Pylon8 = 10,
    Pylon9 = 11,
    Pylon10 = 12,
    Pylon11 = 13
}

public struct Pylon
{
    public PylonType m_type { get; set; }
    public Transform m_transform { get; set; }

    public Pylon(PylonType type, Transform transform)
    {
        m_type = type;
        m_transform = transform;
    }
}

public enum WingRole
{
    Hull,
    RightWing,
    LeftWing,
    RudderWing,
    ElevatorWing
}

public struct HingeAxis
{
    public Transform pivot;
    public Transform end;

    public HingeAxis(Transform pivot, Transform end)
    {
        this.pivot = pivot;
        this.end = end;
    }
}

public enum ControlSurface
{
    LeftAileron,
    RightAileron,
    Rudder,
    Elevator,
	RightFlap,
    LeftFlap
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
    private LiquidFuelEngine engine;
    private readonly Gun gun;

    // Aircraft components
    private readonly Dictionary<WingRole, Wing> wings = new();
    private readonly Dictionary<ControlSurface, Transform> controlSurfaces = new();
    private readonly Dictionary<ControlSurface, HingeAxis> hinges = new();
    private readonly Dictionary<Pylon, Missile> missiles = new();

    public bool rateDamping = true;      // untick to compare with the bare airframe
    public float rollDamping = 5e4f;    // N*m per rad/s about the forward axis
    public float pitchDamping = 3e5f;    // N*m per rad/s about the wing axis
    public float yawDamping = 3e5f;    // N*m per rad/s about the vertical axis

    // Physics
    private Rigidbody rigidbody;

    // Aircraft systems
    public FlapState Flaps { get; private set; }
        = FlapState.Retracted;

    public LandingGearState LandingGear { get; private set; }
        = LandingGearState.Down;

    public bool AirbrakeEnabled { get; private set; }

    // Effective drag area (Cd × deployed airbrake area), in m².
    // Tune this for the aircraft's airbrake size and drag characteristics.
    public float AirbrakeDragArea { get; set; } = 1.5f;

    // Constructor
    public Airplane(LiquidFuelEngine engine, Gun gun, Rigidbody rigidbody)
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
        restRotations[surface] = transform.localRotation;   // this line is the missing piece
    }

    public void AddHingeAxis(ControlSurface surface, HingeAxis hinge)
    {
        hinges[surface] = hinge;
    }

    public void AddHingeAxis(ControlSurface surface, Transform pivot, Transform end)
    {
        hinges[surface] = new HingeAxis(pivot, end);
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

    public void SetThrottle(float throttle)
    {
        engine.Throttle = throttle;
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

    public void ToggleAirbrake(){
        AirbrakeEnabled = !AirbrakeEnabled;
    }

    public Missile ReleaseLoad(PylonType type)
    {
        foreach (var pair in missiles)
        {
            if (pair.Key.m_type == type && pair.Value != null)
            {
                pair.Value.Release(rigidbody);
                missiles.Remove(pair.Key);
                return pair.Value;
            }
        }

        return null;
    }

    [Header("AoA limits")]
    [SerializeField] private float aoaLimitDeg = 26f;    // upper
    [SerializeField] private float aoaMinDeg = -20f;   // lower (negative)
    [SerializeField] private float aoaMarginDeg = 2f;
    [SerializeField] private float elevatorSign = -1f;    // +1 if positive elevator INCREASES AoA
    [SerializeField] private float holdAoaTarget = 0f;
    [SerializeField] private float lowerTrackTau = 0.3f;   // s, lower limiter integrator tracking (0.2-0.5)

    [Header("Pitch hold (no input)")]
    [SerializeField] private float holdDeadzone = 0.02f;   // |elevator input| below this = "no input"
    [SerializeField] private float holdMaxPitch = 80f;     // hold disabled beyond this pitch (deg)

    private PIDController aoaLimiter = new PIDController(0.095f, 0.05f, 0.005f);
    private PIDController aoaLowerLimiter = new PIDController(0.06f, 0.05f, 0.005f);
    private PIDController pitchHold = new PIDController(0.05f, 0.01f, 0.01f);
    private PIDController aoaHold = new PIDController(0.05f, 0.02f, 0.01f);

    private bool holdActive;
    private float holdTargetPitch;

    [Header("Roll rate limit")]
    [SerializeField] private float rollSign = -1f;   // +1 if positive aileron produces positive local x angular velocity, else -1
                                                     // maxRollSpeed (deg/s) is already declared above and is used as the cap
    float maxRollSpeed = 280;
    private PIDController rollRateUpperLimiter = new PIDController(0.03f, 0.08f, 0.0f);
    private PIDController rollRateLowerLimiter = new PIDController(0.03f, 0.08f, 0.0f);

    public void ResetControllers()
    {
        aoaLimiter.Reset();
        aoaLowerLimiter.Reset();
        pitchHold.Reset();
        aoaHold.Reset();
        rollRateUpperLimiter.Reset();
        rollRateLowerLimiter.Reset();
        holdActive = false;
    }

	private FlightInput updatedInput = new FlightInput();
    public void ComputeForces(FlightInput input)
    {
        if (rigidbody == null) return;
        float dt = Time.fixedDeltaTime;

        Quaternion rot = rigidbody.rotation;
        Quaternion inverseOrientation = Quaternion.Inverse(rot);

        Vector3 localVel = inverseOrientation * rigidbody.linearVelocity;
        Vector3 wl = inverseOrientation * rigidbody.angularVelocity;

        // Angle of attack
        float aoaDeg = localVel.x > 0.1f
            ? Mathf.Atan2(-localVel.y, localVel.x) * Mathf.Rad2Deg
            : 0f;

        // Pitch attitude (nose above horizon)
        Vector3 fwd = rot * Vector3.right;
        float pitchDeg = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;

        float rollRateDeg = wl.x * Mathf.Rad2Deg;   // positive = in the direction positive command drives

        // ---------- Stage 0: pilot command / pitch hold ----------
        // Everything below works in the "AoA-increasing" direction.
        float manualCmd = Mathf.Clamp(elevatorSign * (input.elevator + input.trim), -1f, 1f);
        bool pilotActive = Mathf.Abs(input.elevator) > holdDeadzone;
        bool holdAllowed = Mathf.Abs(pitchDeg) < holdMaxPitch;

        // 1 = wings roughly level (bank < ~45°), 0 = bank > ~72° or inverted
        float upY = (rot * Vector3.up).y;
        float wPitch = Mathf.Clamp01((upY - 0.3f) / 0.4f);

        float pilotCmd;
        if (pilotActive || !holdAllowed)
        {
            holdActive = false;
            pitchHold.Calculate(pitchDeg, pitchDeg, dt);
            pitchHold.TrackOutput(manualCmd);
            aoaHold.Calculate(aoaDeg, aoaDeg, dt);
            aoaHold.TrackOutput(manualCmd);
            pilotCmd = manualCmd;
        }
        else
        {
            if (!holdActive) { holdActive = true; holdTargetPitch = pitchDeg; }
            if (wPitch < 0.5f) holdTargetPitch = pitchDeg;   // while banked, keep re-capturing

            float pitchOut = pitchHold.Calculate(pitchDeg, holdTargetPitch, dt);
            float aoaOut = aoaHold.Calculate(aoaDeg, holdAoaTarget, dt);

            pilotCmd = wPitch * pitchOut + (1f - wPitch) * aoaOut;

            // The inactive PID follows the blended command so its integrator can't wind up
            if (wPitch < 0.05f) pitchHold.TrackOutput(pilotCmd);
            if (wPitch > 0.95f) aoaHold.TrackOutput(pilotCmd);
        }

        // ---------- Stage 1: upper AoA limit ----------
        float limitCmd = aoaLimiter.Calculate(aoaDeg, aoaLimitDeg - aoaMarginDeg, dt);
        float finalCmd;
        if (limitCmd >= pilotCmd)
        {
            finalCmd = pilotCmd;
            aoaLimiter.TrackOutput(pilotCmd);
        }
        else
        {
            finalCmd = limitCmd;
        }

        // ---------- Stage 2: lower AoA limit (always active) ----------
        float lowerCmd = aoaLowerLimiter.Calculate(aoaDeg, aoaMinDeg + aoaMarginDeg, dt);
        if (lowerCmd <= finalCmd)
        {
            // Inactive: integrator follows the command gradually, so position error can build up
            aoaLowerLimiter.TrackOutput(finalCmd, dt, lowerTrackTau);
        }
        else
        {
            finalCmd = lowerCmd;   // active: floor the AoA-increasing command
        }

        float elevator = elevatorSign * finalCmd;


        // ---------- Stage 3: Roll Limiter----------

        // rollSign = +1 if positive aileron produces positive wl.x, else -1
        float rollCmd = Mathf.Clamp(rollSign * input.aileron, -1f, 1f);   // now in "rate-increasing" direction

        // Upper cap (unchanged)
        float rollUpperCmd = rollRateUpperLimiter.Calculate(rollRateDeg, maxRollSpeed, dt);
        if (rollUpperCmd >= rollCmd) rollRateUpperLimiter.TrackOutput(rollCmd);
        else rollCmd = rollUpperCmd;

        // Lower cap (unchanged)
        float rollLowerCmd = rollRateLowerLimiter.Calculate(rollRateDeg, -maxRollSpeed, dt);
        if (rollLowerCmd <= rollCmd) rollRateLowerLimiter.TrackOutput(rollCmd);
        else rollCmd = rollLowerCmd;

        float aileron = rollSign * rollCmd;

        Debug.Log($"aileron={input.aileron:F2} wl.x={wl.x * Mathf.Rad2Deg:F0}");
        // ---------- Apply ----------
        SetThrottle(input.throttle);
        float propulsionForce = (float)engine.ComputePropulsionForce();
        rigidbody.AddForce(rot * Vector3.right * propulsionForce);

        // Flaps are symmetric across both main wings; aileron remains differential.
        // Wing.ControlInput is normalized and the Wing model turns positive input
        // into additional lift (and the corresponding induced drag).
        float flapInput = Flaps switch
        {
            FlapState.Takeoff => 0.35f,
            FlapState.Landing => 0.7f,
            _ => 0f
        };
		updatedInput.aileron = aileron;
		updatedInput.elevator = elevator;
		updatedInput.rudder = input.rudder;

        wings[WingRole.LeftWing].ControlInput = aileron + flapInput;
        wings[WingRole.RightWing].ControlInput = -aileron + flapInput;
        wings[WingRole.ElevatorWing].ControlInput = elevator;
        wings[WingRole.RudderWing].ControlInput = input.rudder;

        AtmosphereUtils.sampleAtmosphereCached(rigidbody.position.y, out _, out float airDensity);

        if (AirbrakeEnabled && AirbrakeDragArea > 0f)
        {
            Vector3 airVelocity = rigidbody.linearVelocity;
            float speedSquared = airVelocity.sqrMagnitude;
            if (speedSquared > 0.0001f)
            {
                // Fd = 1/2 ρ v² (Cd A), opposite the aircraft's motion.
                Vector3 airbrakeDrag = -0.5f * airDensity * AirbrakeDragArea
                    * speedSquared * airVelocity.normalized;
                rigidbody.AddForce(airbrakeDrag);
            }
        }

        foreach (Wing wing in wings.Values)
        {
            wing.Apply(rigidbody, inverseOrientation, airDensity);
        }

        if (rateDamping)
        {
            // local angular velocity: x = roll, y = yaw, z = pitch
            Vector3 damp = new Vector3(-rollDamping * wl.x, -yawDamping * wl.y, -pitchDamping * wl.z);
            rigidbody.AddTorque(rigidbody.rotation * damp);
        }
        // Engine thrust
        // Wing lift
        // Aerodynamic drag
        // Additional forces from aircraft systems
    }
    // Visual updates
    public void UpdateAnimations()
    {
        AnimateControlSurface(ControlSurface.Rudder, updatedInput);
        AnimateControlSurface(ControlSurface.Elevator, updatedInput);
        AnimateControlSurface(ControlSurface.LeftAileron, updatedInput);
        AnimateControlSurface(ControlSurface.RightAileron, updatedInput);
        AnimateControlSurface(ControlSurface.RightFlap, updatedInput);
        AnimateControlSurface(ControlSurface.LeftFlap, updatedInput);

    }

    private readonly Dictionary<ControlSurface, float> maxDeflection = new()
    {
        { ControlSurface.LeftAileron,  20f },
        { ControlSurface.RightAileron, 20f },
        { ControlSurface.Rudder,       25f },
        { ControlSurface.Elevator,     25f },
        { ControlSurface.LeftFlap,     25f },
        { ControlSurface.RightFlap,     25f },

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

    private readonly Dictionary<ControlSurface, Vector3> restPositions = new();
    private readonly Dictionary<ControlSurface, Vector3> hingePivots = new();  // in parent space
    private readonly Dictionary<ControlSurface, Vector3> hingeAxes = new();    // in parent space
    private readonly Dictionary<ControlSurface, float> currentAngles = new();

    public void CacheHinges()
    {
        foreach (var kv in controlSurfaces)
        {
            ControlSurface surface = kv.Key;
            Transform t = kv.Value;
            Transform parent = t.parent;

            // Be sure rest state is real, not default(Quaternion)
            if (!restRotations.TryGetValue(surface, out var rest) ||
                (rest.x == 0 && rest.y == 0 && rest.z == 0 && rest.w == 0))
                restRotations[surface] = t.localRotation;

            restPositions[surface] = t.localPosition;
            currentAngles[surface] = 0f;

            if (hinges.TryGetValue(surface, out HingeAxis hinge))
            {
                if (hinge.pivot == null || hinge.end == null)
                {
                    Debug.LogError($"Hinge transforms for '{surface}' are not assigned");
                    continue;
                }

                Vector3 p0 = ToParentSpace(parent, hinge.pivot.position);
                Vector3 p1 = ToParentSpace(parent, hinge.end.position);
                Vector3 axis = p1 - p0;

                if (axis.sqrMagnitude < 1e-8f)
                {
                    Debug.LogError($"Hinge transforms for '{surface}' are at the same position");
                    continue;
                }

                hingePivots[surface] = p0;
                hingeAxes[surface] = axis.normalized;
            }
            else
            {
                hingePivots[surface] = t.localPosition;
                Vector3 localAxis = Vector3.forward;
                hingeAxes[surface] = restRotations[surface] * localAxis;
            }
        }
    }

    private static Vector3 ToParentSpace(Transform parent, Vector3 worldPoint)
        => parent ? parent.InverseTransformPoint(worldPoint) : worldPoint;

    private void AnimateControlSurface(ControlSurface surface, FlightInput controlInput)
    {
        if (!controlSurfaces.TryGetValue(surface, out Transform t))
            return;

        float max = GetMaxDeflection(surface);
        float target;

        float flapInput = Flaps switch
        {
            FlapState.Takeoff => 0.35f,
            FlapState.Landing => 0.7f,
            _ => 0f
        };

        switch (surface)
        {
            case ControlSurface.LeftAileron: target = controlInput.aileron * max; break;
            case ControlSurface.RightAileron: target = -controlInput.aileron * max; break;
            case ControlSurface.Rudder: target = controlInput.rudder * max; break;
            case ControlSurface.Elevator: target = controlInput.elevator * max; break;

            case ControlSurface.LeftFlap:
            case ControlSurface.RightFlap:
                target = flapInput * max;
            break;

            default: return;
        }

        // Smooth the scalar angle, not the quaternion
        float angle = Mathf.MoveTowards(currentAngles[surface], target, 180f * Time.deltaTime);
        currentAngles[surface] = angle;

        Vector3 pivot = hingePivots[surface];
        Quaternion q = Quaternion.AngleAxis(angle, hingeAxes[surface]);  // parent space

        // Rotate orientation and orbit position around the hinge line
        t.localRotation = q * restRotations[surface];
        t.localPosition = pivot + q * (restPositions[surface] - pivot);

        if (surface == ControlSurface.RightFlap)
        {
            Debug.Log($"[Rudder] target={target} angle={angle} max={max} " +
                      $"axis={hingeAxes[surface]} pivot={pivot} " +
                      $"localPos={t.localPosition} localRot={t.localRotation.eulerAngles}", t);
        }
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
        AtmosphereUtils.sampleAtmosphereCached(alt, out float a, out float rho);

        // Orientation. Local +X forward, +Y up, +Z left (same as your HUD)
        Vector3 fwd = rigidbody.rotation * Vector3.right;
        Vector3 up = rigidbody.rotation * Vector3.up;
        Vector3 left = rigidbody.rotation * Vector3.forward;

        float heading = Mathf.Atan2(fwd.x, fwd.z);               // 0 = +Z (north), clockwise
        if (heading < 0f) heading += 2f * Mathf.PI;
        float pitch = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f));
        float roll = Mathf.Atan2(left.y, up.y);                 // positive = right wing down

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

        float throttle = (float)engine.Throttle;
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
