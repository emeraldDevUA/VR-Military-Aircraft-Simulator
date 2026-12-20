
using UnityEngine;

public class ActiveHomingSystem : HomingSystem
{
    public override string HomingMode => "Active Radar";

    public override bool TryLock(Target target)
    {
        if (target == null)
            return false;

        // TODO:
        // Check whether the onboard radar
        // can detect and acquire this target.

        return false;
    }

    public override bool ValidateLock()
    {
        if (LockedTarget == null)
            return false;

        // TODO:
        // Check whether onboard radar
        // can still track the target.

        return false;
    }

    public override Vector3 GetUpdatedDirection()
    {
        if (!ValidateLock())
            return Vector3.zero;

        // TODO: Calculate direction using onboard radar tracking data.

        return Vector3.zero;
    }
}
