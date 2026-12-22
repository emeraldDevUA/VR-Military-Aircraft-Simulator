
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
        if (m_homingSystem == null || m_rigidBody == null)
            return Vector3.zero;

        if (!m_homingSystem.ValidateLock())
            return Vector3.zero;

        // Update the homing system's current position.
        m_homingSystem.Position = m_rigidBody.position;

        Vector3 direction =
            m_homingSystem.GetUpdatedDirection();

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
}
