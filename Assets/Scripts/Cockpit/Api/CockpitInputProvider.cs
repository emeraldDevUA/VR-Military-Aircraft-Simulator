using UnityEngine;

[DefaultExecutionOrder(50)]
public class CockpitInputProvider : MonoBehaviour, IFlightInputProvider
{
    public CockpitControls controls;
    public InputSource source;
    public bool invertPitch;
    public int priority = 10;

    public int Priority => priority;
    public CockpitControls Active { get; private set; }

    private FlightInputRouter router;
    private float lastSourceThrottle;

    private void Awake()
    {
        router = GetComponentInParent<FlightInputRouter>();
        if (source == null)
            source = GetComponent<InputSource>();
    }

    private void OnEnable()
    {
        if (router != null)
            router.Register(this);
    }

    private void OnDisable()
    {
        if (router != null)
            router.Unregister(this);
        Active = null;
    }

    public bool TryRead(FlightControl control, out float value)
    {
        value = 0f;
        CockpitControls cockpit = Active;
        if (cockpit == null)
            return false;

        switch (control)
        {
            case FlightControl.Roll when StickEngaged(cockpit):
                value = cockpit.Stick.x;
                return true;
            case FlightControl.Pitch when StickEngaged(cockpit):
                value = invertPitch ? -cockpit.Stick.y : cockpit.Stick.y;
                return true;
            case FlightControl.Throttle when cockpit.throttle != null:
                value = cockpit.throttle.Value;
                return true;
            default:
                return false;
        }
    }

    private static bool StickEngaged(CockpitControls cockpit) =>
        cockpit.stick != null && (cockpit.stick.isSelected || cockpit.Stick != Vector2.zero);

    private void Update()
    {
        CockpitControls cockpit = controls != null ? controls : CockpitControls.Current;
        if (cockpit != null && !cockpit.isActiveAndEnabled)
            cockpit = null;
        if (cockpit != Active)
            Bind(cockpit);
        SyncThrottle();
    }

    private void Bind(CockpitControls cockpit)
    {
        Active = cockpit;
        if (cockpit == null || cockpit.throttle == null || source == null)
            return;
        if (source.isActiveAndEnabled)
            cockpit.throttle.SetValue(source.input.throttle);
        lastSourceThrottle = source.input.throttle;
    }

    private void SyncThrottle()
    {
        if (Active == null || Active.throttle == null || source == null || !source.isActiveAndEnabled)
            return;

        CockpitThrottle lever = Active.throttle;
        bool keyboard = source.mode == InputSource.Mode.Keyboard;
        if (lever.isSelected)
        {
            if (keyboard)
                source.input.throttle = lever.Value;
        }
        else if (source.input.throttle != lastSourceThrottle)
            lever.SetValue(source.input.throttle);
        else if (keyboard)
            source.input.throttle = lever.Value;
        lastSourceThrottle = source.input.throttle;
    }
}
