using UnityEngine;

using System.Collections.Generic;

public static class FP5FlamingoSurfaces
{
    // Estimates; tweak to match your model.
    const float FuselageRadius = 0.4f;   // m
    const float WingSemiSpan   = 2.5f;   // m per wing -> ~6 m total with fuselage
    const float WingArea       = 3.5f;   // m² per wing (root ~2.0 m, tip ~0.8 m chord)
    const float WingZ          = -0.0f;  // m, wing aerodynamic center relative to CoM (+Z = nose)

    const float FinSpan        = 1.0f;   // m per fin
    const float FinArea        = 0.9f;   // m² per fin
    const float FinZ           = -4.5f;  // m, behind CoM
    const float FinFlapRatio   = 0.35f;  // all-moving-ish surface; use 1.0 for a full all-moving fin

    public static Dictionary<MissileControlSurface, Wing> Build(Airfoil wingAirfoil, Airfoil finAirfoil)
    {
        var surfaces = new Dictionary<MissileControlSurface, Wing>();

        // Wings at body center: fixed lifting surfaces (flapRatio 0, no control input).
        // Normal = up, so span axis lies along the body's X axis.
        float wingX = FuselageRadius + WingSemiSpan * 0.5f;

        surfaces[MissileControlSurface.WingLeft] = new Wing(
            WingArea, 0f, WingSemiSpan, 0f,
            Vector3.up, new Vector3(-wingX, 0f, WingZ), wingAirfoil);

        surfaces[MissileControlSurface.WingRight] = new Wing(
            WingArea, 0f, WingSemiSpan, 0f,
            Vector3.up, new Vector3(wingX, 0f, WingZ), wingAirfoil);

        // Cruciform tail. Left/right fins are horizontal (pitch + roll),
        // top/bottom fins are vertical (yaw).
        float finOffset = FuselageRadius + FinSpan * 0.5f;

        surfaces[MissileControlSurface.TailFinLeft] = new Wing(
            FinArea, 0f, FinSpan, FinFlapRatio,
            Vector3.up, new Vector3(-finOffset, 0f, FinZ), finAirfoil);

        surfaces[MissileControlSurface.TailFinRight] = new Wing(
            FinArea, 0f, FinSpan, FinFlapRatio,
            Vector3.up, new Vector3(finOffset, 0f, FinZ), finAirfoil);

        surfaces[MissileControlSurface.TailFinTop] = new Wing(
            FinArea, 0f, FinSpan, FinFlapRatio,
            Vector3.right, new Vector3(0f, finOffset, FinZ), finAirfoil);

        surfaces[MissileControlSurface.TailFinBottom] = new Wing(
            FinArea, 0f, FinSpan, FinFlapRatio,
            Vector3.right, new Vector3(0f, -finOffset, FinZ), finAirfoil);

        return surfaces;
    }
}


public class MockTarget : MonoBehaviour
{
    [Header("Launch parameters")]
    [SerializeField] private float launchSpeed = -500f;

    [Header("Debug")]
    [SerializeField] private bool enableLogging = true;
    [SerializeField] private float logInterval = 0.5f;   // seconds between per-step logs

    [Header("Camera")]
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
        missile = new Missile(rb, homingSystem, engine);

        foreach (var kvp in FP5FlamingoSurfaces.Build(wingAirfoil, finAirfoil))
        {
            missile.AddWing(kvp.Key, kvp.Value);
        }

        Log($"Start: engine thrust={16.8 * Units.kN:F0} N, homing={homingSystem.GetType().Name}");

        missile.Release(rb);

        if (playerCamera == null) playerCamera = Camera.main;
        if (playerCamera != null)
        {
            // Detach so the camera isn't moved by parenting
            playerCamera.transform.SetParent(null, true);
        }
    }

    void LateUpdate()
    {
        if (playerCamera == null) return;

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