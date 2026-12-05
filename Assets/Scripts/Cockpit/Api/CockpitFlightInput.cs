using UnityEngine;

public class CockpitFlightInput : MonoBehaviour
{
    public CockpitControls controls;
    public InputSource source;
    public bool invertPitch;
    public float rudderRate = 4f;
    public float trimRate = 0.2f;
    public KeyCode rudderLeft = KeyCode.Q;
    public KeyCode rudderRight = KeyCode.E;
    public KeyCode trimUp = KeyCode.R;
    public KeyCode trimDown = KeyCode.F;

    public bool IsDriving { get; private set; }

    private CockpitControls bound;

    public static void Apply(CockpitControlState state, FlightInput input, bool invertPitch, bool useThrottle = true)
    {
        input.aileron = Clean(state.stick.x, -1f, 1f);
        input.elevator = Clean(invertPitch ? -state.stick.y : state.stick.y, -1f, 1f);
        if (useThrottle)
            input.throttle = Clean(state.throttle, 0f, 1f);
    }

    private static float Clean(float value, float min, float max) => float.IsNaN(value) ? 0f : Mathf.Clamp(value, min, max);

    private void OnDisable() => Release();

    private void Update()
    {
        if (source == null)
            source = GetComponent<InputSource>();
        if (source == null)
            return;

        CockpitControls current = controls != null ? controls : CockpitControls.Current;
        if (current == null || !current.isActiveAndEnabled)
        {
            Release();
            return;
        }
        if (!IsDriving || bound != current)
            Take(current);

        FlightInput input = source.input;
        Apply(current.State, input, invertPitch, current.throttle != null);

        float rudder = (Input.GetKey(rudderRight) ? 1f : 0f) - (Input.GetKey(rudderLeft) ? 1f : 0f);
        input.rudder = Mathf.MoveTowards(input.rudder, rudder, rudderRate * Time.deltaTime);

        float trim = (Input.GetKey(trimUp) ? 1f : 0f) - (Input.GetKey(trimDown) ? 1f : 0f);
        input.trim = Mathf.Clamp(input.trim + trim * trimRate * Time.deltaTime, -1f, 1f);
    }

    private void Take(CockpitControls current)
    {
        FlightInput input = source.input;
        float throttle = input.throttle;
        float trim = input.trim;
        float rudder = input.rudder;

        source.enabled = false;

        input.throttle = throttle;
        input.trim = trim;
        input.rudder = rudder;
        if (current.throttle != null)
            current.throttle.SetValue(throttle);

        bound = current;
        IsDriving = true;
    }

    private void Release()
    {
        if (!IsDriving)
            return;
        IsDriving = false;
        bound = null;
        if (source != null)
            source.enabled = true;
    }
}
