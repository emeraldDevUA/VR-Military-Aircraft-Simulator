using UnityEngine;

[RequireComponent(typeof(InputSource))]
public class InputSourceProvider : MonoBehaviour, IFlightInputProvider
{
    public int priority;

    public int Priority => priority;

    private InputSource source;
    private FlightInputRouter router;

    private void Awake()
    {
        source = GetComponent<InputSource>();
        router = GetComponentInParent<FlightInputRouter>();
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
    }

    public bool TryRead(FlightControl control, out float value)
    {
        FlightInput input = source.input;
        value = control switch
        {
            FlightControl.Roll => input.aileron,
            FlightControl.Pitch => input.elevator,
            FlightControl.Yaw => input.rudder,
            FlightControl.Throttle => input.throttle,
            FlightControl.Trim => input.trim,
            _ => 0f
        };
        return source.isActiveAndEnabled;
    }
}
