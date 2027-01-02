
using UnityEngine;

public class CruiseMissile : Missile
{
    public Vector3 Destination { get; private set; }

    public bool HasDestination { get; private set; }

    public CruiseMissile(
        Rigidbody rigidBody,
        HomingSystem homingSystem,
        Engine engine)
        : base(rigidBody, homingSystem, engine)
    {
        // Broader cruise-missile LQR defaults; CapUMaxForStability still bounds gains
        // automatically for smaller rigidbody inertia values, and control authority is
        // derived from registered wings (e.g. FP5FlamingoSurfaces).
        ConfigureLqr(
            pitchYawEMax: 0.12f,
            pitchYawWMax: 1.5f,
            pitchYawUMax: 50000f,
            rollEMax: 0.35f,
            rollWMax: 2.0f,
            rollUMax: 2000f
        );
    }

    public void SetDestination(Vector3 destination)
    {
        Destination = destination;
        HasDestination = true;
    }

    public void ClearDestination()
    {
        HasDestination = false;
    }

    protected override Vector3 GetDesiredDirection()
    {
        if (!HasDestination || m_rigidBody == null)
            return Vector3.zero;

        Vector3 direction =
            Destination - m_rigidBody.position;

        return direction.sqrMagnitude > 0.00001f
            ? direction.normalized
            : Vector3.zero;
    }

    protected override void OnAttack()
    {
        ResetControllers();

        // Cruise-specific launch initialization can go here.
    }

    protected override void OnDetonation()
    {
        // Trigger cruise missile warhead here.
        // For example: m_warhead.Detonate();
    }

}
