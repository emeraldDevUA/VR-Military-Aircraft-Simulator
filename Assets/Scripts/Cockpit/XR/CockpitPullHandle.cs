using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(Collider))]
public class CockpitPullHandle : XRBaseInteractable, IFarAttachProvider
{
    public Transform handle;
    public Transform axis;
    public CockpitPullHandleFeel feel;
    public bool safetyOn;
    public bool requireSafetyLever;
    public CockpitLever safetyLever;

    [Header("Output")]
    public UnityEvent<float> onPullChanged = new UnityEvent<float>();
    public UnityEvent onEject = new UnityEvent();

    public InteractableFarAttachMode farAttachMode
    {
        get => InteractableFarAttachMode.Near;
        set { }
    }

    public float Pull { get; private set; }
    public bool HasFired { get; private set; }
    public bool IsLocked => safetyOn || (requireSafetyLever && (safetyLever == null || !safetyLever.AtDownEnd));

    private Collider grabCollider;
    private Vector3 restLocalPosition;
    private float travelled;
    private float travelAtGrab;
    private float handAtGrab;
    private float nextStrainTime;
    private bool needsRegrab;

    protected override void Awake()
    {
        base.Awake();
        selectMode = InteractableSelectMode.Multiple;
        grabCollider = GetComponent<Collider>();
        restLocalPosition = axis.InverseTransformPoint(handle.position);
    }

    public override bool IsHoverableBy(IXRHoverInteractor interactor) => base.IsHoverableBy(interactor) && InReach(interactor);

    public override bool IsSelectableBy(IXRSelectInteractor interactor) => base.IsSelectableBy(interactor) && (IsSelected(interactor) || InReach(interactor));

    private bool InReach(IXRInteractor interactor)
    {
        Vector3 origin = interactor.transform.position;
        return (grabCollider.ClosestPoint(origin) - origin).sqrMagnitude <= feel.grabReach * feel.grabReach;
    }

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        BeginPull(AverageHandHeight());
    }

    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        base.OnSelectExited(args);
        if (isSelected)
            BeginPull(AverageHandHeight());
    }

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
    {
        base.ProcessInteractable(updatePhase);
        if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic)
            return;

        CockpitGrabControl.ReleaseOpenHands(this);
        if (!isSelected && travelled <= 0f)
            needsRegrab = false;
        else if (IsLocked)
            needsRegrab = true;

        if (isSelected && !needsRegrab)
        {
            PullTo(AverageHandHeight());
            return;
        }

        SlideBack(Time.deltaTime);
        if (isSelected)
            BeginPull(AverageHandHeight());
    }

    public float HeightOf(Vector3 world) => Vector3.Dot(world - axis.position, axis.up);

    public void BeginPull(float handHeight)
    {
        travelAtGrab = travelled;
        handAtGrab = handHeight;
    }

    public void PullTo(float handHeight)
    {
        if (HasFired || needsRegrab || IsLocked)
            return;

        SetTravel(travelAtGrab + (handHeight - handAtGrab) * feel.followRatio);
        if (HasFired || IsLocked || !isActiveAndEnabled)
            return;

        if (travelled >= feel.travel)
        {
            HasFired = true;
            Pulse(feel.fireAmplitude, feel.fireDuration);
            onEject.Invoke();
        }
        else if (travelled > 0f && Time.unscaledTime >= nextStrainTime)
        {
            nextStrainTime = Time.unscaledTime + feel.strainInterval;
            Pulse(Mathf.Lerp(feel.minStrain, feel.maxStrain, Pull), feel.strainInterval);
        }
    }

    public void SlideBack(float deltaTime)
    {
        if (!HasFired && travelled > 0f)
            SetTravel(travelled - feel.returnSpeed * deltaTime);
    }

    public void ResetHandle()
    {
        if (safetyLever != null)
            safetyLever.ResetLever();
        HasFired = false;
        needsRegrab = isSelected;
        SetTravel(0f);
    }

    private void SetTravel(float value)
    {
        travelled = Mathf.Clamp(value, 0f, feel.travel);
        handle.position = axis.TransformPoint(restLocalPosition + Vector3.up * travelled);

        float pull = travelled / feel.travel;
        if (pull == Pull)
            return;
        Pull = pull;
        onPullChanged.Invoke(pull);
    }

    private float AverageHandHeight()
    {
        float total = 0f;
        foreach (IXRSelectInteractor hand in interactorsSelecting)
            total += HeightOf(hand.GetAttachTransform(this).position);
        return total / interactorsSelecting.Count;
    }

    private void Pulse(float amplitude, float duration)
    {
        foreach (IXRSelectInteractor hand in interactorsSelecting)
        {
            HapticImpulsePlayer player = hand.transform.GetComponentInParent<HapticImpulsePlayer>();
            if (player != null)
                player.SendHapticImpulse(amplitude, duration);
        }
    }
}
