using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(InputSource))]
public class PlayerControllerScript : MonoBehaviour
{
    [Header("References")]
    public Transform cameraPoint;
    public Camera playerCamera;

    [FormerlySerializedAs("rigidbody")]
    public Rigidbody rb;

    [Header("Aircraft")]
    public float mass = 9500f;
    public Vector3 centerOfMass = new Vector3(-0.7f, 0f, 0f);       // local; X = forward
    public Vector3 inertiaTensor = new Vector3(51068.2f, 142238f, 105310f); // X = roll, Y = yaw, Z = pitch

    [Header("Landing Gear")]
    [Tooltip("Time in seconds for the landing gear to fully retract or extend.")]
    public float landingGearTransitionDuration = 3f;
    [Tooltip("Local offset (in the gear parent's space) applied to landing gear visuals when fully retracted.")]
    public Vector3 landingGearRetractOffset = new Vector3(0f, 1.2f, 0f);
    [Tooltip("Normalized gear progress (0 = Up, 1 = Down) at or below which gear visuals are hidden.")]
    [Range(0f, 1f)]
    public float landingGearHideProgress = 0.3f;
    [Tooltip("Clip away any part of the retracting landing gear that rises above landingGearClipHeight in the gear root's local space.")]
    public bool clipLandingGearToFuselage = true;
    [Tooltip("Local Y height (in the gear root's space) above which retracting gear meshes are clipped off.")]
    public float landingGearClipHeight = -0.25f;
    [Tooltip("Optional explicit list of landing gear visual transforms to move. Auto-populated from F-2-landing* children if empty.")]
    public Transform[] landingGearParts;
    [Tooltip("Optional explicit list of landing gear colliders. Auto-populated from child WheelColliders if empty.")]
    public WheelCollider[] landingGearColliders;

    public float engineThrust = 75000f;
    public float elevatorIncidenceDeg = 0f;   // stabilizer mounting angle; negative = leading edge down
    public float initialTrim = 0f;       // elevator trim at start; negative = nose up (the -7 deg stabilizer incidence already trims level flight)
    public float initialThrottle = 0.2f; // 0..1; thrust is scaled by the throttle (Shift / Ctrl in keyboard mode)

    [Header("Start state")]
    public float startAltitude = 100f;
    public float startAoADeg = 4.5f;     // nose-up angle of attack at start (about trim for 120 m/s)
    public float startSpeed = 320f;      // m/s along the plane's forward axis (local +X)

    [Header("Debug")]
    public bool logState = true;
    public bool applyAero = true;
    public bool drawDebugRays = true;
    public float debugRayScale = 0.0002f;

    private LiquidFuelEngine engine;
    private List<Missile> Missiles = new List<Missile> { };
    private readonly Dictionary<ControlSurface, Transform> ControlSurfaceTransforms = new();

    private InputSource source;

    [Header("Orbit Camera")]
    public float mouseSensitivity = 3f;
    public float orbitDistance = 15f;
    public float minOrbitDistance = 3f;
    public float maxOrbitDistance = 60f;
    public float zoomSensitivity = 5f;
    public float cameraSmoothTime = 10f;
    public bool invertOrbitY = false;

    private float cameraPitch;
    private float cameraYaw;
    private float targetOrbitDistance;
    private bool cameraFollow = true;

    private int step;
    private float lastThrust;
    private Vector3 lastThrustVector;

    private Gun gun = new Gun(new Vector3(4.58f, 0.2f, 0.691f), new Vector3(0, 0, 1), 125);
    private Airplane plane;


    [Header("Debug HUD")]
    public bool showHud = true;
    public KeyCode hudToggleKey = KeyCode.F3;

    private Vector3 hudWorldVel, hudLocalVel, hudLocalAngVelDeg;
    private Vector3 hudAccel, hudLastVel;
    private float hudSpeed, hudG, hudGSmooth, hudAoA, hudSideslip;

    [SerializeField] BulletVisualizer bulletVisualizer;

    private MeshFilter mf;
    private readonly Dictionary<PylonType, Transform> pylons = new();

    float aMin, aMax, rMin, rMax;

    // Camera lag effect, kinda looks a little bit sickening, which is the expected behaviour
    [Header("Camera Follow")]
    public float followSmoothTime = 0.25f;
    private bool wasFollowing;
    private Quaternion smoothedRotation = Quaternion.identity;


    private static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform child in root)
        {
            if (child.name == name) return child;
            Transform found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
    }


    private static readonly (ControlSurface type, string name)[] surfaceMap =
    {
        (ControlSurface.Elevator,     "ElevatorPivot"),
        (ControlSurface.Rudder,       "RudderPivotBottom"),
        (ControlSurface.RightAileron, "AileronRightPivot"),
        (ControlSurface.LeftAileron,  "AileronLeftPivot"),
    };

    Transform topHinge;
    void Awake()
    {
        // Mesh filter for extracting control surfaces
        mf = GetComponentInChildren<MeshFilter>();
        Mesh mesh = mf != null ? mf.sharedMesh : null;

        source = GetComponent<InputSource>();
        if (rb == null) rb = GetComponent<Rigidbody>();

        gun.HitMask = ~LayerMask.GetMask("Player");
        gun.OnHit += (bullet, hit) =>
        {
            Debug.Log("Hit");
        };

        //GetComponent<BulletVisualizer>().Bind(gun);

        foreach (PylonType p in System.Enum.GetValues(typeof(PylonType)))
        {
            Transform t = transform.Find(p.ToString());
            if (t != null) pylons[p] = t;
            else Debug.LogWarning($"Pylon transform '{p}' not found on {name}");
        }


//         foreach (var (type, pivotName) in surfaceMap)
//         {
//             Transform t = FindDeep(transform, pivotName);
//             if (t != null)
//                 ControlSurfaceTransforms.Add(type, t);
//             else
//                 Debug.LogWarning($"Control surface pivot '{pivotName}' not found on {name}");
//         }

        topHinge = FindDeep(transform, "RudderPivotTop");


    }

    void Start()
    {
        // ---- Rigidbody setup (order matters: mass first, inertia last) ----
        if (source != null) source.input.trim = initialTrim;
        if (source != null) source.input.throttle = initialThrottle;

        rb.mass = mass;
        rb.centerOfMass = centerOfMass;
        rb.inertiaTensorRotation = Quaternion.identity;   // principal axes = body axes
        rb.inertiaTensor = inertiaTensor;
        rb.maxLinearVelocity = 500f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;   // smooth the visual between physics steps

        // The model assumes local +X is forward, so start level and facing +X
        Vector3 startPos = new Vector3(0f, startAltitude, 0f);
        Quaternion startRot = Quaternion.Euler(0f, 0f, startAoADeg);   // positive Z = nose up
        transform.SetPositionAndRotation(startPos, startRot);
        rb.position = startPos;                 // set the physics body itself, not just the transform
        rb.rotation = startRot;
        Physics.SyncTransforms();               // otherwise the body keeps its old pose until the first step,
                                                // and AddForceAtPosition computes torque from the wrong place
        rb.linearVelocity = Vector3.right * startSpeed;   // level flight path, nose pitched up by startAoADeg
        rb.angularVelocity = Vector3.zero;

        Debug.Log($"SETUP mass={rb.mass} com={rb.centerOfMass} inertia={rb.inertiaTensor} " +
                  $"inertiaRot={rb.inertiaTensorRotation.eulerAngles} lossyScale={transform.lossyScale} (must be 1,1,1) " +
                  $"linDamping={rb.linearDamping} angDamping={rb.angularDamping} maxLinVel={rb.maxLinearVelocity}");

        engine = new LiquidFuelEngine(engineThrust, 1.0);
        engine.AfterburnerEnabled = true;

        // ---- Airfoils ----
        Airfoil naca64a204 = new Airfoil(CSV_Utils.Read("Airfoils/NACA64A204"));
        Airfoil naca2412 = new Airfoil(CSV_Utils.Read("Airfoils/NACA2412"));
        Airfoil naca0012 = new Airfoil(CSV_Utils.Read("Airfoils/NACA0012"));

        // ---- Wings ----
        // Local frame: X = forward, Y = up, Z = LEFT (Unity is left-handed).
        // Wings sit 1 m behind the origin (0.3 m behind the COM at x = -0.7: stable),
        // tail surfaces 6.6 m behind.
        float wingOffset = -0.6f;
        float tailOffset = -4.2f;

        float inc = elevatorIncidenceDeg * Mathf.Deg2Rad;
        Vector3 elevatorNormal = new Vector3(-Mathf.Sin(inc), Mathf.Cos(inc), 0f);

        plane = new Airplane(engine, gun, rb);

        plane.AddWing(WingRole.RightWing, new Wing(area: 6.96f, controlInput: 0f, span: 2.50f, flapRatio: 0.10f,
              wingNormal: Vector3.up, displacement: new Vector3(wingOffset, 0f, -2.35f), airfoil: naca64a204));

        plane.AddWing(WingRole.LeftWing, new Wing(area: 6.96f, controlInput: 0f, span: 2.50f, flapRatio: 0.10f,
              wingNormal: Vector3.up, displacement: new Vector3(wingOffset, 0f, +2.35f), airfoil: naca64a204));

        plane.AddWing(WingRole.ElevatorWing, new Wing(area: 6.54f, controlInput: 0f, span: 2.70f, flapRatio: 1.00f,
              wingNormal: elevatorNormal, displacement: new Vector3(tailOffset, -0.1f, 0f), airfoil: naca64a204));

        plane.AddWing(WingRole.RudderWing, new Wing(area: 5.31f, controlInput: 0f, span: 3.10f, flapRatio: 0.15f,
              wingNormal: Vector3.back, displacement: new Vector3(tailOffset, 0f, 0f), airfoil: naca64a204));

        plane.AddWing(WingRole.Hull, new Wing(area: 15.0f / 3, controlInput: 0f, span: 4.8f / 3f, flapRatio: 0f,
              wingNormal: Vector3.up, displacement: new Vector3(0.0f, 0f, -0.0f), airfoil: naca64a204));

        foreach (var (surface, transform) in ControlSurfaceTransforms)
        {
            plane.AddControlSurface(surface, transform);
        }
        if (ControlSurfaceTransforms.TryGetValue(ControlSurface.Rudder, out Transform rudderPivot))
            plane.rudderHingeBottom = rudderPivot;
        plane.rudderHingeTop = topHinge;


        plane.CacheHinges();
        RegisterLandingGear();

        GameObject prefab = Resources.Load<GameObject>("AIM-120");
        if (prefab == null)
        {
            Debug.LogError("Missile prefab not found");
            return;
        }

//         InfraredHomingSystem infraredHomingSystem = new InfraredHomingSystem();
//
//         GameObject instance = SpawnMissileOnPylon(prefab, PylonType.Pylon_far_right);
//         if (instance != null)
//         {
//             var missile = new Missile(instance.GetComponent<Rigidbody>(),
//                                       infraredHomingSystem,
//                                       new SolidFuelEngine(38000.0, 12.0));
//             Debug.Log($"MASS: {instance.GetComponent<Rigidbody>().mass}");
//             MissileWings.AddAim9Wings(missile, naca2412);   // or AddAim120Wings
//             instance.GetComponent<Rigidbody>().maxAngularVelocity = 20f;
//             plane.AttachMissile(new Pylon(PylonType.Pylon_far_right, instance.transform), missile);
//         }
//
//         InfraredHomingSystem infraredHomingSystem2 = new InfraredHomingSystem();
//
//         GameObject instance2 = SpawnMissileOnPylon(prefab, PylonType.Pylon_far_left);
//         if (instance2 != null)
//         {
//             // build the Missile / attach it here, using instance.GetComponent<Rigidbody>()
//
//             plane.AttachMissile(new Pylon(PylonType.Pylon_far_left, instance2.transform),
//             new Missile(instance2.GetComponent<Rigidbody>(), infraredHomingSystem2, new SolidFuelEngine(38000.0, 12.0)));
//
//         }
//
//         GameObject prefab2 = Resources.Load<GameObject>("AIM-9"); // path without extension
//         if (prefab2 == null)
//         {
//             Debug.LogError("Missile prefab not found");
//             return;
//         }
//
//         InfraredHomingSystem infraredHomingSystem3 = new InfraredHomingSystem();
//
//         GameObject instance3 = SpawnMissileOnPylon(prefab2, PylonType.Pylon11);
//         if (instance3 != null)
//         {
//             // build the Missile / attach it here, using instance.GetComponent<Rigidbody>()
//
//             plane.AttachMissile(new Pylon(PylonType.Pylon11, instance3.transform),
//             new Missile(instance3.GetComponent<Rigidbody>(), infraredHomingSystem3, new SolidFuelEngine(5200, 5.0)));
//
//         }
//
//         InfraredHomingSystem infraredHomingSystem4 = new InfraredHomingSystem();
//
//         GameObject instance4 = SpawnMissileOnPylon(prefab2, PylonType.Pylon);
//         if (instance4 != null)
//         {
//             // build the Missile / attach it here, using instance.GetComponent<Rigidbody>()
//
//             plane.AttachMissile(new Pylon(PylonType.Pylon, instance4.transform),
//             new Missile(instance4.GetComponent<Rigidbody>(), infraredHomingSystem4, new SolidFuelEngine(5200, 5.0)));
//
//         }

        if (playerCamera != null)
        {
            // Detach camera so aircraft rotation cannot affect it.
            playerCamera.transform.SetParent(null, true);

            Transform target = rb != null ? rb.transform : transform;
            Vector3 aircraftOrigin = target.position;
            Vector3 offset = playerCamera.transform.position - aircraftOrigin;

            if (offset.sqrMagnitude < 0.001f)
                offset = new Vector3(-10f, 5f, -10f);

            orbitDistance = Mathf.Clamp(
                offset.magnitude,
                minOrbitDistance,
                maxOrbitDistance
            );

            targetOrbitDistance = orbitDistance;

            Vector3 direction = offset.normalized;

            cameraYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            cameraPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(-direction.y, -1f, 1f)) * Mathf.Rad2Deg, -85f, 85f);
        }

        hudLastVel = rb.linearVelocity;
    }

    private void RegisterLandingGear()
    {
        plane.LandingGearTransitionDuration = landingGearTransitionDuration;
        plane.LandingGearRetractOffset = landingGearRetractOffset;
        plane.LandingGearHideProgress = landingGearHideProgress;
        plane.ClipLandingGearToFuselage = clipLandingGearToFuselage;
        plane.LandingGearClipHeight = landingGearClipHeight;

        Transform gearRoot = rb != null ? rb.transform : transform;

        if (landingGearParts != null && landingGearParts.Length > 0)
        {
            foreach (Transform part in landingGearParts)
                plane.AddLandingGearPart(part, gearRoot);
        }
        else
        {
            foreach (Transform child in gearRoot)
            {
                if (child.name.StartsWith("F-2-landing", System.StringComparison.OrdinalIgnoreCase)
                    && child.GetComponentInChildren<WheelCollider>(true) == null)
                {
                    plane.AddLandingGearPart(child, gearRoot);
                }
            }
        }

        WheelCollider[] colliders = (landingGearColliders != null && landingGearColliders.Length > 0)
            ? landingGearColliders
            : gearRoot.GetComponentsInChildren<WheelCollider>(true);

        foreach (WheelCollider wheel in colliders)
            plane.AddLandingGearCollider(wheel);
    }

    /// <summary>
    /// Spawns a missile on the given pylon in an inert state (kinematic, no gravity, no colliders).
    /// Returns the instance, or null if the pylon doesn't exist.
    /// </summary>
    private GameObject SpawnMissileOnPylon(GameObject missilePrefab, PylonType pylonType)
    {
        if (!TryGetPylon(pylonType, out Pylon pylon))
        {
            Debug.LogError($"Pylon '{pylonType}' not found on {name}");
            return null;
        }

        GameObject instance = Instantiate(
            missilePrefab,
            pylon.m_transform.position,
            pylon.m_transform.rotation,
            pylon.m_transform);

        if (instance.TryGetComponent(out Rigidbody missileRb))
        {
            missileRb.isKinematic = true;
            missileRb.useGravity = false;
        }

        foreach (Collider c in instance.GetComponentsInChildren<Collider>())
            c.enabled = false;

        return instance;
    }

    void Update()
    {
        if (Input.GetKeyDown(hudToggleKey)) showHud = !showHud;

        if (playerCamera == null) return;

        if (Input.GetKeyDown(KeyCode.C))
        {
            cameraFollow = !cameraFollow;
        }

        if (Input.GetMouseButton(0))
        {
            float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
            float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

            cameraYaw += mouseX;
            cameraPitch += invertOrbitY ? mouseY : -mouseY;
            cameraPitch = Mathf.Clamp(cameraPitch, -85f, 85f);
        }

        if (source.buttonPressed[3])
        {
            var missile = plane.ReleaseLoad(PylonType.Pylon_far_right);
            if (missile != null)
            {
                Missiles.Add(missile);
            }
        }

        if (source.buttonPressed[1])
        {
            var missile = plane.ReleaseLoad(PylonType.Pylon11);
            if (missile != null)
            {
                Missiles.Add(missile);
            }
        }

        if (source.buttonPressed[8])
        {
            if(plane.LandingGear == LandingGearState.Down){
                plane.SetLandingGear(LandingGearState.Up);
            }else{
                plane.SetLandingGear(LandingGearState.Down);
            }
        }


        float scroll = Input.GetAxis("Mouse ScrollWheel");

        targetOrbitDistance = Mathf.Clamp(
            targetOrbitDistance - scroll * zoomSensitivity,
            minOrbitDistance,
            maxOrbitDistance
        );
        Debug.Log($"InputSource mode = {source.mode}");


        plane.UpdateAnimations(source.input);
    }

    void LateUpdate()
    {
        if (playerCamera == null) return;

        Transform target = rb != null ? rb.transform : transform;
        Vector3 aircraftOrigin = target.position;

        Quaternion orbitRotation = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
        Vector3 orbitDirection = orbitRotation * Vector3.forward;
        Vector3 up = Vector3.up;

        if (cameraFollow)
        {
            // Snap on the first frame after enabling.
            if (!wasFollowing)
                smoothedRotation = target.rotation;

            // Frame-rate independent exponential smoothing of the aircraft's rotation.
            float t = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(followSmoothTime, 0.0001f));
            smoothedRotation = Quaternion.Slerp(smoothedRotation, target.rotation, t);

            // Orbit offset is expressed relative to the lagged aircraft rotation.
            orbitDirection = smoothedRotation * orbitDirection;
            up = smoothedRotation * Vector3.up;
        }

        wasFollowing = cameraFollow;

        float zoomT = cameraSmoothTime > 0f ? 1f - Mathf.Exp(-cameraSmoothTime * Time.deltaTime) : 1f;
        orbitDistance = Mathf.Lerp(orbitDistance, targetOrbitDistance, zoomT);

        // Smoothly zoomed orbit distance around the aircraft origin.
        playerCamera.transform.position = aircraftOrigin + orbitDirection * orbitDistance;

        playerCamera.transform.rotation = Quaternion.LookRotation(
            aircraftOrigin - playerCamera.transform.position,
            up
        );

        float a = Input.GetAxisRaw(source.aileronAxis);
        float r = Input.GetAxisRaw(source.rudderAxis);
        aMin = Mathf.Min(aMin, a); aMax = Mathf.Max(aMax, a);
        rMin = Mathf.Min(rMin, r); rMax = Mathf.Max(rMax, r);
        if (Time.frameCount % 30 == 0)
            Debug.Log($"ail raw {a:F2} [{aMin:F2}..{aMax:F2}]  rud raw {r:F2} [{rMin:F2}..{rMax:F2}]");
    }

    void FixedUpdate()
    {
        FlightInput inp = source.input;
        if (applyAero)
        {
            plane.ComputeForces(inp);
            lastThrust = plane.LastThrust;
            lastThrustVector = plane.LastThrustVector;
        }
        else
        {
            lastThrust = 0f;
            lastThrustVector = Vector3.zero;
        }
        UpdateHudData();
        gun.Tick(Time.fixedDeltaTime, Input.GetMouseButton(2), rb.linearVelocity);

        foreach (Missile m in Missiles)
        {
            m.computeForces();
        }

    }

    void UpdateHudData()
    {
        float dt = Time.fixedDeltaTime;
        Quaternion inv = Quaternion.Inverse(rb.rotation);

        hudWorldVel = rb.linearVelocity;
        hudLocalVel = inv * hudWorldVel;
        hudSpeed = hudWorldVel.magnitude;

        // world rad/s -> local deg/s (x = roll, y = yaw, z = pitch)
        hudLocalAngVelDeg = inv * rb.angularVelocity * Mathf.Rad2Deg;

        // G-load as felt by the pilot (includes gravity), in body axes
        hudAccel = (hudWorldVel - hudLastVel) / dt;
        hudLastVel = hudWorldVel;
        Vector3 specific = inv * (hudAccel - Physics.gravity);
        hudG = specific.y / 9.81f;                         // positive = pushed into the seat (pulling up)
        hudGSmooth = Mathf.Lerp(hudGSmooth, hudG, 0.1f);

        // Local +X is forward. AoA positive = nose above the flight path.
        if (hudLocalVel.x > 0.1f)
        {
            hudAoA = Mathf.Atan2(-hudLocalVel.y, hudLocalVel.x) * Mathf.Rad2Deg;
            hudSideslip = Mathf.Atan2(-hudLocalVel.z, hudLocalVel.x) * Mathf.Rad2Deg; // +Z is left, so positive = drifting right
        }
        else hudAoA = hudSideslip = 0f;
    }

    static string Fmt(Vector3 v) => $"({v.x,7:F1}, {v.y,7:F1}, {v.z,7:F1})";

    void OnGUI()
    {
        if (!showHud || rb == null) return;

        bool abOn = engine != null && engine.AfterburnerEnabled;
        float maxThrust = engine != null ? (float)engine.MaxThrust * (abOn ? 2f : 1f) : 0f;
        float thrustFrac = maxThrust > 0f ? Mathf.Clamp01(lastThrust / maxThrust) : 0f;

        string text =
            $"Speed:      {hudSpeed,7:F1} m/s  ({hudSpeed * 3.6f:F0} km/h)\n" +
            $"Altitude:   {rb.position.y,7:F1} m\n" +
            $"Vel world:  {Fmt(hudWorldVel)}\n" +
            $"Vel local:  {Fmt(hudLocalVel)}\n" +
            $"AngVel local (deg/s)\n" +
            $"  roll {hudLocalAngVelDeg.x,7:F1}  yaw {hudLocalAngVelDeg.y,7:F1}  pitch {hudLocalAngVelDeg.z,7:F1}\n" +
            $"Accel world: {Fmt(hudAccel)}\n" +
            $"G-load:     {hudGSmooth,7:F2} g\n" +
            $"AoA / Slip: {hudAoA,6:F1}° / {hudSideslip,6:F1}°\n" +
            $"Throttle:   {source.input.throttle,5:F2}   Trim: {source.input.trim,5:F2}\n" +
            $"Thrust:     {lastThrust,8:F0} / {maxThrust:F0} N  (AB {(abOn ? "ON" : "OFF")})\n" +
            $"Thrust vec: {Fmt(lastThrustVector)} N\n" +
            $"Mass {rb.mass:F0} kg  LinDamp {rb.linearDamping:F2}  AngDamp {rb.angularDamping:F2}";

        GUI.Box(new Rect(10, 10, 420, 268), GUIContent.none);
        GUI.Label(new Rect(18, 14, 405, 240), text);

        // Thrust bar
        Rect barBg = new Rect(18, 250, 400, 16);
        GUI.Box(barBg, GUIContent.none);
        Color prevColor = GUI.color;
        GUI.color = abOn ? new Color(1f, 0.55f, 0.1f) : new Color(0.2f, 0.85f, 1f);
        GUI.DrawTexture(new Rect(barBg.x + 2, barBg.y + 2, (barBg.width - 4) * thrustFrac, barBg.height - 4), Texture2D.whiteTexture);
        GUI.color = prevColor;
    }

    void OnDrawGizmos()
    {
        if (!drawDebugRays || rb == null || !Application.isPlaying) return;

        Vector3 com = rb.worldCenterOfMass;

        Gizmos.color = Color.green;                       // velocity
        Gizmos.DrawRay(com, hudWorldVel * 0.1f);

        Gizmos.color = Color.red;                         // angular velocity axis
        Gizmos.DrawRay(com, rb.angularVelocity * 3f);

        if (lastThrustVector.sqrMagnitude > 1e-4f)        // engine thrust vector
        {
            Vector3 thrustRay = lastThrustVector * debugRayScale;
            Gizmos.color = Color.magenta;
            Gizmos.DrawRay(com, thrustRay);
            Gizmos.DrawSphere(com + thrustRay, 0.15f);
        }

        Gizmos.color = Color.yellow;                      // center of mass
        Gizmos.DrawSphere(com, 0.1f);
    }

    void OnDestroy()
    {
        plane?.DisposeLandingGearResources();
    }

    public bool TryGetPylon(PylonType type, out Pylon pylon)
    {
        if (pylons.TryGetValue(type, out Transform t))
        {
            pylon = new Pylon(type, t);
            return true;
        }
        pylon = default;
        return false;
    }
}