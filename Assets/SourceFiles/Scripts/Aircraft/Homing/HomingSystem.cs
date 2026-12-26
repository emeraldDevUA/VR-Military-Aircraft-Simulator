
using UnityEngine;

public abstract class HomingSystem
{
    public abstract string HomingMode { get; }

    public Target LockedTarget { get; protected set; }

    public Vector3 Position { get; set; } = Vector3.zero;

    public bool HasLock => LockedTarget != null;

    /// <summary>
    /// Attempts to acquire a lock on the specified target.
    /// </summary>
    public abstract bool TryLock(Target target);

    /// <summary>
    /// Checks whether the current target lock is still valid.
    /// </summary>
    public abstract bool ValidateLock();

    /// <summary>
    /// Returns the direction the missile should follow.
    /// </summary>
    public abstract Vector3 GetUpdatedDirection();

    /// <summary>
    /// Releases the currently locked target.
    /// </summary>
    public virtual void ReleaseLock()
    {
        LockedTarget = null;
    }



}
