using System;
using UnityEngine;

public enum CockpitSwitch
{
    CentreToggle,
    GuardCover,
    GuardedSwitch
}

[Serializable]
public struct CockpitControlState
{
    public Vector2 stick;
    public float throttle;
    public bool trigger;
    public bool paddle;
    public bool gearDown;
    public bool safetyArmed;
    public float ejectPull;
    public bool ejected;
    public bool centreToggle;
    public bool guardOpen;
    public bool guardedSwitch;

    public float Roll => stick.x;
    public float Pitch => stick.y;

    public bool Get(CockpitSwitch id) => id switch
    {
        CockpitSwitch.CentreToggle => centreToggle,
        CockpitSwitch.GuardCover => guardOpen,
        CockpitSwitch.GuardedSwitch => guardedSwitch,
        _ => false
    };
}
