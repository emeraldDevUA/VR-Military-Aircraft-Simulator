using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(Collider))]
public class CockpitLever : XRBaseInteractable, IFarAttachProvider
{
    private const float MinLeverRatio = 0.3f;

    public CockpitLeverFeel feel;
    public Vector3 localAxis = Vector3.forward;
    public Vector3 localKnob = Vector3.up * 0.05f;
    public float upAngle;
    public float downAngle = -40f;
    public bool startDown = true;
    public bool mustReachDown;
    [Range(1f, 45f)] public float stayDownAngle = 15f;

    [Header("Output")]
    public UnityEvent onUp = new UnityEvent();
    public UnityEvent onDown = new UnityEvent();

    public InteractableFarAttachMode farAttachMode
    {
        get => InteractableFarAttachMode.Near;
        set { }
    }

    public bool IsDown { get; private set; }
    public bool AtDownEnd { get; private set; }
    public float Angle { get; private set; }

    private Collider grabCollider;
    private AudioSource audioSource;
    private Vector3 knobAtGrab;
    private Vector3 handAtGrab;
    private IXRSelectInteractor lastHand;

    protected override void Awake()
    {
        base.Awake();
        selectMode = InteractableSelectMode.Single;
        grabCollider = GetComponent<Collider>();

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;
        audioSource.minDistance = 0.15f;
        audioSource.maxDistance = 3f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;

        IsDown = startDown;
        Pose(startDown ? downAngle : upAngle);
    }

    public override bool IsHoverableBy(IXRHoverInteractor interactor) => base.IsHoverableBy(interactor) && InReach(interactor);

    public override bool IsSelectableBy(IXRSelectInteractor interactor) => base.IsSelectableBy(interactor) && (IsSelected(interactor) || InReach(interactor));

    public override float GetDistanceSqrToInteractor(IXRInteractor interactor) =>
        CockpitHand.ShapeOf(this) == CockpitHand.Shape.Pinch && interactor != null
            ? GetDistance(CockpitHand.ReachOrigin(interactor, this)).distanceSqr
            : base.GetDistanceSqrToInteractor(interactor);

    private bool InReach(IXRInteractor interactor)
    {
        Vector3 origin = CockpitHand.ReachOrigin(interactor, this);
        return (grabCollider.ClosestPoint(origin) - origin).sqrMagnitude <= feel.grabReach * feel.grabReach;
    }

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        lastHand = args.interactorObject;
        BeginGrab(lastHand.GetAttachTransform(this).position);
    }

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
    {
        base.ProcessInteractable(updatePhase);
        if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic)
            return;

        CockpitGrabControl.ReleaseOpenHands(this);
        if (isSelected)
            MoveTo(interactorsSelecting[0].GetAttachTransform(this).position);
        else
            Snap(Time.deltaTime);
    }

    public void BeginGrab(Vector3 handWorld)
    {
        handAtGrab = ToHinge(handWorld);
        knobAtGrab = Quaternion.AngleAxis(Angle, localAxis) * localKnob;
    }

    public void MoveTo(Vector3 handWorld)
    {
        Vector3 axis = localAxis.normalized;
        Vector3 middle = Vector3.ProjectOnPlane(Quaternion.AngleAxis((upAngle + downAngle) * 0.5f, axis) * localKnob, axis);
        Vector3 forward = middle.normalized;
        Vector3 side = Vector3.Cross(axis, forward);

        Vector3 target = knobAtGrab + ToHinge(handWorld) - handAtGrab;
        float reach = Mathf.Max(Vector3.Dot(target, forward), middle.magnitude * MinLeverRatio);
        float offset = Mathf.Atan2(Vector3.Dot(target, side), reach) * Mathf.Rad2Deg;
        SetAngle((upAngle + downAngle) * 0.5f + offset);
    }

    public void Snap(float deltaTime)
    {
        float fromDown = Mathf.Abs(Angle - downAngle);
        bool goDown = mustReachDown ? IsDown && fromDown <= stayDownAngle : fromDown < Mathf.Abs(Angle - upAngle);
        float target = goDown ? downAngle : upAngle;
        if (Angle != target)
            SetAngle(Mathf.MoveTowards(Angle, target, feel.snapSpeed * deltaTime));
    }

    public void ResetLever()
    {
        enabled = true;
        Pose(startDown ? downAngle : upAngle);
        if (isSelected)
            BeginGrab(interactorsSelecting[0].GetAttachTransform(this).position);
        if (IsDown == startDown)
            return;
        IsDown = startDown;
        (IsDown ? onDown : onUp).Invoke();
    }

    private void SetAngle(float value)
    {
        Pose(Mathf.Clamp(value, Mathf.Min(upAngle, downAngle), Mathf.Max(upAngle, downAngle)));

        float other = IsDown ? upAngle : downAngle;
        if (Mathf.Abs(Angle - other) > feel.endTolerance)
            return;

        IsDown = !IsDown;
        AudioClip clip = IsDown ? feel.downClip : feel.upClip;
        if (clip != null)
            audioSource.PlayOneShot(clip, feel.volume);
        Pulse();
        (IsDown ? onDown : onUp).Invoke();
    }

    private void Pose(float angle)
    {
        Angle = angle;
        transform.localRotation = Quaternion.AngleAxis(angle, localAxis);

        float fromDown = Mathf.Abs(angle - downAngle);
        AtDownEnd = fromDown <= (AtDownEnd ? Mathf.Max(feel.endRelease, feel.endTolerance) : feel.endTolerance);
    }

    private Vector3 ToHinge(Vector3 world)
    {
        Vector3 offset = world - transform.position;
        return transform.parent != null ? Quaternion.Inverse(transform.parent.rotation) * offset : offset;
    }

    private void Pulse()
    {
        if (lastHand == null || (lastHand as Object) == null || feel.endAmplitude <= 0f || feel.endDuration <= 0f)
            return;
        HapticImpulsePlayer player = lastHand.transform.GetComponentInParent<HapticImpulsePlayer>();
        if (player != null)
            player.SendHapticImpulse(feel.endAmplitude, feel.endDuration);
    }
}
