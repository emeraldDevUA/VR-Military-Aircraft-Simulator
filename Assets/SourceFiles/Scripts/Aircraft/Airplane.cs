using UnityEngine;
using System.Collections.Generic;

public enum PylonType
{
    Pylon_far_right,
    Pylon_far_left,
    Pylon,
    Pylon1,
    Pylon2,
    Pylon3,
    Pylon4,
    Pylon5,
    Pylon6,
    Pylon7,
    Pylon8,
    Pylon9,
    Pylon10,
    Pylon11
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
    private LiquidFuelEngine engine;
    private readonly Gun gun;

    // Aircraft components
    private readonly Dictionary<WingRole, Wing> wings = new();
    private readonly Dictionary<ControlSurface, Transform> controlSurfaces = new();
    private readonly Dictionary<Pylon, Missile> missiles = new();

    public bool rateDamping = true;      // untick to compare with the bare airframe
    public float rollDamping = 5e4f;    // N*m per rad/s about the forward axis
    public float pitchDamping = 3e5f;    // N*m per rad/s about the wing axis
    public float yawDamping = 3e5f;    // N*m per rad/s about the vertical axis

    // Physics
    private Rigidbody rigidbody;

    public float LastThrust { get; private set; }
    public Vector3 LastThrustVector { get; private set; }

    // Aircraft systems
    public FlapState Flaps { get; private set; }
        = FlapState.Retracted;

    public LandingGearState LandingGear { get; private set; }
        = LandingGearState.Down;

    public float LandingGearTransitionDuration { get; set; } = 3f;
    public Vector3 LandingGearRetractOffset { get; set; } = new Vector3(0f, 1.5f, 0f);
    public float LandingGearHideProgress { get; set; } = 0.3f; // Hide visuals at or below this progress (0 = Up, 1 = Down)
    public bool ClipLandingGearToFuselage { get; set; } = true;
    public float LandingGearClipHeight { get; set; } = -0.25f; // Local Y in gear root space above which retracting gear meshes disappear
    public float LandingGearProgress { get; private set; } = 1f; // 0 = Up, 1 = Down
    public bool IsLandingGearTransitioning { get; private set; }
    public GearPosition GearState => gearPosition;

    private static readonly Vector3 GearDownCenterOfMass = new Vector3(1.6f, 0.0f, 0.0f);
    private static readonly Vector3 GearUpCenterOfMass = new Vector3(-0.001f, 0.036f, 0.0f);

    private readonly List<Transform> landingGearTransforms = new();
    private readonly List<Vector3> landingGearDownLocalPositions = new();
    private readonly List<Renderer> landingGearRenderers = new();
    private readonly List<LandingGearMeshClipper> landingGearClippers = new();
    private readonly List<Collider> landingGearColliders = new();
    private bool landingGearVisible = true;

    public bool AirbrakeEnabled { get; private set; }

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

    public void AddLandingGearPart(Transform part, Transform gearRoot = null)
    {
        if (part == null || landingGearTransforms.Contains(part))
            return;

        landingGearTransforms.Add(part);
        landingGearDownLocalPositions.Add(part.localPosition);

        foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer != null && !landingGearRenderers.Contains(renderer))
            {
                renderer.enabled = landingGearVisible;
                landingGearRenderers.Add(renderer);
            }
        }

        Transform root = gearRoot != null ? gearRoot : (part.parent != null ? part.parent : part);
        foreach (MeshFilter mf in part.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf != null && mf.sharedMesh != null)
            {
                landingGearClippers.Add(new LandingGearMeshClipper(part, root, mf));
            }
        }
    }

    public void AddLandingGearCollider(Collider collider)
    {
        if (collider == null || landingGearColliders.Contains(collider))
            return;

        landingGearColliders.Add(collider);
    }

    public void SetLandingGear(LandingGearState state)
    {
        float targetProgress = state == LandingGearState.Down ? 1f : 0f;
        LandingGear = state;

        if (Mathf.Approximately(LandingGearProgress, targetProgress) || LandingGearTransitionDuration <= 0f)
        {
            CompleteLandingGearTransition(targetProgress);
            return;
        }

        IsLandingGearTransitioning = true;
        gearPosition = GearPosition.Transit;
        SetLandingGearCollidersEnabled(false);
    }

    private void UpdateLandingGear(float deltaTime)
    {
        if (!IsLandingGearTransitioning)
            return;

        float targetProgress = LandingGear == LandingGearState.Down ? 1f : 0f;
        if (LandingGearTransitionDuration <= 0f)
        {
            CompleteLandingGearTransition(targetProgress);
            return;
        }

        float step = deltaTime / LandingGearTransitionDuration;
        LandingGearProgress = Mathf.MoveTowards(LandingGearProgress, targetProgress, step);
        ApplyLandingGearState(LandingGearProgress);

        if (Mathf.Approximately(LandingGearProgress, targetProgress))
        {
            CompleteLandingGearTransition(targetProgress);
        }
    }

    private void CompleteLandingGearTransition(float targetProgress)
    {
        LandingGearProgress = targetProgress;
        ApplyLandingGearState(targetProgress);
        IsLandingGearTransitioning = false;
        bool isDown = LandingGear == LandingGearState.Down;
        gearPosition = isDown ? GearPosition.DownAndLocked : GearPosition.Up;
        SetLandingGearCollidersEnabled(isDown);
    }

    private void ApplyLandingGearState(float progress)
    {
        if (rigidbody != null)
        {
            rigidbody.centerOfMass = Vector3.Lerp(GearUpCenterOfMass, GearDownCenterOfMass, progress);
        }

        Vector3 offset = LandingGearRetractOffset * (1f - progress);
        for (int i = 0; i < landingGearTransforms.Count; i++)
        {
            Transform t = landingGearTransforms[i];
            if (t != null)
                t.localPosition = landingGearDownLocalPositions[i] + offset;
        }

        bool visible = progress > LandingGearHideProgress;
        landingGearVisible = visible;

        if (!ClipLandingGearToFuselage || Mathf.Approximately(progress, 1f))
        {
            for (int i = 0; i < landingGearClippers.Count; i++)
                landingGearClippers[i].RestoreOriginal(visible);
            SetLandingGearVisualsVisible(visible);
        }
        else
        {
            for (int i = 0; i < landingGearClippers.Count; i++)
                landingGearClippers[i].UpdateClip(LandingGearClipHeight, visible);
        }
    }

    public void DisposeLandingGearResources()
    {
        for (int i = 0; i < landingGearClippers.Count; i++)
            landingGearClippers[i].Dispose();
        landingGearClippers.Clear();
    }

    private void SetLandingGearVisualsVisible(bool visible)
    {
        landingGearVisible = visible;
        for (int i = 0; i < landingGearRenderers.Count; i++)
        {
            Renderer renderer = landingGearRenderers[i];
            if (renderer != null)
                renderer.enabled = visible;
        }
    }

    private void SetLandingGearCollidersEnabled(bool enabled)
    {
        for (int i = 0; i < landingGearColliders.Count; i++)
        {
            Collider col = landingGearColliders[i];
            if (col != null)
                col.enabled = enabled;
        }
    }

    public void SetAirbrake(bool enabled)
    {
        AirbrakeEnabled = enabled;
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
        Vector3 thrustVector = rot * Vector3.right * propulsionForce;
        LastThrust = propulsionForce;
        LastThrustVector = thrustVector;
        rigidbody.AddForce(thrustVector);

        wings[WingRole.LeftWing].ControlInput = aileron;
        wings[WingRole.RightWing].ControlInput = -aileron;
        wings[WingRole.ElevatorWing].ControlInput = elevator;
        wings[WingRole.RudderWing].ControlInput = input.rudder;

        AtmosphereUtils.sampleAtmosphereCached(rigidbody.position.y, out _, out float airDensity);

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
    public void UpdateAnimations(FlightInput input)
    {
        AnimateControlSurface(ControlSurface.Rudder, input);
        AnimateControlSurface(ControlSurface.Elevator, input);
        AnimateControlSurface(ControlSurface.LeftAileron, input);
        AnimateControlSurface(ControlSurface.RightAileron, input);
        UpdateLandingGear(Time.deltaTime);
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

    public Transform rudderHingeBottom { get; set; }
    public Transform rudderHingeTop { get; set; }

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

            if (surface == ControlSurface.Rudder)
            {
                if (rudderHingeBottom == null || rudderHingeTop == null)
                {
                    Debug.LogError("Rudder hinge empties are not assigned");
                    continue;
                }

                Vector3 p0 = ToParentSpace(parent, rudderHingeBottom.position);
                Vector3 p1 = ToParentSpace(parent, rudderHingeTop.position);
                Vector3 axis = p1 - p0;

                if (axis.sqrMagnitude < 1e-8f)
                {
                    Debug.LogError("Rudder hinge empties are at the same position");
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

        switch (surface)
        {
            case ControlSurface.LeftAileron: target = controlInput.aileron * max; break;
            case ControlSurface.RightAileron: target = -controlInput.aileron * max; break;
            case ControlSurface.Rudder: target = controlInput.rudder * max; break;
            case ControlSurface.Elevator: target = controlInput.elevator * max; break;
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

        if (surface == ControlSurface.Rudder)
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
    [SerializeField] GearPosition gearPosition = GearPosition.DownAndLocked;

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