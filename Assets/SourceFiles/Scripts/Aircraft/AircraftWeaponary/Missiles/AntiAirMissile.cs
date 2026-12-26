
using UnityEngine;

public class AntiAirMissile : Missile
{
    public AntiAirMissile(
        Rigidbody rigidBody,
        HomingSystem homingSystem,
        Engine engine)
        : base(rigidBody, homingSystem, engine)
    {
    }

    protected override Vector3 GetDesiredDirection()
    {
        if (guidanceBlock.m_homingSystem == null || m_rigidBody == null)
            return Vector3.zero;

        if (!guidanceBlock.m_homingSystem.ValidateLock())
            return Vector3.zero;

        // Update the homing system's current position.
        guidanceBlock.m_homingSystem.Position = m_rigidBody.position;

        Vector3 direction =
            guidanceBlock.m_homingSystem.GetUpdatedDirection();

        return direction.sqrMagnitude > 0.00001f
            ? direction.normalized
            : Vector3.zero;
    }

    protected override void OnAttack()
    {
        ResetControllers();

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

            internalInput.roll = 0f;
        }



}
