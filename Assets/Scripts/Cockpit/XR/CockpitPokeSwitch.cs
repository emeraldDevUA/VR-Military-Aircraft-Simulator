using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class CockpitPokeSwitch : MonoBehaviour
{
    public XRSimpleInteractable touchWhenOff;
    public XRSimpleInteractable touchWhenOn;
    public Vector3 localAxis = Vector3.right;
    public float offAngle;
    public float onAngle;
    public CockpitPokeSwitch cover;
    public CockpitPokeSwitch covered;
    public CockpitLeverFeel feel;
    [Min(0f)] public float debounce = 0.08f;

    [Header("Output")]
    public UnityEvent onTurnedOn = new UnityEvent();
    public UnityEvent onTurnedOff = new UnityEvent();

    public bool IsOn { get; private set; }
    public bool IsReady => angle == TargetAngle && !LeavingOldTouch && !waitingForExit;

    private float TargetAngle => IsOn ? onAngle : offAngle;
    private XRSimpleInteractable Touch => IsOn ? touchWhenOn : touchWhenOff;
    private XRSimpleInteractable OldTouch => IsOn ? touchWhenOff : touchWhenOn;
    private bool LeavingOldTouch => OldTouch != Touch && OldTouch.gameObject.activeSelf;
    private bool CanPress => IsReady && (cover == null || (cover.IsOn && cover.IsReady));

    private Quaternion rest;
    private float angle;
    private float lastPress = float.NegativeInfinity;
    private bool waitingForExit;
    private AudioSource audioSource;

    private void Awake()
    {
        rest = transform.localRotation;
        angle = offAngle;
        Pose();
        touchWhenOff.gameObject.SetActive(false);
        touchWhenOn.gameObject.SetActive(false);

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;
        audioSource.minDistance = 0.15f;
        audioSource.maxDistance = 3f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
    }

    private void OnEnable()
    {
        touchWhenOff.selectEntered.AddListener(OnTouched);
        if (touchWhenOn != touchWhenOff)
            touchWhenOn.selectEntered.AddListener(OnTouched);
    }

    private void OnDisable()
    {
        touchWhenOff.selectEntered.RemoveListener(OnTouched);
        touchWhenOn.selectEntered.RemoveListener(OnTouched);
    }

    private void Update()
    {
        if (!touchWhenOff.isHovered && !touchWhenOn.isHovered)
            waitingForExit = false;
        if (angle != TargetAngle)
        {
            angle = Mathf.MoveTowards(angle, TargetAngle, feel.snapSpeed * Time.deltaTime);
            Pose();
        }

        XRSimpleInteractable wanted = angle == TargetAngle && (cover == null || (cover.IsOn && cover.IsReady)) ? Touch : null;
        HideUnlessWanted(touchWhenOff, wanted);
        HideUnlessWanted(touchWhenOn, wanted);
        if (wanted != null && !LeavingOldTouch && !wanted.gameObject.activeSelf)
            wanted.gameObject.SetActive(true);
    }

    private static void HideUnlessWanted(XRSimpleInteractable touch, XRSimpleInteractable wanted)
    {
        if (touch != wanted && touch.gameObject.activeSelf && !touch.isHovered)
            touch.gameObject.SetActive(false);
    }

    private void OnTouched(SelectEnterEventArgs args)
    {
        if ((args.interactableObject as XRSimpleInteractable) != Touch || !CanPress || Time.unscaledTime - lastPress < debounce)
            return;
        lastPress = Time.unscaledTime;
        waitingForExit = true;
        Set(!IsOn, args.interactorObject);
    }

    public void Set(bool on) => Set(on, null);

    private void Set(bool on, IXRInteractor hand)
    {
        if (IsOn == on || (on && cover != null && !cover.IsOn))
            return;
        IsOn = on;
        if (!on && covered != null)
            covered.Set(false, null);
        if (IsOn != on)
            return;

        AudioClip clip = on ? feel.upClip : feel.downClip;
        if (clip != null)
            audioSource.PlayOneShot(clip, feel.volume);
        CockpitGrabControl.Pulse(hand, feel.endAmplitude, feel.endDuration);
        (on ? onTurnedOn : onTurnedOff).Invoke();
    }

    private void Pose() => transform.localRotation = rest * Quaternion.AngleAxis(angle, localAxis);
}
