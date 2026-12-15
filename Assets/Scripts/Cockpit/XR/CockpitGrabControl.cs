using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(Collider))]
public abstract class CockpitGrabControl : XRBaseInteractable, IFarAttachProvider
{
    public InteractableFarAttachMode farAttachMode
    {
        get => InteractableFarAttachMode.Near;
        set { }
    }

    protected abstract float GrabReach { get; }

    private Collider grabCollider;
    private AudioSource audioSource;

    protected override void Awake()
    {
        base.Awake();
        selectMode = InteractableSelectMode.Single;
        grabCollider = GetComponent<Collider>();
    }

    public override bool IsHoverableBy(IXRHoverInteractor interactor) => base.IsHoverableBy(interactor) && InReach(interactor);

    public override bool IsSelectableBy(IXRSelectInteractor interactor) => base.IsSelectableBy(interactor) && (IsSelected(interactor) || InReach(interactor));

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
    {
        base.ProcessInteractable(updatePhase);
        if (updatePhase == XRInteractionUpdateOrder.UpdatePhase.Dynamic)
            ReleaseOpenHands(this);
    }

    public static void ReleaseOpenHands(XRBaseInteractable control)
    {
        for (int i = control.interactorsSelecting.Count - 1; i >= 0; i--)
        {
            if (i < control.interactorsSelecting.Count && control.interactorsSelecting[i] is XRBaseInputInteractor hand && !hand.selectInput.ReadIsPerformed())
                control.interactionManager.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)control);
        }
    }

    public override float GetDistanceSqrToInteractor(IXRInteractor interactor) =>
        CockpitHand.ShapeOf(this) == CockpitHand.Shape.Pinch && interactor != null
            ? GetDistance(CockpitHand.ReachOrigin(interactor, this)).distanceSqr
            : base.GetDistanceSqrToInteractor(interactor);

    private bool InReach(IXRInteractor interactor)
    {
        Vector3 origin = CockpitHand.ReachOrigin(interactor, this);
        return (grabCollider.ClosestPoint(origin) - origin).sqrMagnitude <= GrabReach * GrabReach;
    }

    protected void Play(AudioClip clip, float volume)
    {
        if (clip == null)
            return;
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1f;
            audioSource.minDistance = 0.15f;
            audioSource.maxDistance = 3f;
            audioSource.rolloffMode = AudioRolloffMode.Linear;
        }
        audioSource.PlayOneShot(clip, volume);
    }

    public static void Pulse(IXRInteractor hand, float amplitude, float duration)
    {
        if (hand == null || (hand as Object) == null || amplitude <= 0f || duration <= 0f)
            return;
        HapticImpulsePlayer player = hand.transform.GetComponentInParent<HapticImpulsePlayer>();
        if (player != null)
            player.SendHapticImpulse(amplitude, duration);
    }
}
