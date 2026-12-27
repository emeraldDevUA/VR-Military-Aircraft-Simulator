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

    public bool rateDamping = true;
    public float rollDamping = 35e1f;
    public float pitchDamping = 3e5f;
    public float yawDamping = 3e5f;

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
        if (m_rigidBody == null || m_engine == null)
            return;

        float dt = Time.fixedDeltaTime;

        if (dt <= 0f)
            return;

        Quaternion rot = m_rigidBody.rotation;
        Quaternion inverseOrientation = Quaternion.Inverse(rot);

        Vector3 localVel =
            inverseOrientation * m_rigidBody.linearVelocity;

        float aoaDeg = localVel.x > 0.1f
            ? Mathf.Atan2(-localVel.y, localVel.x) * Mathf.Rad2Deg
            : 0f;

        // 1. PROPULSION
        float propulsionForce = ApplyPropulsion();
        Vector3 forward = rot * Vector3.right;
        Vector3 force = forward * propulsionForce;

        // 2. DESIRED DIRECTION
        Vector3 desiredDir = GetDesiredDirection();

        if (desiredDir.sqrMagnitude < 0.00001f)
        {
            desiredDir = forward.normalized;
        }
        else
        {
            desiredDir.Normalize();
        }

        // 3. CURRENT FLIGHT DIRECTION
        Vector3 velocity = m_rigidBody.linearVelocity;
        Vector3 currentDir;

        const float minimumSpeed = 1f;
        if (velocity.sqrMagnitude > minimumSpeed * minimumSpeed)
        {
            currentDir = velocity.normalized;
        }
        else
        {
            currentDir = forward.normalized;
        }

        // 4. ANGULAR ERROR
        float dot = Mathf.Clamp(
            Vector3.Dot(currentDir, desiredDir),
            -1f,
            1f
        );

        Vector3 cross = Vector3.Cross(currentDir, desiredDir);

        float sinAngle = cross.magnitude;
        float angle = Mathf.Atan2(sinAngle, dot);
        Vector3 rotationErrorWorld = Vector3.zero;

        if (sinAngle > 0.00001f)
        {
            rotationErrorWorld = cross * (angle / sinAngle);
        }
        else if (dot < 0f)
        {
            Vector3 fallbackAxis = Vector3.ProjectOnPlane(
                rot * Vector3.up,
                currentDir
            );

            if (fallbackAxis.sqrMagnitude < 0.00001f)
            {
                fallbackAxis = Vector3.ProjectOnPlane(
                    rot * Vector3.forward,
                    currentDir
                );
            }

            rotationErrorWorld =
                fallbackAxis.normalized * Mathf.PI;
        }

        // 5. GUIDANCE
        Vector3 rotationErrorLocal =
            inverseOrientation * rotationErrorWorld;

        UpdateGuidance(rotationErrorLocal, dt);

        // 6. CONTROL SURFACES
        ApplyControlSurfaces(
            inverseOrientation
        );

        // 7. RATE DAMPING
        ApplyRateDamping(rot, inverseOrientation);

        // 8. DEBUG
        DrawDebug(
            force,
            desiredDir,
            currentDir,
            forward
        );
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
                return Mathf.Clamp(-input.pitch + input.roll, -1f, 1f);

            case MissileControlSurface.TailFinRight:
                return Mathf.Clamp(-input.pitch - input.roll, -1f, 1f);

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
