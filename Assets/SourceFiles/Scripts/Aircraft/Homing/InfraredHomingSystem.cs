
using UnityEngine;

public class InfraredHomingSystem : HomingSystem
{
    public override string HomingMode => "Infrared";

    public float HeatThreshold { get; set; } = 0.6f;

    public override bool TryLock(Target target)
    {
        if (target == null || target.HeatSignature == null)
            return false;

        float intensity = target.HeatSignature.GetHeatValue(this);
        //Debug.Log($"Intensity Value = {intensity}");
        if (intensity < HeatThreshold)
            return false;

        LockedTarget = target;
        return true;
    }

    public override bool ValidateLock()
    {
        if (LockedTarget == null)
            return false;

        float intensity = LockedTarget.HeatSignature.GetHeatValue(this);

        if (intensity < HeatThreshold)
        {
            ReleaseLock();
            return false;
        }

        return true;
    }

    public override Vector3 GetUpdatedDirection()
    {
        if (!ValidateLock())
            return Vector3.zero;

        Vector3 direction = LockedTarget.transform.position - Position;

        return direction.normalized;
    }
}
