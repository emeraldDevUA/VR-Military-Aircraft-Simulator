using System.Collections.Generic;
using UnityEngine;

public enum MissileControlSurface
{
    CanardTop,
    CanardBottom,
    CanardLeft,
    CanardRight,

    WingTop,
    WingBottom,
    WingLeft,
    WingRight,

    TailFinTop,
    TailFinBottom,
    TailFinLeft,
    TailFinRight,

    RolleronLeft,
    RolleronRight
}

public struct GuidanceBlock{
     public HomingSystem m_homingSystem;
     public ProportionalNavigation m_proportionalNavigation;
}

public class Missile
{
    protected Rigidbody m_rigidBody;
    protected Engine m_engine;
    protected GuidanceBlock guidanceBlock;

    protected readonly Dictionary<MissileControlSurface, Wing> wings = new();

    private const float DiscreteStabilityLimit = 0.45f; // max K2 * dt / I for FixedUpdate stability

    public bool rateDamping = false;
    public float rollDamping = 35e1f;
    public float pitchDamping = 3e5f;
    public float yawDamping = 3e5f;

    // LQR tuning (Bryson's rule: q = 1 / max²)
    public float PitchYawEMax { get; set; } = 0.08f;
    public float PitchYawWMax { get; set; } = 2.5f;
    public float PitchYawUMax { get; set; } = 3000f;

    public float RollEMax { get; set; } = 0.35f;
    public float RollWMax { get; set; } = 3.0f;
    public float RollUMax { get; set; } = 50f;

    // Aerodynamic surface mapping (TorquePerPa <= 0 auto-computes from registered wings)
    public bool UseDynamicPressureScheduling { get; set; } = true;
    public bool UseAeroTrimFeedforward { get; set; } = true;
    public float PitchYawTorquePerPa { get; set; }
    public float RollTorquePerPa { get; set; }
    public float MinSchedulingSpeed { get; set; } = 20f;

    // Diagnostics
    public LQRAttitude PitchYawLqr { get; protected set; }
    public LQRAttitude RollLqr { get; protected set; }
    public Vector3 LastDesiredDirection { get; protected set; }
    public Vector3 LastCommandedTorqueLocal { get; protected set; }
    public MissileInput LastControlInput => internalInput;

    protected float currentAirDensity = 1.225f;
    protected float lastThrustAcceleration;

    private float lastLqrDt;
    private Vector3 lastLqrInertia = Vector3.zero;
    private bool controlAuthorityDirty = true;
    private float autoPitchTorquePerPa;
    private float autoYawTorquePerPa;
    private float autoRollTorquePerPa;
    private readonly MissileInput probeInput = new MissileInput();

    protected PIDController aoaLimiter = new PIDController(0.095f, 0.05f, 0.005f);
    protected PIDController aoaLowerLimiter = new PIDController(0.06f, 0.05f, 0.005f);

    protected PIDController yawPid = new PIDController(0.095f, 0.01f, 0.01f);
    protected PIDController pitchPid = new PIDController(0.13f, 0.04f, 0.01f);
    protected PIDController rollPid = new PIDController(0.095f, 0.04f, 0.03f);

    protected MissileInput internalInput = new MissileInput();

    protected float eps = 3f;
    protected float targetRoll = 0f;

    public Missile(
        Rigidbody rigidBody,
        HomingSystem homingSystem,
        Engine engine)
    {
        m_rigidBody = rigidBody;
        guidanceBlock.m_homingSystem = homingSystem;
        m_engine = engine;
    }

    // ==================================================
    // PUBLIC API
    // ==================================================

    public virtual void ResetControllers()
    {
        aoaLimiter.Reset();
        aoaLowerLimiter.Reset();
        yawPid.Reset();
        pitchPid.Reset();
        rollPid.Reset();
        LastDesiredDirection = Vector3.zero;
        LastCommandedTorqueLocal = Vector3.zero;
        internalInput.Clear();
        lastLqrInertia = Vector3.zero;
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
        lastLqrInertia = Vector3.zero;
    }

    protected void InvalidateLqrControllers()
    {
        lastLqrInertia = Vector3.zero;
    }

    // Original method signature preserved.
    public virtual void computeForces(MissileInput input)
    {
        if (m_rigidBody == null || m_engine == null)
            return;

        ApplyPropulsion();

        foreach (var record in wings)
        {
            record.Value.ControlInput =
                GetDeflection(input, record.Key);
        }

        foreach (Wing wing in wings.Values)
        {
            wing.Apply(m_rigidBody);
        }
    }

    // Original method signature preserved.
    public virtual void computeForces()
    {
        ComputeLqrForces();
    }

    protected void ComputeLqrForces()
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

        // 2. DESIRED DIRECTION
        Vector3 desiredDir = GetDesiredDirection();
        if (desiredDir.sqrMagnitude < 0.00001f)
            desiredDir = forward;
        else
            desiredDir.Normalize();
        LastDesiredDirection = desiredDir;

        // 3. LQR ATTITUDE CONTROL (nose +X toward desiredDir, roll toward targetRoll)
        ApplyLqrAttitudeControl(inverseOrientation, forward, velocity, desiredDir);

        // 4. CONTROL SURFACES & OPTIONAL RATE DAMPING
        ApplyControlSurfaces(inverseOrientation);
        ApplyRateDamping(rot, inverseOrientation);

        // 5. DEBUG
        Vector3 currentDir = velocity.sqrMagnitude > 1f ? velocity.normalized : forward;
        DrawDebug(force, desiredDir, currentDir, forward);
    }

    protected void ApplyLqrAttitudeControl(
        Quaternion inverseOrientation,
        Vector3 forward,
        Vector3 velocity,
        Vector3 desiredDir)
    {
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

        // Map torque -> normalized control surface inputs [-1, 1]
        float pitchDenom = PitchYawLqr.UMax;
        float yawDenom = PitchYawLqr.UMax;
        float rollDenom = RollLqr.UMax;

        if (UseDynamicPressureScheduling)
        {
            if (controlAuthorityDirty)
                RecomputeAutoControlAuthority();

            float pitchCoeff = PitchYawTorquePerPa > 0f ? PitchYawTorquePerPa : autoPitchTorquePerPa;
            float yawCoeff = PitchYawTorquePerPa > 0f ? PitchYawTorquePerPa : autoYawTorquePerPa;
            float rollCoeff = RollTorquePerPa > 0f ? RollTorquePerPa : autoRollTorquePerPa;

            float effectiveSpeed = Mathf.Max(velocity.magnitude, MinSchedulingSpeed);
            float dynamicPressure = 0.5f * currentAirDensity * effectiveSpeed * effectiveSpeed;
            pitchDenom = Mathf.Max(dynamicPressure * pitchCoeff, 1f);
            yawDenom = Mathf.Max(dynamicPressure * yawCoeff, 1f);
            rollDenom = Mathf.Max(dynamicPressure * rollCoeff, 1f);
        }

        internalInput.yaw = Mathf.Clamp(torquePyLocal.y / yawDenom, -1f, 1f);
        internalInput.pitch = Mathf.Clamp(torquePyLocal.z / pitchDenom, -1f, 1f);

        // Prioritize pitch/yaw over roll so roll stabilization never saturates high-G turns.
        float rollHeadroom = Mathf.Max(0f, 1f - Mathf.Max(Mathf.Abs(internalInput.yaw), Mathf.Abs(internalInput.pitch)));
        float rawRoll = Mathf.Clamp(torqueRoll / rollDenom, -1f, 1f);
        internalInput.roll = Mathf.Clamp(rawRoll, -rollHeadroom, rollHeadroom);
    }

    protected void EnsureLqrControllers(float dt)
    {
        Vector3 inertia = m_rigidBody != null ? m_rigidBody.inertiaTensor : Vector3.one;
        float iRoll = Mathf.Max(inertia.x, 1e-3f);
        float iPitchYaw = Mathf.Max(0.5f * (inertia.y + inertia.z), 1e-3f);

        if (PitchYawLqr != null &&
            RollLqr != null &&
            Mathf.Approximately(dt, lastLqrDt) &&
            (inertia - lastLqrInertia).sqrMagnitude < 1e-6f)
        {
            return;
        }

        lastLqrDt = dt;
        lastLqrInertia = inertia;

        float safePyUMax = CapUMaxForStability(iPitchYaw, PitchYawEMax, PitchYawWMax, PitchYawUMax, dt);
        float safeRollUMax = CapUMaxForStability(iRoll, RollEMax, RollWMax, RollUMax, dt);

        PitchYawLqr = new LQRAttitude(iPitchYaw, PitchYawEMax, PitchYawWMax, safePyUMax);
        RollLqr = new LQRAttitude(iRoll, RollEMax, RollWMax, safeRollUMax);
    }

    protected static float CapUMaxForStability(float inertia, float eMax, float wMax, float requestedUMax, float dt)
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

    protected Vector3 ComputeZeroDeflectionAeroTorqueLocal(Quaternion inverseOrientation)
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

    private void RecomputeAutoControlAuthority()
    {
        autoPitchTorquePerPa = 0f;
        autoYawTorquePerPa = 0f;
        autoRollTorquePerPa = 0f;

        foreach (var record in wings)
        {
            Wing wing = record.Value;
            float forcePerPa = wing.ControlForcePerPa;
            if (forcePerPa <= 0f)
                continue;

            Vector3 unitTorque = Vector3.Cross(wing.Displacement, wing.WingNormal) * forcePerPa;

            probeInput.Clear();
            probeInput.pitch = 1f;
            autoPitchTorquePerPa += unitTorque.z * GetDeflection(probeInput, record.Key);

            probeInput.Clear();
            probeInput.yaw = 1f;
            autoYawTorquePerPa += unitTorque.y * GetDeflection(probeInput, record.Key);

            probeInput.Clear();
            probeInput.roll = 1f;
            autoRollTorquePerPa += unitTorque.x * GetDeflection(probeInput, record.Key);
        }

        autoPitchTorquePerPa = Mathf.Abs(autoPitchTorquePerPa);
        autoYawTorquePerPa = Mathf.Abs(autoYawTorquePerPa);
        autoRollTorquePerPa = Mathf.Abs(autoRollTorquePerPa);
        controlAuthorityDirty = false;
    }

    // ==================================================
    // VIRTUAL GUIDANCE METHODS
    // ==================================================

    protected virtual Vector3 GetDesiredDirection()
    {
        // Original default behavior:
        // Azimuth = 0, Elevation = 0.

        return CoordinateConverter.SphericalToCartesian(
            1f,
            3.14f/2.0f,
            0.01f
        ).normalized;
    }

    protected virtual void UpdateGuidance(
        Vector3 rotationErrorLocal,
        float dt)
    {
        internalInput.yaw = yawPid.Calculate(
            0f,
            rotationErrorLocal.y,
            dt
        );

        internalInput.pitch = pitchPid.Calculate(
            0f,
            rotationErrorLocal.z,
            dt
        );

        internalInput.roll = CalculateRollInput(dt);

    }


    protected virtual float GetCurrentRoll()
    {
        Vector3 forward = m_rigidBody.rotation * Vector3.right;

        Vector3 referenceUp = Vector3.up;

        Vector3 referenceRight =
            Vector3.Cross(referenceUp, forward).normalized;

        Vector3 currentUp =
            Vector3.ProjectOnPlane(
                m_rigidBody.rotation * Vector3.up,
                forward
            ).normalized;

        float roll = Vector3.SignedAngle(
            referenceUp,
            currentUp,
            forward
        );

        return roll;
    }

    protected virtual float CalculateRollInput(float dt)
    {
        float currentRoll = GetCurrentRoll();
        float rollError = Mathf.DeltaAngle(currentRoll, targetRoll);

        float output = rollPid.Calculate(0f, rollError, dt);


        return Mathf.Clamp(output, -1f, 1f);
    }

    protected virtual float ApplyPropulsion()
    {
        float propulsionForce =
            -(float)m_engine.ComputePropulsionForce();

        Vector3 forward =
            m_rigidBody.rotation * Vector3.right;

        m_rigidBody.AddForce(forward * propulsionForce);

        m_engine.Update(Time.fixedDeltaTime);

        return propulsionForce;
    }

    protected virtual void ApplyControlSurfaces(
        Quaternion inverseOrientation)
    {
        AtmosphereUtils.sampleAtmosphereCached(
            m_rigidBody.position.y,
            out _,
            out float airDensity
        );

        foreach (var record in wings)
        {
            record.Value.ControlInput =
                GetDeflection(internalInput, record.Key);

            record.Value.Apply(
                m_rigidBody,
                inverseOrientation,
                airDensity
            );

            record.Value.DrawDebug(m_rigidBody);
        }
    }

    protected virtual void ApplyRateDamping(
        Quaternion rot,
        Quaternion inverseOrientation)
    {
        if (!rateDamping)
            return;

        Vector3 wl =
            inverseOrientation * m_rigidBody.angularVelocity;

        Vector3 damp = new Vector3(
            -rollDamping * wl.x,
            -yawDamping * wl.y,
            -pitchDamping * wl.z
        );

        m_rigidBody.AddTorque(rot * damp);
    }

    protected virtual void DrawDebug(
        Vector3 force,
        Vector3 desiredDir,
        Vector3 currentDir,
        Vector3 forward)
    {
        Debug.DrawRay(
            m_rigidBody.position,
            force * 0.01f,
            Color.red
        );

        Debug.DrawRay(
            m_rigidBody.position,
            desiredDir * 5f,
            Color.green
        );

        Debug.DrawRay(
            m_rigidBody.position,
            currentDir * 5f,
            Color.cyan
        );

        Debug.DrawRay(
            m_rigidBody.position,
            forward * 5f,
            Color.yellow
        );
    }

    // ==================================================
    // LOCKING AND ATTACK
    // ==================================================

    public virtual void TryLock(Target target)
    {
        guidanceBlock.m_homingSystem?.TryLock(target);
    }

    public virtual void Attack()
    {
        OnAttack();
    }

    protected virtual void OnAttack()
    {
        // Base missile has no additional attack behavior.
    }

    public virtual void Detonate()
    {
        if (guidanceBlock.m_homingSystem?.LockedTarget == null)
            return;

        Rigidbody lockedBody =
            guidanceBlock.m_homingSystem.LockedTarget.RigidBody;

        if (lockedBody == null)
            return;

        if (Vector3.Distance(
            guidanceBlock.m_homingSystem.Position,
            lockedBody.position) <= eps)
        {
            OnDetonation();
        }
    }

    protected virtual void OnDetonation()
    {
        // TODO: Trigger warhead.
    }

    // ==================================================
    // WINGS
    // ==================================================

    public virtual void AddWing(
        MissileControlSurface role,
        Wing wing)
    {
        if (wing == null)
            return;

        wings[role] = wing;
        controlAuthorityDirty = true;
    }

    protected virtual float GetDeflection(
        MissileInput input,
        MissileControlSurface surface)
    {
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

            case MissileControlSurface.CanardTop:
                return Mathf.Clamp(-input.yaw + input.roll, -1f, 1f);

            case MissileControlSurface.CanardBottom:
                return Mathf.Clamp(-input.yaw - input.roll, -1f, 1f);

            case MissileControlSurface.CanardLeft:
                return Mathf.Clamp(input.pitch - input.roll, -1f, 1f);

            case MissileControlSurface.CanardRight:
                return Mathf.Clamp(input.pitch + input.roll, -1f, 1f);

            default:
                return 0f;
        }
    }

    // ==================================================
    // RELEASE
    // ==================================================

    public virtual void Release(Rigidbody planeRb)
    {
        if (m_rigidBody == null || planeRb == null)
            return;

        m_rigidBody.transform.SetParent(null, true);

        m_rigidBody.isKinematic = false;
        m_rigidBody.useGravity = true;

        m_rigidBody.linearVelocity = planeRb.linearVelocity;
        m_rigidBody.angularVelocity = planeRb.angularVelocity;

        foreach (Collider c in
            m_rigidBody.GetComponentsInChildren<Collider>())
        {
            c.enabled = true;

            foreach (Collider planeCol in
                planeRb.GetComponentsInChildren<Collider>())
            {
                Physics.IgnoreCollision(c, planeCol);
            }
        }
    }

    /// <summary>Launch this missile with its local +X axis aligned to the launch direction.</summary>
    public virtual void Release(Rigidbody planeRb, Vector3 launchDirection, float launchSpeed)
    {
        if (m_rigidBody == null || launchDirection.sqrMagnitude < 0.00001f)
            return;

        Vector3 direction = launchDirection.normalized;
        Quaternion launchRotation = Quaternion.FromToRotation(Vector3.right, direction);
        m_rigidBody.transform.SetParent(null, true);
        // Set both Transform and Rigidbody rotation before leaving kinematic mode
        // so PhysX does not snap back to the prefab's old orientation on the next step.
        m_rigidBody.transform.rotation = launchRotation;
        m_rigidBody.rotation = launchRotation;
        Physics.SyncTransforms();
        m_rigidBody.isKinematic = false;
        m_rigidBody.useGravity = true;
        m_rigidBody.linearVelocity = (planeRb != null ? planeRb.linearVelocity : Vector3.zero)
            + direction * Mathf.Max(0f, launchSpeed);
        m_rigidBody.angularVelocity = planeRb != null ? planeRb.angularVelocity : Vector3.zero;

        if (planeRb == null)
            return;

        foreach (Collider missileCollider in m_rigidBody.GetComponentsInChildren<Collider>())
        {
            missileCollider.enabled = true;
            foreach (Collider planeCollider in planeRb.GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(missileCollider, planeCollider);
        }
    }
}
