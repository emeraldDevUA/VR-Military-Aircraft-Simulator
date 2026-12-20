
using UnityEngine;

public class SemiActiveHomingSystem : HomingSystem
{
    public override string HomingMode => "Semi-Active Radar";

    public override bool TryLock(Target target)
    {
        if (target == null)
            return false;

        // TODO:
        // Check whether an external radar source
        // is illuminating this target.

        return false;
    }

    public override bool ValidateLock()
    {
        if (LockedTarget == null)
            return false;

        // TODO:
        // Verify that the external radar source
        // is still illuminating the target.

        return false;
    }

    public override Vector3 GetUpdatedDirection()
    {
        if (!ValidateLock())
            return Vector3.zero;

        // TODO: Calculate direction using radar tracking data.

        return Vector3.zero;
    }
}
