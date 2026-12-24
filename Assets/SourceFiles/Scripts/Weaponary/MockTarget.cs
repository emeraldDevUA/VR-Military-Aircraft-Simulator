using UnityEngine;
using System.Collections.Generic;

public static class FP5FlamingoSurfaces
{
    // Coordinate system:
    // +X = Forward
    // -X = Rear
    // +Y = Up
    // -Y = Down
    // +Z = Left
    // -Z = Right

    // Fuselage
    private const float FuselageRadius = 0.4f;

    // Main wings
    private const float WingSemiSpan = 2.5f;
    private const float WingArea = 3.5f;

    // Longitudinal position of the wings relative to CoM.
    private const float WingX = 0f;

    // Tail fins
    private const float FinSpan = 1.0f;
    private const float FinArea = 0.9f;

    // Negative X means behind the CoM.
    private const float FinX = -4.5f;

    private const float FinFlapRatio = 0.35f;


    public static Dictionary<MissileControlSurface, Wing> Build(
        Airfoil wingAirfoil,
        Airfoil finAirfoil)
    {
        var surfaces =
            new Dictionary<MissileControlSurface, Wing>();


        // ==================================================
        // MAIN WINGS
        // ==================================================

        // Each wing extends outward along the Z axis.
        // Left  = +Z
        // Right = -Z
        //
        // Surface normal = +Y (up).

        float wingOffset =
            FuselageRadius + WingSemiSpan * 0.5f;

        surfaces[MissileControlSurface.WingLeft] = new Wing(
            WingArea,
            0f,
            WingSemiSpan,
            0f,
            Vector3.up,
            new Vector3(WingX, 0f, wingOffset),
            wingAirfoil
        );

        surfaces[MissileControlSurface.WingRight] = new Wing(
            WingArea,
            0f,
            WingSemiSpan,
            0f,
            Vector3.up,
            new Vector3(WingX, 0f, -wingOffset),
            wingAirfoil
        );


        // ==================================================
        // CRUCIFORM TAIL
        // ==================================================

        float finOffset =
            FuselageRadius + FinSpan * 0.5f;


        // LEFT TAIL FIN
        // Position: +Z
        // Surface normal: +Y

        surfaces[MissileControlSurface.TailFinLeft] = new Wing(
            FinArea,
            0f,
            FinSpan,
            FinFlapRatio,
            Vector3.up,
            new Vector3(-FinX, 0f, finOffset),
            finAirfoil
        );


        // RIGHT TAIL FIN
        // Position: -Z
        // Surface normal: +Y

        surfaces[MissileControlSurface.TailFinRight] = new Wing(
            FinArea,
            0f,
            FinSpan,
            FinFlapRatio,
            Vector3.up,
            new Vector3(-FinX, 0f, -finOffset),
            finAirfoil
        );


        // TOP TAIL FIN
        // Position: +Y
        // Surface normal: +Z

        surfaces[MissileControlSurface.TailFinTop] = new Wing(
            FinArea,
            0f,
            FinSpan,
            FinFlapRatio,
            Vector3.forward,
            new Vector3(-FinX, finOffset, 0f),
            finAirfoil
        );


        // BOTTOM TAIL FIN
        // Position: -Y
        // Surface normal: +Z

        surfaces[MissileControlSurface.TailFinBottom] = new Wing(
            FinArea,
            0f,
            FinSpan,
            FinFlapRatio,
            Vector3.forward,
            new Vector3(-FinX, -finOffset, 0f),
            finAirfoil
        );


        return surfaces;
    }
}

public class MockTarget : MonoBehaviour
{
    [Header("Launch parameters")]
    [SerializeField] private float launchSpeed = -150f;

    [Header("Debug")]
    [SerializeField] private bool enableLogging = true;
    [SerializeField] private float logInterval = 0.5f;   // seconds between per-step logs

    [Header("Camera")]
    [SerializeField] private bool enableCamera = true;
    public Camera playerCamera;
    [SerializeField] private Vector3 noseAxis = Vector3.forward;  // local axis pointing out the nose
    [SerializeField] private float cameraDistanceBehind = 20f;
    [SerializeField] private float cameraHeightAbove = 5f;

    private Rigidbody rb;
    private LiquidFuelEngine engine;
    private HomingSystem homingSystem;
    private Missile missile;
    private float nextLogTime;


    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (rb == null)
        {
            Debug.LogError($"[MockTarget] No Rigidbody found on '{name}'.", this);
            enabled = false;
            return;
        }

        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;   // smooth visuals for the per-frame camera
        rb.linearVelocity = transform.TransformDirection(noseAxis.normalized) * launchSpeed;

        Log($"Awake: mass={rb.mass:F1} kg, launchSpeed={launchSpeed}");
    }

    void Start()
    {
        Airfoil wingAirfoil = new Airfoil(CSV_Utils.Read("Airfoils/NACA2412"));
        Airfoil finAirfoil = new Airfoil(CSV_Utils.Read("Airfoils/NACA0012"));
        engine = new LiquidFuelEngine(16.8 * Units.kN, 1.0);
        homingSystem = new InfraredHomingSystem();
        missile = new CruiseMissile(rb, homingSystem, engine);

        foreach (var kvp in FP5FlamingoSurfaces.Build(wingAirfoil, finAirfoil))
        {
            missile.AddWing(kvp.Key, kvp.Value);
        }

        Log($"Start: engine thrust={16.8 * Units.kN:F0} N, homing={homingSystem.GetType().Name}");

        missile.Release(rb);

        if (enableCamera)
        {
            if (playerCamera == null) playerCamera = Camera.main;
            if (playerCamera != null)
            {
                // Detach so the camera isn't moved by parenting
                playerCamera.transform.SetParent(null, true);
            }
        }
    }

    void LateUpdate()
    {
        if (!enableCamera || playerCamera == null) return;

        Vector3 nose = transform.TransformDirection(noseAxis.normalized);

        playerCamera.transform.position =
            transform.position - nose * cameraDistanceBehind + Vector3.up * cameraHeightAbove;
        playerCamera.transform.rotation =
            Quaternion.LookRotation(transform.position - playerCamera.transform.position, Vector3.up);
    }

    void FixedUpdate()
    {
        missile.computeForces();

        if (enableLogging && Time.time >= nextLogTime)
        {
            nextLogTime = Time.time + logInterval;
            Log($"t={Time.time:F2}s pos={rb.position} vel={rb.linearVelocity} " +
                $"speed={rb.linearVelocity.magnitude:F1} m/s angVel={rb.angularVelocity}");
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        Log($"Collision with '{collision.gameObject.name}' at {collision.GetContact(0).point}, " +
            $"relative speed={collision.relativeVelocity.magnitude:F1} m/s");
    }

    void OnDestroy()
    {
        Log("Destroyed");
    }

    private void Log(string message)
    {
        if (enableLogging) Debug.Log($"[MockTarget] {message}", this);
    }


}