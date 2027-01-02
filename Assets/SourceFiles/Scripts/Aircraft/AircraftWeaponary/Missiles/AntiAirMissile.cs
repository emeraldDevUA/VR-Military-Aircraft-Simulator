using UnityEngine;

public class AntiAirMissile : Missile
{
    private enum GuidanceAxis
    {
        None,
        Yaw,
        Pitch,
        Roll
    }

    private GuidanceAxis activeGuidanceAxis;
    private float rollCommand;
    private const float PnLookAheadTime = 0.5f;
     public PNStatus LastPNStatus { get; protected set; } = PNStatus.NotClosing;

    public AntiAirMissile(
        Rigidbody rigidBody,
        HomingSystem homingSystem,
        Engine engine)
        : base(rigidBody, homingSystem, engine)
    {
        guidanceBlock.m_proportionalNavigation = new ProportionalNavigation();
        rateDamping = true;
        rollDamping = 35e1f;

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
        PNCommand command = guidanceBlock.m_proportionalNavigation.Compute(
            m_rigidBody.position,
            m_rigidBody.linearVelocity,
            target.RigidBody.worldCenterOfMass,
            target.RigidBody.linearVelocity
        );
        LastPNStatus = command.Status;

        if (command.Status == PNStatus.Guiding)
        {
            // PN gives lateral acceleration. Aim along the velocity predicted
            // after a short look-ahead so the attitude controller can realize it.
            Vector3 predictedVelocity =
                m_rigidBody.linearVelocity + command.Acceleration * PnLookAheadTime;
            if (predictedVelocity.sqrMagnitude > 0.00001f)
                return predictedVelocity.normalized;
        }

        // PN has no acceleration command when not closing. Point at the target
        // until a closing course is established, then PN takes over.
        return toTarget.sqrMagnitude > 0.00001f
            ? toTarget.normalized
            : Vector3.zero;
    }

    protected override void OnAttack()
    {
        ResetControllers();
        activeGuidanceAxis = GuidanceAxis.None;
        rollCommand = 0f;

        // Anti-air-specific launch initialization can go here.
    }

    protected override void OnDetonation()
    {
        // Trigger anti-air warhead here.
        // For example: m_warhead.Detonate();
    }

    protected override void UpdateGuidance(
        Vector3 rotationErrorLocal,
        float dt)
    {
        const float rollPriorityDegrees = 25f;
        const float axisDeadbandDegrees = 3f;
        const float rollSettleRateDegrees = 5f;
        const float switchHysteresisDegrees = 4f;

        float yawErrorDegrees = Mathf.Abs(rotationErrorLocal.y) * Mathf.Rad2Deg;
        float pitchErrorDegrees = Mathf.Abs(rotationErrorLocal.z) * Mathf.Rad2Deg;
        float rollErrorDegrees = Mathf.Abs(
            Mathf.DeltaAngle(GetCurrentRoll(), targetRoll));
        float localRollRateDegrees =
            (Quaternion.Inverse(m_rigidBody.rotation) * m_rigidBody.angularVelocity).x
            * Mathf.Rad2Deg;

        // Correct substantial bank first. Otherwise, settle the current pitch or
        // yaw axis before switching to whichever remaining error is larger.
        if (rollErrorDegrees > rollPriorityDegrees)
        {
            activeGuidanceAxis = GuidanceAxis.Roll;
        }
        else if (activeGuidanceAxis == GuidanceAxis.Roll &&
                 rollErrorDegrees <= axisDeadbandDegrees &&
                 Mathf.Abs(localRollRateDegrees) <= rollSettleRateDegrees)
        {
            activeGuidanceAxis = GuidanceAxis.None;
        }

        if (activeGuidanceAxis == GuidanceAxis.Yaw &&
            (yawErrorDegrees <= axisDeadbandDegrees ||
             pitchErrorDegrees > yawErrorDegrees + switchHysteresisDegrees))
        {
            activeGuidanceAxis = GuidanceAxis.None;
        }
        else if (activeGuidanceAxis == GuidanceAxis.Pitch &&
                 (pitchErrorDegrees <= axisDeadbandDegrees ||
                  yawErrorDegrees > pitchErrorDegrees + switchHysteresisDegrees))
        {
            activeGuidanceAxis = GuidanceAxis.None;
        }

        if (activeGuidanceAxis == GuidanceAxis.None)
        {
            if (Mathf.Max(yawErrorDegrees, pitchErrorDegrees) > axisDeadbandDegrees)
            {
                activeGuidanceAxis = yawErrorDegrees >= pitchErrorDegrees
                    ? GuidanceAxis.Yaw
                    : GuidanceAxis.Pitch;
            }
        }

        internalInput.yaw = 0f;
        internalInput.pitch = 0f;
        internalInput.roll = 0f;

        switch (activeGuidanceAxis)
        {
            case GuidanceAxis.Yaw:
                pitchPid.Reset();
                rollPid.Reset();
                internalInput.yaw = yawPid.Calculate(0f, rotationErrorLocal.y, dt);
                break;

            case GuidanceAxis.Pitch:
                yawPid.Reset();
                rollPid.Reset();
                internalInput.pitch = pitchPid.Calculate(0f, rotationErrorLocal.z, dt);
                break;

            case GuidanceAxis.Roll:
                yawPid.Reset();
                pitchPid.Reset();
                internalInput.roll = CalculateRollInput(dt);
                break;

            default:
                yawPid.Reset();
                pitchPid.Reset();
                rollPid.Reset();
                break;
        }
    }

    protected override float CalculateRollInput(float dt)
    {
        if (m_rigidBody == null || dt <= 0f)
            return 0f;

        float rollError = Mathf.DeltaAngle(GetCurrentRoll(), targetRoll);
        float localRollRate =
            (Quaternion.Inverse(m_rigidBody.rotation) * m_rigidBody.angularVelocity).x
            * Mathf.Rad2Deg;

        // Use a bounded angle/rate controller here. The base roll PID differentiates
        // a degree-valued angle error, which can saturate and reverse every physics step.
        float requestedCommand = Mathf.Clamp(
            rollError * 0.012f - localRollRate * 0.002f,
            -0.45f,
            0.45f
        );

        rollCommand = Mathf.MoveTowards(rollCommand, requestedCommand, 2f * dt);
        return rollCommand;
    }


    // Original method signature preserved.
    public override void computeForces()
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
//         Debug.Log($"Pitch = {internalInput.pitch} Yaw = {internalInput.yaw} Roll ={internalInput.roll}");

        float localPitchRateDegrees =
            (Quaternion.Inverse(m_rigidBody.rotation) *
             m_rigidBody.angularVelocity).x * Mathf.Rad2Deg;
        Debug.Log(
            $"Pitch Input: {internalInput.pitch:F2} | " +
            $"Pitch Error: {rotationErrorLocal.z * Mathf.Rad2Deg:F2} | " +
            $"Pitch Rate: {localPitchRateDegrees:F2} | " +
            $"Angular Velocity: {m_rigidBody.angularVelocity}");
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

        protected override float GetDeflection(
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
}
