using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Keyboard harness for the AIM-120 anti-air missile demo.</summary>
public class AntiAirKeyboardTestController : MonoBehaviour
{
    [SerializeField] private Rigidbody missileBody;
    [SerializeField] private float launchSpeed = 250f;
    [SerializeField] private bool useLqrController = false;
    [SerializeField] private KeyCode fireKey = KeyCode.Space;
    [SerializeField] private KeyCode nextTargetKey = KeyCode.Tab;
    [SerializeField] private KeyCode resetKey = KeyCode.R;

    private AntiAirMissile missile;
    private InfraredHomingSystem seeker;
    private Target selectedTarget;
    private bool launched;
    private string status = "Select a target and press Space to fire.";

    private void Awake()
    {
        if (missileBody == null)
        {
            Debug.LogError("Anti-air test controller needs a missile Rigidbody.", this);
            enabled = false;
            return;
        }

        Airfoil airfoil = new Airfoil(CSV_Utils.Read("Airfoils/NASA_AMES_63A108_MOD_Re1e6"));
        seeker = new InfraredHomingSystem();
        var engine = new SolidFuelEngine(15000.0, 60.0);
        missile = useLqrController
            ? new LQRAntiAirMissile(missileBody, seeker, engine)
            : new AntiAirMissile(missileBody, seeker, engine);
        MissileWings.AddAim120Wings(missile, airfoil);
        missileBody.maxAngularVelocity = 100f;
        SelectNextTarget();
    }

    private void Update()
    {
        if (Input.GetKeyDown(resetKey))
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            return;
        }

        if (!launched && Input.GetKeyDown(nextTargetKey))
            SelectNextTarget();

        if (!launched && Input.GetKeyDown(fireKey))
            Fire();
    }

    private void FixedUpdate()
    {
        if (launched)
            missile.computeForces();
    }

    private void SelectNextTarget()
    {
        var targets = Target.Active;
        if (targets.Count == 0)
        {
            selectedTarget = null;
            status = "No targets found in this scene.";
            return;
        }

        int current = -1;
        for (int i = 0; i < targets.Count; i++)
            if (targets[i] == selectedTarget) { current = i; break; }

        selectedTarget = targets[(current + 1) % targets.Count];
        status = $"Selected: {selectedTarget.name}";
    }

    private void Fire()
    {
        if (selectedTarget == null || selectedTarget.RigidBody == null)
        {
            status = "No valid target selected.";
            return;
        }

        if (!seeker.TryLock(selectedTarget))
        {
            status = $"IR seeker cannot lock {selectedTarget.name}.";
            return;
        }

        missile.Attack();
        Vector3 direction = selectedTarget.RigidBody.worldCenterOfMass - missileBody.position;
        if (direction.sqrMagnitude < 0.00001f)
        {
            status = "Target is too close to determine launch direction.";
            seeker.ReleaseLock();
            return;
        }

        missile.Release(null, direction.normalized, launchSpeed);
        launched = true;
        status = $"Fired at {selectedTarget.name} · PN: {missile.LastPNStatus}";
    }

    private void OnGUI()
    {
        string mode = useLqrController ? "LQR" : "PID";
        GUI.Box(new Rect(16, 16, 350, 112), $"ANTI-AIR MISSILE TEST ({mode})");
        GUI.Label(new Rect(30, 43, 325, 20), "TAB  Select target");
        GUI.Label(new Rect(30, 63, 325, 20), "SPACE  Lock and launch AIM-120");
        GUI.Label(new Rect(30, 83, 325, 20), "R  Reset test scene");
        GUI.Label(new Rect(30, 103, 325, 20), status);
    }
}
