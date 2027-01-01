using UnityEngine;

public class JetFlightDataProvider : MonoBehaviour, IFlightDataSource, INavigationDataSource
{
    public Rigidbody rb;
    public FlightInputRouter router;
    public InputSource source;
    public float altitudeOffsetM;
    public NavigationWaypoint[] waypoints = new NavigationWaypoint[0];

    private const float MetersToFeet = 3.28084f;
    private const float MpsToKnots = 1.943844f;
    private const float MetersToNm = 1f / 1852f;

    /// <summary>The jet as it is drawn. With interpolation that is between the last two physics steps.</summary>
    public FlightDataSnapshot CurrentSnapshot
    {
        get
        {
            if (rb == null)
                return default;
            Vector3 velocity = rb.linearVelocity;
            if (sampled && rb.interpolation == RigidbodyInterpolation.Interpolate)
                velocity = Vector3.Lerp(lastVelocity, velocity, (Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            return Snapshot(rb.transform.rotation, velocity, FloatingOrigin.Height(rb.position.y) + altitudeOffsetM, gLoad, Throttle01);
        }
    }

    public NavigationDataSnapshot CurrentNavigationSnapshot => rb == null || !sampled
        ? new NavigationDataSnapshot(0f, 0f, waypoints)
        : new NavigationDataSnapshot(
            (FloatingOrigin.InScene(rb.position).z - origin.z) * MetersToNm,
            (FloatingOrigin.InScene(rb.position).x - origin.x) * MetersToNm,
            waypoints);

    private Vector3 origin;
    private Vector3 lastVelocity;
    private float gLoad = 1f;
    private bool sampled;

    private void Awake()
    {
        if (rb == null)
            rb = GetComponent<Rigidbody>();
        if (router == null)
            router = GetComponent<FlightInputRouter>();
        if (source == null)
            source = GetComponent<InputSource>();
    }

    private void OnEnable()
    {
        sampled = false;
        gLoad = 1f;
    }

    private void FixedUpdate()
    {
        if (rb == null)
            return;
        Vector3 velocity = rb.linearVelocity;
        if (!sampled)
        {
            origin = FloatingOrigin.InScene(rb.position);
            lastVelocity = velocity;
            sampled = true;
        }
        Vector3 accel = (velocity - lastVelocity) / Time.fixedDeltaTime;
        lastVelocity = velocity;
        float rawG = (Quaternion.Inverse(rb.rotation) * (accel - Physics.gravity)).y / 9.81f;
        gLoad = Mathf.Lerp(gLoad, rawG, 0.1f);
    }

    private float Throttle01 => router != null ? router.Output.throttle
        : source != null ? source.input.throttle : 0f;

    public static FlightDataSnapshot Snapshot(Quaternion rotation, Vector3 velocity, float altitudeM, float gLoad, float throttle01)
    {
        Vector3 forward = rotation * Vector3.right;
        Vector3 up = rotation * Vector3.up;
        Vector3 left = rotation * Vector3.forward;

        float heading = Mathf.Repeat(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 360f);
        float pitch = Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        float roll = Mathf.Atan2(left.y, up.y) * Mathf.Rad2Deg;

        float speed = velocity.magnitude;
        bool troposphere = altitudeM < 11000f;
        float temperatureRatio = troposphere ? Mathf.Max(0.1f, 1f - 2.2558e-5f * altitudeM) : 0.751865f;
        float densityRatio = troposphere
            ? Mathf.Pow(temperatureRatio, 4.256f)
            : 0.29708f * Mathf.Exp((11000f - altitudeM) / 6341.6f);
        float mach = speed / (340.29f * Mathf.Sqrt(temperatureRatio));
        float indicatedKnots = speed * MpsToKnots * Mathf.Sqrt(densityRatio);

        bool moving = speed > 5f;
        float ahead = Vector3.Dot(velocity, forward);
        float angleOfAttack = moving ? Mathf.Atan2(-Vector3.Dot(velocity, up), ahead) * Mathf.Rad2Deg : 0f;
        float sideslip = moving ? Mathf.Atan2(-Vector3.Dot(velocity, left), ahead) * Mathf.Rad2Deg : 0f;

        throttle01 = Mathf.Clamp01(throttle01);

        return new FlightDataSnapshot(
            indicatedKnots,
            altitudeM * MetersToFeet,
            heading,
            pitch,
            roll,
            velocity.y * MetersToFeet * 60f,
            mach,
            gLoad,
            throttle01,
            throttle01 >= 0.99f ? EngineState.Afterburner : EngineState.Running,
            angleOfAttack,
            sideslip);
    }
}
