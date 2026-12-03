using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public abstract class HomingSystem
{
    protected string m_homingMode = "";

    public Target m_lockedTarget { get; set;}

    public Vector3 m_position{ get; set;} = new Vector3(0,0,0);

    public HomingSystem()
    {
    }

    // Each implementation will have its own conditions for a lock to be established
    public abstract bool TryLock(Target target);

    public abstract bool ValidateLock();
    // This method will be called by the missile to know the next location
    public abstract Vector3 GetUpdatedDirection();

}

// Heat-seeking homing system stub
public class InfraredHomingSystem : HomingSystem
{
    public override bool TryLock(Target target)
    {

        float ThresholdValue = 9999;
        float intensity = target.m_heatSignature.GetHeatValue(this);
        
        if(intensity > ThresholdValue){
            m_lockedTarget = target;
            return true;
        }
        
        return false;
    }
    public override bool ValidateLock() { return false; }
    public override Vector3 GetUpdatedDirection() { return Vector3.zero; }
}

// Radar-guided (semi-active) homing system stub
public class SemiActiveHomingSystem : HomingSystem
{
    public override bool TryLock(Target target) { return false; }
    public override bool ValidateLock() { return false; }
    public override Vector3 GetUpdatedDirection() { return Vector3.zero; }
}

// Radar-guided (active) homing system stub
public class ActiveHomingSystem : HomingSystem
{
    public override bool TryLock(Target target) { return false; }
    public override bool ValidateLock() { return false; }
    public override Vector3 GetUpdatedDirection() { return Vector3.zero; }
}
