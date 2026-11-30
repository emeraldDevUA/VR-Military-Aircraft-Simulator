using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class CockpitKnob : CockpitGrabControl
{
    public Transform knob;
    public CockpitRotaryControl rotary;
    public CockpitKnobFeel feel;

    [Header("Output: +1 = clockwise, -1 = counter-clockwise")]
    public UnityEvent<int> onStep = new UnityEvent<int>();

    public int Steps { get; private set; }

    protected override float GrabReach => feel.grabReach;

    private Quaternion rest;
    private Quaternion lastHand;
    private float twist;
    private bool highlighted;

    protected override void Awake()
    {
        base.Awake();
        rest = knob.localRotation;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        Highlight(false);
    }

    protected override void OnHoverEntered(HoverEnterEventArgs args)
    {
        base.OnHoverEntered(args);
        Highlight(isHovered || isSelected);
    }

    protected override void OnHoverExited(HoverExitEventArgs args)
    {
        base.OnHoverExited(args);
        Highlight(isHovered || isSelected);
    }

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        lastHand = HandRotation(args.interactorObject);
        twist = 0f;
        base.OnSelectEntered(args);
        Highlight(isHovered || isSelected);
    }

    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        base.OnSelectExited(args);
        Highlight(isHovered || isSelected);
    }

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
    {
        base.ProcessInteractable(updatePhase);
        if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic || !isSelected)
            return;

        Quaternion hand = HandRotation(interactorsSelecting[0]);
        Quaternion change = hand * Quaternion.Inverse(lastHand);
        lastHand = hand;
        twist += Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(change.z, change.w) * Mathf.Rad2Deg);

        while (isSelected && Mathf.Abs(twist) >= feel.stepAngle)
        {
            int direction = twist > 0f ? 1 : -1;
            twist -= direction * feel.stepAngle;
            Step(direction);
        }
    }

    public void Step(int direction)
    {
        Steps += direction;
        knob.localRotation = rest * Quaternion.AngleAxis(Steps * feel.stepAngle, Vector3.forward);
        Play(feel.stepClip, feel.volume);
        if (isSelected)
            Pulse(interactorsSelecting[0], feel.stepAmplitude, feel.stepDuration);
        if (rotary != null)
            rotary.Rotate(direction);
        onStep.Invoke(direction);
    }

    private Quaternion HandRotation(IXRSelectInteractor hand) => Quaternion.Inverse(transform.rotation) * hand.GetAttachTransform(this).rotation;

    private void Highlight(bool on)
    {
        if (highlighted == on)
            return;
        highlighted = on;
        if (rotary != null)
            rotary.SetHovered(on);
    }
}
