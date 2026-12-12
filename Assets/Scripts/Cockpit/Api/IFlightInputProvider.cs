public enum FlightControl
{
    Roll,
    Pitch,
    Yaw,
    Throttle,
    Trim
}

public interface IFlightInputProvider
{
    int Priority { get; }
    bool TryRead(FlightControl control, out float value);
}
