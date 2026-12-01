using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum MissileControlSurface
{
    CanardTop,
    CanardBottom,
    CanardLeft,
    CanardRight,

    TailFinTop,
    TailFinBottom,
    TailFinLeft,
    TailFinRight,

    RolleronLeft,
    RolleronRight
}


public class Missile
{

    private Rigidbody m_rigidBody;
    
    private readonly Dictionary<MissileControlSurface, Wing> wings = new();
    private readonly Dictionary<MissileControlSurface, Transform> controlSurfaces = new();

    private Engine m_engine;
    
    private HomingSystem m_homingSystem;
    // warhead
    

    public Missile(Rigidbody rigidBody, HomingSystem homingSystem, Engine engine)
    {
        m_rigidBody = rigidBody;
        m_homingSystem = homingSystem;
        m_engine = engine;
    }

    public void computeForces(MissileInput input){

        // Extract control values from the input class
        float propulsionForce = (float)m_engine.computePropulsionForce();
        m_rigidBody.AddForce(m_rigidBody.rotation * Vector3.right * propulsionForce);

        // Converting input to the actual deflection values.
        // They have to be augmented by the LQR controller.
        foreach(var record in wings)
        {
            record.Value.ControlInput = GetDeflection(input, record.Key);
        }

        // No thrust vectoring for now.
        foreach (Wing wing in wings.Values)
        {
            wing.Apply(m_rigidBody);
        }

    }
    
    // Called when the pilot tries to lock the missile onto the target
    public void TryLock(Target target) {
        m_homingSystem.TryLock(target);
    }

    // Called after the lock was SUCCESSFULLY established; the missile is fired from its rails
    public void Attack() {

    }

    float eps = 3.0f;
    // Called on contact or if you are close enough to the target
    public void Detonate()
    {
        Rigidbody lockedBody = m_homingSystem.m_lockedTarget.m_rigidBody;
        if(Vector3.Distance(m_homingSystem.m_position, lockedBody.position) <= eps){
            // m_warhead.detonate();_h
        }
    }

    public static float GetDeflection(MissileInput input, MissileControlSurface surface)
    {
        switch (surface)
        {
            case MissileControlSurface.TailFinTop:
            case MissileControlSurface.CanardTop:
                return Mathf.Clamp(input.yaw + input.roll, -1f, 1f);

            case MissileControlSurface.TailFinBottom:
            case MissileControlSurface.CanardBottom:
                return Mathf.Clamp(-input.yaw + input.roll, -1f, 1f);

            case MissileControlSurface.TailFinLeft:
            case MissileControlSurface.CanardLeft:
                return Mathf.Clamp(input.pitch + input.roll, -1f, 1f);

            case MissileControlSurface.TailFinRight:
            case MissileControlSurface.CanardRight:
                return Mathf.Clamp(-input.pitch + input.roll, -1f, 1f);

            default:
                return 0f; // rollerons are passive
        }
    }
    
}