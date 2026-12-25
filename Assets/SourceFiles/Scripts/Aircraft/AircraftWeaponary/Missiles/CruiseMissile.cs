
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

        protected override float GetDeflection(
            MissileInput input,
            MissileControlSurface surface)
        {
            switch (surface)
            {
               case MissileControlSurface.TailFinTop:
               case MissileControlSurface.TailFinBottom:
               return Mathf.Clamp(input.pitch + input.yaw, -1f, 1f);

               case MissileControlSurface.TailFinRight:
               return Mathf.Clamp(input.pitch - input.roll, -1f, 1f);
               case MissileControlSurface.TailFinLeft:
               return Mathf.Clamp(input.pitch + input.roll, -1f, 1f);

                default:
                    return 0f;
            }
        }

}
