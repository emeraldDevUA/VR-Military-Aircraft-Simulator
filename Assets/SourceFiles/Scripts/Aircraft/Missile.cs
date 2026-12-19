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

    private PIDController yawPid = new PIDController(0.095f, 0.05f, 0.000f);
    private PIDController pitchPid = new PIDController(0.095f, 0.05f, 0.000f);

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
        if (m_rigidBody == null)
            return;

        float dt = Time.fixedDeltaTime;

        if (dt <= 0f)
            return;

        Quaternion rot = m_rigidBody.rotation;
        Quaternion inverseOrientation = Quaternion.Inverse(rot);

        // Velocity in body coordinates.
        Vector3 localVel =
            inverseOrientation * m_rigidBody.linearVelocity;

        // Angle of attack (available for other control logic).
        float aoaDeg = localVel.x > 0.1f
            ? Mathf.Atan2(-localVel.y, localVel.x) * Mathf.Rad2Deg
            : 0f;


        // --------------------------------------------------
        // 1. PROPULSION
        // --------------------------------------------------

        // Preserving your original engine calculation and sign.
        float propulsionForce =
            -(float)m_engine.ComputePropulsionForce();

        Vector3 forward = rot * Vector3.right;

        m_rigidBody.AddForce(forward * propulsionForce);

        m_engine.Update(dt);

        Vector3 force = forward * propulsionForce;


        // --------------------------------------------------
        // 2. WORLD-SPACE TARGET DIRECTION
        // --------------------------------------------------

        // Azimuth and elevation are in radians.
        float targetAzimuth = 3.14f/6.0f;
        float targetElevation = 3.14f/3.0f;

        // Your original spherical convention:
        // Azimuth 0       = world +Z
        // Azimuth PI/2    = world +X
        // Elevation PI/2  = world +Y
        Vector3 desiredDir =
            CoordinateConverter.SphericalToCartesian(
                1f,
                targetAzimuth,
                targetElevation
            ).normalized;


        // --------------------------------------------------
        // 3. CURRENT FLIGHT-PATH DIRECTION
        // --------------------------------------------------

        Vector3 velocity = m_rigidBody.linearVelocity;

        const float minimumSpeed = 1f;

        Vector3 currentDir;

        if (velocity.sqrMagnitude > minimumSpeed * minimumSpeed)
        {
            // Actual velocity direction in world coordinates.
            currentDir = velocity.normalized;
        }
        else
        {
            // Velocity direction is unreliable near zero speed.
            // Fall back to the drone's nose direction.
            currentDir = forward.normalized;
        }


        // --------------------------------------------------
        // 4. ANGULAR ERROR BETWEEN VELOCITY AND TARGET
        // --------------------------------------------------

        float dot = Mathf.Clamp(
            Vector3.Dot(currentDir, desiredDir),
            -1f,
            1f
        );

        Vector3 cross = Vector3.Cross(currentDir, desiredDir);

        float sinAngle = cross.magnitude;

        // atan2 is numerically more reliable than acos.
        float angle = Mathf.Atan2(sinAngle, dot);

        Vector3 rotationErrorWorld = Vector3.zero;

        if (sinAngle > 0.00001f)
        {
            // Rotation vector from current velocity toward target.
            rotationErrorWorld = cross * (angle / sinAngle);
        }
        else if (dot < 0f)
        {
            // Special case: velocity and target point in opposite
            // directions. Choose a perpendicular rotation axis.

            Vector3 fallbackAxis = Vector3.ProjectOnPlane(
                rot * Vector3.up,
                currentDir
            );

            if (fallbackAxis.sqrMagnitude < 0.00001f)
            {
                fallbackAxis = Vector3.ProjectOnPlane(
                    rot * Vector3.forward,
                    currentDir
                );
            }

            rotationErrorWorld =
                fallbackAxis.normalized * Mathf.PI;
        }


        // --------------------------------------------------
        // 5. CONVERT ERROR INTO BODY COORDINATES
        // --------------------------------------------------

        Vector3 rotationErrorLocal =
            inverseOrientation * rotationErrorWorld;

        // Body convention:
        // X = forward / roll axis
        // Y = yaw axis
        // Z = pitch axis

        // Calculate PID outputs.
        //
        // Calculate(current, target, dt)
        // Error = target - current
        //
        // Passing current = 0 and target = error makes
        // the PID output proportional to the rotation error.

        internalInput.yaw = -yawPid.Calculate(
            0f,
            rotationErrorLocal.y,
            dt
        );

        internalInput.pitch = pitchPid.Calculate(
            0f,
            rotationErrorLocal.z,
            dt
        );

        Debug.Log($"pitch = {internalInput.yaw}");
        // --------------------------------------------------
        // 6. APPLY AERODYNAMIC CONTROL SURFACES
        // --------------------------------------------------

        AtmosphereUtils.sampleAtmosphereCached(
            m_rigidBody.position.y,
            out _,
            out float airDensity
        );

        foreach (var record in wings)
        {
            record.Value.ControlInput =
                GetDeflection(internalInput, record.Key);

            record.Value.Apply(
                m_rigidBody,
                inverseOrientation,
                airDensity
            );

            record.Value.DrawDebug(m_rigidBody);
        }


        // --------------------------------------------------
        // 7. ANGULAR RATE DAMPING
        // --------------------------------------------------

        if (rateDamping)
        {
            // Local angular velocity:
            // X = roll
            // Y = yaw
            // Z = pitch

            Vector3 wl =
                inverseOrientation * m_rigidBody.angularVelocity;

            Vector3 damp = new Vector3(
                -rollDamping * wl.x,
                -yawDamping * wl.y,
                -pitchDamping * wl.z
            );

            m_rigidBody.AddTorque(rot * damp);
        }


        // --------------------------------------------------
        // 8. DEBUG VISUALIZATION
        // --------------------------------------------------

        // Red: propulsion force.
        Debug.DrawRay(
            m_rigidBody.position,
            force * 0.01f,
            Color.red
        );

        // Green: desired world-space direction.
        Debug.DrawRay(
            m_rigidBody.position,
            desiredDir * 5f,
            Color.green
        );

        // Cyan: actual velocity direction.
        Debug.DrawRay(
            m_rigidBody.position,
            currentDir * 5f,
            Color.cyan
        );

        // Yellow: drone nose direction.
        Debug.DrawRay(
            m_rigidBody.position,
            forward * 5f,
            Color.yellow
        );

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