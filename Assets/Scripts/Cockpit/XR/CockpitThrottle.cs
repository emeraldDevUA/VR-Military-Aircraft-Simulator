using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;

public class CockpitThrottle : CockpitGrabControl
{
    private const float MinReachRatio = 0.3f;
    private const float EndAngle = 0.1f;
    private const float EndRearm = 2f;

    public Vector3 localAxis = Vector3.forward;
    public Vector3 localGrip;
    public float idleAngle = 8f;
    public float fullAngle = -28f;
    [Range(0f, 1f)] public float startValue;
    [Range(0.01f, 0.1f)] public float grabReach = 0.08f;

    [Header("Haptics")]
    [Range(0f, 1f)] public float endAmplitude = 0.5f;
    [Min(0f)] public float endDuration = 0.03f;

    [Header("Output: 0 = back, 1 = forward")]
    public UnityEvent<float> onChanged = new UnityEvent<float>();

    public float Value { get; private set; }
    public float Angle { get; private set; }

    protected override float GrabReach => grabReach;

    private Quaternion rest;
    private Vector3 gripAtGrab;
    private Vector3 handAtGrab;
    private int lastEnd;

    protected override void Awake()
    {
        base.Awake();
        rest = transform.localRotation;
        Value = startValue;
        Pose(Mathf.Lerp(idleAngle, fullAngle, startValue));
        lastEnd = EndHere();
    }

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        handAtGrab = ToHinge(args.interactorObject.GetAttachTransform(this).position);
        gripAtGrab = transform.localRotation * localGrip;
    }

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
    {
        base.ProcessInteractable(updatePhase);
        if (updatePhase == XRInteractionUpdateOrder.UpdatePhase.Dynamic && isSelected)
            MoveTo(interactorsSelecting[0].GetAttachTransform(this).position);
    }

    public void SetValue(float value)
    {
        value = Mathf.Clamp01(value);
        Pose(Mathf.Lerp(idleAngle, fullAngle, value));
        lastEnd = EndHere();
        Send(value);
    }

    private void Send(float value)
    {
        if (value == Value)
            return;
        Value = value;
        onChanged.Invoke(value);
    }

    private void MoveTo(Vector3 handWorld)
    {
        float middleAngle = (idleAngle + fullAngle) * 0.5f;
        Vector3 axis = rest * localAxis.normalized;
        Vector3 middle = Vector3.ProjectOnPlane(Quaternion.AngleAxis(middleAngle, axis) * rest * localGrip, axis);
        Vector3 outward = middle.normalized;
        Vector3 side = Vector3.Cross(axis, outward);

        Vector3 target = gripAtGrab + ToHinge(handWorld) - handAtGrab;
        float reach = Mathf.Max(Vector3.Dot(target, outward), middle.magnitude * MinReachRatio);
        float angle = middleAngle + Mathf.Atan2(Vector3.Dot(target, side), reach) * Mathf.Rad2Deg;
        float value = Mathf.InverseLerp(idleAngle, fullAngle, angle);
        Pose(Mathf.Lerp(idleAngle, fullAngle, value));
        FeelEnds();
        Send(value);
    }

    private void FeelEnds()
    {
        int end = EndHere();
        if (end != 0 && end != lastEnd)
        {
            lastEnd = end;
            Pulse(interactorsSelecting[0], endAmplitude, endDuration);
        }
        else if (lastEnd != 0 && Mathf.Abs(Angle - (lastEnd < 0 ? idleAngle : fullAngle)) > EndRearm)
            lastEnd = 0;
    }

    private int EndHere()
    {
        if (Mathf.Abs(Angle - idleAngle) <= EndAngle)
            return -1;
        return Mathf.Abs(Angle - fullAngle) <= EndAngle ? 1 : 0;
    }

    private void Pose(float angle)
    {
        Angle = angle;
        transform.localRotation = rest * Quaternion.AngleAxis(angle, localAxis);
    }

    private Vector3 ToHinge(Vector3 world)
    {
        Vector3 offset = world - transform.position;
        return transform.parent != null ? Quaternion.Inverse(transform.parent.rotation) * offset : offset;
    }
}
