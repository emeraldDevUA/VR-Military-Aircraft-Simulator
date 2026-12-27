using UnityEngine;

/// <summary>
/// Anti-air missile driven by <see cref="LQRAttitude"/> instead of axis-switching PID loops.
/// Reuses <see cref="ProportionalNavigation"/> and the missile's aerodynamic <see cref="Wing"/> surfaces.
/// </summary>
public class LQRAntiAirMissile : AntiAirMissile
{
    // Defaults match MissileWings.AddAim120Wings + NASA_AMES_63A108_MOD_Re1e6 (MaxCl ≈ 1.4808).
    private const float DefaultPitchYawTorquePerPa = 0.16585f;
    private const float DefaultRollTorquePerPa = 0.03607f;
    private const float DefaultPnLookAheadTime = 0.5f;
    private const float DiscreteStabilityLimit = 0.45f; // max K2 * dt / I for FixedUpdate stability

    // Guidance tuning
    public float PnN { get; set; } = 4f;
    public float PnMaxAcceleration { get; set; } = 300f;
    public float PnHitRadius { get; set; } = 3f;
    public float PnPursuitAngle { get; set; } = 45f;
    public float PnLookAheadTime { get; set; } = DefaultPnLookAheadTime;
    public float MaxAoADegrees { get; set; } = 15f;
    public bool UseGravityCompensation { get; set; } = true;
    public float MidBodyWingArea { get; set; } = 0.08f;
    public float MidBodyClAlphaPerRad { get; set; } = 5.0f;

    // LQR tuning (Bryson's rule: q = 1 / max²)
    public float PitchYawEMax { get; set; } = 0.08f;
    public float PitchYawWMax { get; set; } = 2.5f;
    public float PitchYawUMax { get; set; } = 3000f;

    public float RollEMax { get; set; } = 0.35f;
    public float RollWMax { get; set; } = 3.0f;
    public float RollUMax { get; set; } = 50f;

    // Aerodynamic surface mapping
    public bool UseDynamicPressureScheduling { get; set; } = true;
    public bool UseAeroTrimFeedforward { get; set; } = true;
    public float PitchYawTorquePerPa { get; set; } = DefaultPitchYawTorquePerPa;
    public float RollTorquePerPa { get; set; } = DefaultRollTorquePerPa;
    public float MinSchedulingSpeed { get; set; } = 20f;

    // Diagnostics
    public LQRAttitude PitchYawLqr { get; private set; }
    public LQRAttitude RollLqr { get; private set; }
    public Vector3 LastDesiredDirection { get; private set; }
    public Vector3 LastCommandedTorqueLocal { get; private set; }
    public MissileInput LastControlInput => internalInput;

    private float lastDt;
    private Vector3 lastInertia = Vector3.zero;
    private float currentAirDensity = 1.225f;
    private float lastThrustAcceleration;

    public LQRAntiAirMissile(
        Rigidbody rigidBody,
        HomingSystem homingSystem,
        Engine engine)
        : base(rigidBody, homingSystem, engine)
    {
        // LQR provides its own rate damping (-K2 * ω); stacking Missile's large
        // artificial damping constants (e.g. 3e5) causes overdamping or blow-up.
        rateDamping = false;
        RebuildGuidance();
    }

    public void RebuildGuidance()
    {
        guidanceBlock.m_proportionalNavigation = new ProportionalNavigation(
            PnN,
            PnMaxAcceleration,
            PnHitRadius,
            PnPursuitAngle
        );

        lastInertia = Vector3.zero;
    }

    public void ConfigureLqr(
        float pitchYawEMax,
        float pitchYawWMax,
        float pitchYawUMax,
        float rollEMax,
        float rollWMax,
        float rollUMax)
    {
        PitchYawEMax = pitchYawEMax;
        PitchYawWMax = pitchYawWMax;
        PitchYawUMax = pitchYawUMax;
        RollEMax = rollEMax;
        RollWMax = rollWMax;
        RollUMax = rollUMax;
        lastInertia = Vector3.zero;
    }

    public override void ResetControllers()
    {
        base.ResetControllers();
        LastDesiredDirection = Vector3.zero;
        LastCommandedTorqueLocal = Vector3.zero;
        internalInput.Clear();
        lastInertia = Vector3.zero;
    }

    protected override void OnAttack()
    {
        RebuildGuidance();
        ResetControllers();
    }

    protected override float ApplyPropulsion()
    {
        // Missile.ApplyPropulsion() negates thrust for models oriented along -X (e.g. FP-5),
        // whereas Release(planeRb, launchDirection, launchSpeed) aligns local +X with velocity
        // and Wing.ChordAxis is Vector3.right. Push forward along +X.
        float propulsionForce = (float)m_engine.ComputePropulsionForce();
        Vector3 forward = m_rigidBody.rotation * Vector3.right;
        m_rigidBody.AddForce(forward * propulsionForce);
        m_engine.Update(Time.fixedDeltaTime);
        return propulsionForce;
    }

    protected override Vector3 GetDesiredDirection()
    {
        if (guidanceBlock.m_homingSystem == null || m_rigidBody == null)
            return Vector3.zero;

        if (!guidanceBlock.m_homingSystem.ValidateLock())
            return Vector3.zero;

        Target target = guidanceBlock.m_homingSystem.LockedTarget;
        if (target == null || target.RigidBody == null ||
            guidanceBlock.m_proportionalNavigation == null)
            return Vector3.zero;

        guidanceBlock.m_homingSystem.Position = m_rigidBody.position;
        Vector3 toTarget = target.RigidBody.worldCenterOfMass - m_rigidBody.position;
        Vector3 velocity = m_rigidBody.linearVelocity;

        PNCommand command = guidanceBlock.m_proportionalNavigation.Compute(
            m_rigidBody.position,
            velocity,
            target.RigidBody.worldCenterOfMass,
            target.RigidBody.linearVelocity
        );
        LastPNStatus = command.Status;

        if (command.Status == PNStatus.Hit)
            return velocity.sqrMagnitude > 0.00001f ? velocity.normalized : Vector3.zero;

        if (command.Status == PNStatus.Guiding)
        {
            float speed = velocity.magnitude;
            Vector3 velDir = speed > 1f
                ? velocity / speed
                : (m_rigidBody.rotation * Vector3.right).normalized;

            Vector3 aCmd = command.Acceleration;
            if (UseGravityCompensation && m_rigidBody.useGravity)
            {
                Vector3 gPerp = Physics.gravity - velDir * Vector3.Dot(Physics.gravity, velDir);
                aCmd -= gPerp;
            }

            float dynamicPressure = 0.5f * currentAirDensity * speed * speed;
            float mass = Mathf.Max(m_rigidBody.mass, 0.001f);
            float aeroAccelPerRad = MidBodyWingArea > 0f
                ? (2f * dynamicPressure * MidBodyWingArea * MidBodyClAlphaPerRad) / mass
                : 0f;
            float totalAccelPerRad = lastThrustAcceleration + aeroAccelPerRad;

            if (totalAccelPerRad > 1f)
            {
                float aMag = aCmd.magnitude;
                if (aMag < 0.001f)
                    return velDir;

                float maxAoARad = Mathf.Clamp(MaxAoADegrees, 1f, 89f) * Mathf.Deg2Rad;
                float alphaDes = MidBodyWingArea > 0f
                    ? Mathf.Clamp(aMag / totalAccelPerRad, 0f, maxAoARad)
                    : Mathf.Asin(Mathf.Clamp(aMag / lastThrustAcceleration, 0f, Mathf.Sin(maxAoARad)));

                Vector3 desired = velDir * Mathf.Cos(alphaDes) + (aCmd / aMag) * Mathf.Sin(alphaDes);
                if (desired.sqrMagnitude > 0.00001f)
                    return desired.normalized;
            }

            return LQRAttitude.DesiredDirection(velocity, aCmd, PnLookAheadTime, toTarget);
        }

        return toTarget.sqrMagnitude > 0.00001f
            ? toTarget.normalized
            : Vector3.zero;
    }

    public override void computeForces()
    {
        if (m_rigidBody == null || m_engine == null)
            return;

        float dt = Time.fixedDeltaTime;
        if (dt <= 0f)
            return;

        EnsureLqrControllers(dt);

        Quaternion rot = m_rigidBody.rotation;
        Quaternion inverseOrientation = Quaternion.Inverse(rot);
        Vector3 forward = rot * Vector3.right;
        Vector3 velocity = m_rigidBody.linearVelocity;

        AtmosphereUtils.sampleAtmosphereCached(
            m_rigidBody.position.y,
            out _,
            out currentAirDensity
        );

        // 1. PROPULSION
        float propulsionForce = ApplyPropulsion();
        float mass = Mathf.Max(m_rigidBody.mass, 0.001f);
        lastThrustAcceleration = Mathf.Abs(propulsionForce) / mass;
        Vector3 force = forward * propulsionForce;

        // 2. DESIRED DIRECTION (PN -> thrust-matched nose direction)
        Vector3 desiredDir = GetDesiredDirection();
        if (desiredDir.sqrMagnitude < 0.00001f)
            desiredDir = forward;
        else
            desiredDir.Normalize();
        LastDesiredDirection = desiredDir;

        // 3. LQR ATTITUDE CONTROL (nose +X toward desiredDir, roll toward targetRoll)
        Vector3 omegaWorld = m_rigidBody.angularVelocity;
        Vector3 omegaLocal = inverseOrientation * omegaWorld;

        // Strip roll rate before pitch/yaw LQR so roll maneuvers never fight pitch/yaw damping.
        Vector3 omegaPerp = omegaWorld - forward * Vector3.Dot(omegaWorld, forward);
        Vector3 torquePyWorld = PitchYawLqr.ComputeTorque(forward, desiredDir, omegaPerp);
        Vector3 torquePyLocal = inverseOrientation * torquePyWorld;

        float rollErrorRad = Mathf.DeltaAngle(GetCurrentRoll(), targetRoll) * Mathf.Deg2Rad;
        float torqueRoll = Mathf.Clamp(
            RollLqr.K1 * rollErrorRad - RollLqr.K2 * omegaLocal.x,
            -RollLqr.UMax,
            RollLqr.UMax
        );

        // Cancel zero-deflection aerodynamic restoring torque so LQR does not hold a large
        // steady-state attitude error just to fight weathercock stability.
        if (UseAeroTrimFeedforward)
        {
            Vector3 trimTorqueLocal = ComputeZeroDeflectionAeroTorqueLocal(inverseOrientation);
            torquePyLocal.y -= trimTorqueLocal.y;
            torquePyLocal.z -= trimTorqueLocal.z;
        }

        LastCommandedTorqueLocal = new Vector3(torqueRoll, torquePyLocal.y, torquePyLocal.z);

        // 4. TORQUE -> NORMALIZED CONTROL SURFACE INPUTS [-1, 1]
        float pitchYawDenom = PitchYawLqr.UMax;
        float rollDenom = RollLqr.UMax;

        if (UseDynamicPressureScheduling)
        {
            float effectiveSpeed = Mathf.Max(velocity.magnitude, MinSchedulingSpeed);
            float dynamicPressure = 0.5f * currentAirDensity * effectiveSpeed * effectiveSpeed;
            pitchYawDenom = Mathf.Max(dynamicPressure * PitchYawTorquePerPa, 1f);
            rollDenom = Mathf.Max(dynamicPressure * RollTorquePerPa, 1f);
        }

        internalInput.yaw = Mathf.Clamp(torquePyLocal.y / pitchYawDenom, -1f, 1f);
        internalInput.pitch = Mathf.Clamp(torquePyLocal.z / pitchYawDenom, -1f, 1f);

        // Prioritize pitch/yaw over roll so roll stabilization never saturates high-G turns.
        float rollHeadroom = Mathf.Max(0f, 1f - Mathf.Max(Mathf.Abs(internalInput.yaw), Mathf.Abs(internalInput.pitch)));
        float rawRoll = Mathf.Clamp(torqueRoll / rollDenom, -1f, 1f);
        internalInput.roll = Mathf.Clamp(rawRoll, -rollHeadroom, rollHeadroom);

        // 5. CONTROL SURFACES & OPTIONAL RATE DAMPING
        ApplyControlSurfaces(inverseOrientation);
        ApplyRateDamping(rot, inverseOrientation);

        // 6. DEBUG
        Vector3 currentDir = velocity.sqrMagnitude > 1f ? velocity.normalized : forward;
        DrawDebug(force, desiredDir, currentDir, forward);
    }

    protected override void UpdateGuidance(Vector3 rotationErrorLocal, float dt)
    {
        // Unused: LQRAntiAirMissile computes simultaneous pitch/yaw/roll in computeForces().
    }

    protected override float GetDeflection(
        MissileInput input,
        MissileControlSurface surface)
    {
        // Fix TailFinLeft/Right roll signs so all 4 tail fins contribute roll torque
        // in the same direction (in Missile.GetDeflection they cancel TailFinTop/Bottom).
        switch (surface)
        {
            case MissileControlSurface.TailFinTop:
                return Mathf.Clamp(input.yaw + input.roll, -1f, 1f);

            case MissileControlSurface.TailFinBottom:
                return Mathf.Clamp(input.yaw - input.roll, -1f, 1f);

            case MissileControlSurface.TailFinLeft:
                return Mathf.Clamp(-input.pitch - input.roll, -1f, 1f);

            case MissileControlSurface.TailFinRight:
                return Mathf.Clamp(-input.pitch + input.roll, -1f, 1f);

            default:
                return base.GetDeflection(input, surface);
        }
    }

    private void EnsureLqrControllers(float dt)
    {
        Vector3 inertia = m_rigidBody != null ? m_rigidBody.inertiaTensor : Vector3.one;
        float iRoll = Mathf.Max(inertia.x, 1e-3f);
        float iPitchYaw = Mathf.Max(0.5f * (inertia.y + inertia.z), 1e-3f);

        if (PitchYawLqr != null &&
            RollLqr != null &&
            Mathf.Approximately(dt, lastDt) &&
            (inertia - lastInertia).sqrMagnitude < 1e-6f)
        {
            return;
        }

        lastDt = dt;
        lastInertia = inertia;

        float safePyUMax = CapUMaxForStability(iPitchYaw, PitchYawEMax, PitchYawWMax, PitchYawUMax, dt);
        float safeRollUMax = CapUMaxForStability(iRoll, RollEMax, RollWMax, RollUMax, dt);

        PitchYawLqr = new LQRAttitude(iPitchYaw, PitchYawEMax, PitchYawWMax, safePyUMax);
        RollLqr = new LQRAttitude(iRoll, RollEMax, RollWMax, safeRollUMax);
    }

    private static float CapUMaxForStability(float inertia, float eMax, float wMax, float requestedUMax, float dt)
    {
        // Keep K2 * dt / I <= DiscreteStabilityLimit for forward-Euler / FixedUpdate stability.
        // K2 = sqrt((u / wMax)² + (2 * I / eMax) * u) <= k2Limit
        float k2Limit = DiscreteStabilityLimit * inertia / dt;
        float a = 1f / (wMax * wMax);
        float b = 2f * inertia / eMax;
        float discriminant = b * b + 4f * a * k2Limit * k2Limit;
        float uSafe = (-b + Mathf.Sqrt(discriminant)) / (2f * a);
        return Mathf.Max(1e-3f, Mathf.Min(requestedUMax, uSafe));
    }

    private Vector3 ComputeZeroDeflectionAeroTorqueLocal(Quaternion inverseOrientation)
    {
        Vector3 totalTorqueLocal = Vector3.zero;
        foreach (Wing wing in wings.Values)
        {
            float savedInput = wing.ControlInput;
            wing.ControlInput = 0f;
            Vector3 worldForce = wing.ComputeForce(m_rigidBody, inverseOrientation, currentAirDensity);
            wing.ControlInput = savedInput;

            Vector3 localForce = inverseOrientation * worldForce;
            totalTorqueLocal += Vector3.Cross(wing.Displacement, localForce);
        }

        return totalTorqueLocal;
    }
}
