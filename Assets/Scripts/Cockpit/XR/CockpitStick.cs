using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class CockpitStick : CockpitGrabControl
{
    private const int RotationTracked = 2;

    public Transform stick;
    public Transform trigger;
    public Transform paddle;
    public CockpitStickFeel feel;

    [Header("Output: x = roll right, y = push forward")]
    public UnityEvent<Vector2> onMoved = new UnityEvent<Vector2>();
    public UnityEvent onTriggerPressed = new UnityEvent();
    public UnityEvent onTriggerReleased = new UnityEvent();
    public UnityEvent onPaddlePressed = new UnityEvent();
    public UnityEvent onPaddleReleased = new UnityEvent();

    public Vector2 Value { get; private set; }
    public bool TriggerPressed { get; private set; }
    public bool PaddlePressed { get; private set; }

    protected override float GrabReach => feel.grabReach;

    private InputAction leftPaddle;
    private InputAction rightPaddle;
    private IXRSelectInteractor holder;
    private TrackedPoseDriver holderPose;
    private Quaternion neutral;
    private Quaternion stickRest;
    private Quaternion triggerRest;
    private Quaternion paddleRest;
    private Vector2 shown;
    private float triggerShown;
    private float paddleShown;
    private bool triggerArmed;
    private bool paddleArmed;

    protected override void Awake()
    {
        base.Awake();
        leftPaddle = new InputAction("Left Paddle", InputActionType.Button, "<XRController>{LeftHand}/{PrimaryButton}");
        rightPaddle = new InputAction("Right Paddle", InputActionType.Button, "<XRController>{RightHand}/{PrimaryButton}");
        stickRest = stick.localRotation;
        triggerRest = trigger.localRotation;
        paddleRest = paddle.localRotation;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        leftPaddle.Enable();
        rightPaddle.Enable();
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        Neutralise();
        leftPaddle.Disable();
        rightPaddle.Disable();
        shown = Vector2.zero;
        triggerShown = paddleShown = 0f;
        Pose();
    }

    protected override void OnDestroy()
    {
        leftPaddle?.Dispose();
        rightPaddle?.Dispose();
        base.OnDestroy();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
            LetGo();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
            LetGo();
    }

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        Neutralise();
        if (IsSelected(args.interactorObject))
        {
            holder = args.interactorObject;
            holderPose = holder.transform.GetComponentInParent<TrackedPoseDriver>();
            neutral = HandRotation();
        }
        base.OnSelectEntered(args);
    }

    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        base.OnSelectExited(args);
        if (args.interactorObject == holder && !IsSelected(holder))
            Neutralise();
    }

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
    {
        base.ProcessInteractable(updatePhase);
        if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic)
            return;

        if (holder != null && !StillHeld())
            LetGo();
        if (holder != null)
            ReadHand();

        float step = Time.deltaTime / feel.returnTime;
        shown = holder != null ? Value : Vector2.MoveTowards(shown, Vector2.zero, step);
        if (holder == null)
            triggerShown = Mathf.MoveTowards(triggerShown, 0f, step);
        paddleShown = Mathf.MoveTowards(paddleShown, PaddlePressed ? 1f : 0f, step);
        Pose();
    }

    private void ReadHand()
    {
        SetValue(Shape(HandTilt()));

        if (holder is XRBaseInputInteractor input)
        {
            triggerShown = Mathf.Clamp01(input.activateInput.ReadValue());
            if (Latch(triggerShown, ref triggerArmed, TriggerPressed))
            {
                TriggerPressed = !TriggerPressed;
                Press(TriggerPressed, onTriggerPressed, onTriggerReleased);
            }
        }

        if (holder == null)
            return;
        InputAction paddleInput = holder.handedness == InteractorHandedness.Left ? leftPaddle : rightPaddle;
        if (Latch(paddleInput.ReadValue<float>(), ref paddleArmed, PaddlePressed))
        {
            PaddlePressed = !PaddlePressed;
            Press(PaddlePressed, onPaddlePressed, onPaddleReleased);
        }
    }

    private bool Latch(float value, ref bool armed, bool pressed)
    {
        if (!armed)
        {
            armed = value <= feel.releaseAt;
            return false;
        }
        return pressed ? value <= feel.releaseAt : value >= feel.pressAt;
    }

    private void Press(bool pressed, UnityEvent onPress, UnityEvent onRelease)
    {
        if (pressed)
            Pulse(holder, feel.pressAmplitude, feel.pressDuration);
        (pressed ? onPress : onRelease).Invoke();
    }

    private Quaternion HandRotation() => Quaternion.Inverse(transform.rotation) * holder.GetAttachTransform(this).rotation;

    private Vector2 HandTilt()
    {
        Vector3 up = HandRotation() * Quaternion.Inverse(neutral) * Vector3.up;
        float sideways = Mathf.Sqrt(up.x * up.x + up.z * up.z);
        if (sideways < 1e-6f)
            return Vector2.zero;
        float angle = Mathf.Atan2(sideways, up.y) * Mathf.Rad2Deg;
        return new Vector2(up.z, -up.x) * (angle / sideways);
    }

    private Vector2 Shape(Vector2 tilt) => new Vector2(Shape(tilt.x, feel.fullRoll), Shape(tilt.y, feel.fullPitch));

    private float Shape(float angle, float full)
    {
        float amount = Mathf.Clamp01((Mathf.Abs(angle) - feel.deadAngle) / (full - feel.deadAngle));
        return Mathf.Sign(angle) * ((1f - feel.curve) * amount + feel.curve * amount * amount * amount);
    }

    private bool StillHeld()
    {
        if (!IsSelected(holder))
            return false;
        if (holderPose == null || !holderPose.isActiveAndEnabled || holderPose.ignoreTrackingState)
            return true;
        InputAction tracking = holderPose.trackingStateInput.action;
        return tracking == null || tracking.controls.Count == 0 || (tracking.ReadValue<int>() & RotationTracked) != 0;
    }

    private void LetGo()
    {
        if (holder == null)
            return;
        IXRSelectInteractor hand = holder;
        if (interactionManager != null && IsSelected(hand))
            interactionManager.SelectExit(hand, (IXRSelectInteractable)this);
        if (holder == hand && !IsSelected(hand))
            Neutralise();
    }

    private void Neutralise()
    {
        bool hadTrigger = TriggerPressed;
        bool hadPaddle = PaddlePressed;
        holder = null;
        holderPose = null;
        TriggerPressed = PaddlePressed = false;
        triggerArmed = paddleArmed = false;

        SetValue(Vector2.zero);
        if (hadTrigger)
            onTriggerReleased.Invoke();
        if (hadPaddle)
            onPaddleReleased.Invoke();
    }

    private void SetValue(Vector2 value)
    {
        if (value.Equals(Value))
            return;
        Value = value;
        onMoved.Invoke(value);
    }

    private void Pose()
    {
        Vector2 lean = Vector2.ClampMagnitude(shown, 1f);
        stick.localRotation = Quaternion.AngleAxis(feel.stickTilt * lean.magnitude, new Vector3(lean.x, 0f, lean.y)) * stickRest;
        trigger.localRotation = Quaternion.AngleAxis(feel.triggerAngle * triggerShown, Vector3.forward) * triggerRest;
        paddle.localRotation = Quaternion.AngleAxis(-feel.paddleAngle * paddleShown, Vector3.forward) * paddleRest;
    }
}
