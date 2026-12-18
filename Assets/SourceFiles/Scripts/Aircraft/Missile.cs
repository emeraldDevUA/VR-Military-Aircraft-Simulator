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

    WingTop,
    WingBottom,
    WingLeft,
    WingRight,

    TailFinTop,
    TailFinBottom,
    TailFinLeft,
    TailFinRight,

    RolleronLeft,
    RolleronRight,
}

public class Missile
{

    private Rigidbody m_rigidBody;

    private readonly Dictionary<MissileControlSurface, Wing> wings = new();
    private readonly Dictionary<MissileControlSurface, Transform> controlSurfaces = new();

    private Engine m_engine;

    private HomingSystem m_homingSystem;
    // warhead

    public bool rateDamping = true;      // untick to compare with the bare airframe
    public float rollDamping = 5e4f;    // N*m per rad/s about the forward axis
    public float pitchDamping = 3e5f;    // N*m per rad/s about the wing axis
    public float yawDamping = 3e5f;    // N*m per rad/s about the vertical axis


    public Missile(Rigidbody rigidBody, HomingSystem homingSystem, Engine engine)
    {
        m_rigidBody = rigidBody;
        m_homingSystem = homingSystem;
        m_engine = engine;
    }

    public void computeForces(MissileInput input)
    {

        // Extract control values from the input class
        float propulsionForce = (float)m_engine.ComputePropulsionForce();
        m_rigidBody.AddForce(m_rigidBody.rotation * Vector3.right * propulsionForce);

        // Converting input to the actual deflection values.
        // They have to be augmented by the LQR controller.
        foreach (var record in wings)
        {
            record.Value.ControlInput = GetDeflection(input, record.Key);
        }

        // No thrust vectoring for now.
        foreach (Wing wing in wings.Values)
        {
            wing.Apply(m_rigidBody);
        }

    }


    private PIDController aoaLimiter = new PIDController(0.095f, 0.05f, 0.005f);
    private PIDController aoaLowerLimiter = new PIDController(0.06f, 0.05f, 0.005f);

    private PIDController yawPid = new PIDController(0.095f, 0.05f, 0.005f);
    private PIDController pitchPid = new PIDController(0.095f, 0.05f, 0.005f);

    private MissileInput internalInput = new MissileInput();

    public void ResetControllers()
    {
        aoaLimiter.Reset();
        aoaLowerLimiter.Reset();
        yawPid.Reset();
        pitchPid.Reset();
        //holdActive = false;
    }

    public void computeForces()
    {

        if (m_rigidBody == null) return;
        float dt = Time.fixedDeltaTime;

        Quaternion rot = m_rigidBody.rotation;
            Quaternion inverseOrientation = Quaternion.Inverse(rot);
        Vector3 localVel = inverseOrientation * m_rigidBody.linearVelocity;

        // Angle of attack
        float aoaDeg = localVel.x > 0.1f ? Mathf.Atan2(-localVel.y, localVel.x) * Mathf.Rad2Deg : 0f;

        // Extract control values from the input class
        //float propulsionForce = -(float)m_engine.ComputePropulsionForce();

        // This is a problem, I don't understand why it works the way it does.
        // But it should be just positive
        float propulsionForce = -(float)m_engine.ComputePropulsionForce();
        m_rigidBody.AddForce(rot * Vector3.right * propulsionForce);
        m_engine.Update(dt);

        Vector3 direction = m_rigidBody.rotation * Vector3.right;
        Vector3 force = direction * propulsionForce;

        Debug.Log($"[computeForces] propulsionForce={propulsionForce:F2} N, " +
                     $"direction={direction}, force={force}, " +
                     $"velocity={m_rigidBody.linearVelocity}, speed={m_rigidBody.linearVelocity.magnitude:F2} m/s");

        //m_rigidBody.AddForce(force);

        // target phi/theta value
        float targetPhi = 1;
        float targetTheta = 0f;

        // desired direction from your polar target (convert once, in the correct axis convention)
        Vector3 desiredDir = CoordinateConverter.SphericalToCartesian(1f, targetPhi, targetTheta).normalized;

        // use velocity as the reference when moving, otherwise the nose
        Vector3 forward = m_rigidBody.rotation * Vector3.right;
        Vector3 current = m_rigidBody.linearVelocity.sqrMagnitude > 1f
            ? m_rigidBody.linearVelocity.normalized
            : forward;

        // error in body frame; body: x = forward, y = up(yaw axis), z = pitch axis
        Vector3 errLocal = Quaternion.Inverse(m_rigidBody.rotation) * Vector3.Cross(current, desiredDir);

        // errLocal.y ≈ yaw error (rad), errLocal.z ≈ pitch error (rad)
        // setpoint 0, measurement = -error (or just feed the error straight in)
        internalInput.yaw = yawPid.Calculate(-errLocal.y, 0f, dt);
        internalInput.pitch = pitchPid.Calculate(-errLocal.z, 0f, dt);

        //Debug.Log($"yaw = {internalInput.yaw}, pitch = {internalInput.pitch}");

        AtmosphereUtils.sampleAtmosphereCached(m_rigidBody.position.y, out _, out float airDensity);
        foreach (var record in wings)
        {
            record.Value.ControlInput = GetDeflection(internalInput, record.Key);
            //Debug.Log($"ctrl input = {record.Value.ControlInput}");
            record.Value.Apply(m_rigidBody, inverseOrientation, airDensity);
            record.Value.DrawDebug(m_rigidBody);
        }

        if (rateDamping)
        {
            // local angular velocity: x = roll, y = yaw, z = pitch
            Vector3 wl = Quaternion.Inverse(m_rigidBody.rotation) * m_rigidBody.angularVelocity;
            Vector3 damp = new Vector3(-rollDamping * wl.x, -yawDamping * wl.y, -pitchDamping * wl.z);
            m_rigidBody.AddTorque(m_rigidBody.rotation * damp);
        }

        // Draw the force vector in the Scene view (scaled down so it's visible)
        Debug.DrawRay(m_rigidBody.position, force * 0.01f, Color.red);
    }

    // Called when the pilot tries to lock the missile onto the target
    public void TryLock(Target target)
    {
        m_homingSystem.TryLock(target);
    }

    // Called after the lock was SUCCESSFULLY established; the missile is fired from its rails
    public void Attack()
    {

    }

    float eps = 3.0f;
    // Called on contact or if you are close enough to the target
    public void Detonate()
    {
        Rigidbody lockedBody = m_homingSystem.m_lockedTarget.m_rigidBody;
        if (Vector3.Distance(m_homingSystem.m_position, lockedBody.position) <= eps)
        {
            // m_warhead.detonate();_h
        }
    }

    public void AddWing(MissileControlSurface role, Wing wing)
    {
        wings[role] = wing;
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

    public void Release(Rigidbody planeRb)
    {
        // 1. Detach from the pylon, keeping the current world pose
        m_rigidBody.transform.SetParent(null, true);

        // 2. Make it a normal physics body again
        m_rigidBody.isKinematic = false;
        m_rigidBody.useGravity = true;

        // 3. Inherit the plane's motion (use `velocity` on Unity versions before 6)
        m_rigidBody.linearVelocity = planeRb.linearVelocity;
        m_rigidBody.angularVelocity = planeRb.angularVelocity;

        // 4. Re-enable colliders, but not against the plane
        foreach (Collider c in m_rigidBody.GetComponentsInChildren<Collider>())
        {
            c.enabled = true;
            foreach (Collider planeCol in planeRb.GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(c, planeCol);
        }
    }

}