using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public class FlightInputRouter : MonoBehaviour
{
    private static readonly FlightControl[] AllControls = (FlightControl[])Enum.GetValues(typeof(FlightControl));

    public FlightInput Output { get; } = new FlightInput();

    private readonly List<IFlightInputProvider> providers = new List<IFlightInputProvider>();

    public void Register(IFlightInputProvider provider)
    {
        if (provider == null || providers.Contains(provider))
            return;
        providers.Add(provider);
        providers.Sort((a, b) => b.Priority.CompareTo(a.Priority));
    }

    public void Unregister(IFlightInputProvider provider) => providers.Remove(provider);

    public float Current(FlightControl control) => control switch
    {
        FlightControl.Roll => Output.aileron,
        FlightControl.Pitch => Output.elevator,
        FlightControl.Yaw => Output.rudder,
        FlightControl.Throttle => Output.throttle,
        FlightControl.Trim => Output.trim,
        _ => 0f
    };

    public void Compose()
    {
        foreach (FlightControl control in AllControls)
            Write(control, Resolve(control));
    }

    private void Start() => Compose();

    private void Update() => Compose();

    private float Resolve(FlightControl control)
    {
        foreach (IFlightInputProvider provider in providers)
        {
            if (provider is Behaviour behaviour && (behaviour == null || !behaviour.isActiveAndEnabled))
                continue;
            if (provider.TryRead(control, out float value))
                return Clean(control, value);
        }

        bool persistent = control == FlightControl.Throttle || control == FlightControl.Trim;
        return persistent ? Current(control) : 0f;
    }

    private void Write(FlightControl control, float value)
    {
        switch (control)
        {
            case FlightControl.Roll: Output.aileron = value; break;
            case FlightControl.Pitch: Output.elevator = value; break;
            case FlightControl.Yaw: Output.rudder = value; break;
            case FlightControl.Throttle: Output.throttle = value; break;
            case FlightControl.Trim: Output.trim = value; break;
        }
    }

    private static float Clean(FlightControl control, float value)
    {
        if (float.IsNaN(value))
            return 0f;
        float min = control == FlightControl.Throttle ? 0f : -1f;
        return Mathf.Clamp(value, min, 1f);
    }
}
