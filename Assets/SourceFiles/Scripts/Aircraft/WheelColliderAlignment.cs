using UnityEngine;

/// <summary>
/// Aligns WheelColliders with a +X-forward aircraft Rigidbody, keeps stationary wheels
/// awake for external thrust forces, and applies optional braking to the main gear only.
/// Unity's WheelCollider ignores local transform rotation and always rolls along the
/// Rigidbody's local +Z axis; setting steerAngle to 90 degrees aligns rolling with +X.
/// </summary>
public class WheelColliderAlignment : MonoBehaviour
{
    [Tooltip("Steer angle offset in degrees. 90 aligns the rolling axis with local +X.")]
    public float forwardSteerAngle = 90f;

    [Header("Wheels")]
    [Tooltip("Optional explicit list of wheels. Auto-populated from children if empty.")]
    public WheelCollider[] wheels;
    public WheelCollider noseWheel;
    public WheelCollider[] mainWheels;

    [Header("Visual Orientation")]
    [Tooltip("Flips non-WheelCollider child meshes 180 deg around Y at startup so -X-facing FBX models face +X.")]
    public bool flipVisuals180Y = false;

    [Header("Free-roll & Brakes")]
    [Tooltip("Tiny non-zero torque to prevent PhysX from locking stationary wheels pushed by external thrust.")]
    public float wakeMotorTorque = 0.0001f;
    public float mainBrakeTorque = 7000f;
    public KeyCode brakeKey = KeyCode.B;
    public bool braking;

    private bool[] wasWheelEnabled;

    void Awake()
    {
        if (flipVisuals180Y)
            FlipVisualChildren180Y();

        if (wheels == null || wheels.Length == 0)
            wheels = GetComponentsInChildren<WheelCollider>(true);

        ApplyAlignment();
        wasWheelEnabled = new bool[wheels.Length];
        for (int i = 0; i < wheels.Length; i++)
            wasWheelEnabled[i] = wheels[i] != null && wheels[i].enabled;
    }

    void FlipVisualChildren180Y()
    {
        Quaternion flip = Quaternion.Euler(0f, 180f, 0f);
        foreach (Transform child in transform)
        {
            if (child.GetComponentInChildren<WheelCollider>(true) != null)
                continue;

            child.localPosition = flip * child.localPosition;
            child.localRotation = flip * child.localRotation;
        }
    }

    void Update()
    {
        if (brakeKey != KeyCode.None)
            braking = Input.GetKey(brakeKey);
    }

    void FixedUpdate()
    {
        if (wheels == null) return;
        if (wasWheelEnabled == null || wasWheelEnabled.Length != wheels.Length)
            wasWheelEnabled = new bool[wheels.Length];

        float torque = braking ? 0f : wakeMotorTorque;
        for (int i = 0; i < wheels.Length; i++)
        {
            WheelCollider wheel = wheels[i];
            if (wheel == null) continue;

            if (!wheel.enabled)
            {
                wasWheelEnabled[i] = false;
                continue;
            }

            if (!wasWheelEnabled[i])
            {
                wheel.steerAngle = forwardSteerAngle;
                wasWheelEnabled[i] = true;
            }

            wheel.motorTorque = torque;
            wheel.brakeTorque = 0f;
        }

        if (mainWheels != null && braking)
        {
            foreach (WheelCollider wheel in mainWheels)
            {
                if (wheel != null && wheel.enabled)
                    wheel.brakeTorque = mainBrakeTorque;
            }
        }
        else if ((mainWheels == null || mainWheels.Length == 0) && braking)
        {
            // Fallback when mainWheels isn't explicitly assigned: brake every wheel except noseWheel.
            foreach (WheelCollider wheel in wheels)
            {
                if (wheel != null && wheel.enabled && wheel != noseWheel)
                    wheel.brakeTorque = mainBrakeTorque;
            }
        }

        if (noseWheel != null && noseWheel.enabled)
            noseWheel.brakeTorque = 0f;
    }

    void ApplyAlignment()
    {
        if (wheels == null) return;
        foreach (WheelCollider wheel in wheels)
        {
            if (wheel != null)
                wheel.steerAngle = forwardSteerAngle;
        }
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (Application.isPlaying)
            ApplyAlignment();
    }
#endif
}
