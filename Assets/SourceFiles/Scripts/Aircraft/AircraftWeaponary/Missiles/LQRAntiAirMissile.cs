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

    public LQRAntiAirMissile(
        Rigidbody rigidBody,
        HomingSystem homingSystem,
        Engine engine)
        : base(rigidBody, homingSystem, engine)
    {
        // LQR provides its own rate damping (-K2 * ω); stacking Missile's large
        // artificial damping constants (e.g. 3e5) causes overdamping or blow-up.
        rateDamping = false;
        PitchYawTorquePerPa = DefaultPitchYawTorquePerPa;
        RollTorquePerPa = DefaultRollTorquePerPa;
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

        InvalidateLqrControllers();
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
        ComputeLqrForces();
    }

    protected override void UpdateGuidance(Vector3 rotationErrorLocal, float dt)
    {
        // Unused: LQRAntiAirMissile computes simultaneous pitch/yaw/roll in computeForces().
    }

    protected override float GetDeflection(
        MissileInput input,
        MissileControlSurface surface)
    {
        // AntiAirMissile overrides Missile.GetDeflection with the legacy tail-fin roll signs,
        // so keep the corrected signs here until AntiAirMissile is migrated as well.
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
}
