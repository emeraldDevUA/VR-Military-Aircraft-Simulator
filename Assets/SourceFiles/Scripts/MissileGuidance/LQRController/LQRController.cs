using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class LQRController : MonoBehaviour
{
    // PN
    public float pnN = 4f;                // N, usually 3–5. Higher: stronger, earlier course correction
    public float pnMaxAcceleration = 40f; // aMax, m/s². Lower: wider turns, more misses
    public float pnHitRadius = 0.2f;      // m, |r| below this counts as a hit
    public float pursuitAngle = 45f;      // deg, above this angle to the target PN is replaced by pursuit. 180 disables pursuit
    public Transform target;

    private ProportionalNavigation pn;

    // LQR, Bryson's rule: q = 1 / max²
    public float inertia = 0.2f;          // I, kg·m². Higher: slower turns
    public float eMax = 0.2f;             // rad, allowed angle error. Lower: larger k1, faster turns
    public float wMax = 5f;               // rad/s, allowed angular velocity. Lower: larger k2, more damping
    public float uMax = 3f;               // N·m, torque limit. Higher: more aggressive

    // Flight
    public float tau = 0.2f;              // τ, s. Higher: stronger reaction to the PN command
    public float alignRate = 4f;          // 1/s, how fast velocity turns toward the nose. 0: no turning

    public PNStatus LastPNStatus { get; private set; } = PNStatus.NotClosing;

    private Rigidbody rb;
    private LQRAttitude lqr;
    private Vector3 pnAcceleration;       // a

    private Transform cachedTarget;
    private Rigidbody cachedTargetRb;

    void Start()
    {
        rb = GetComponent<Rigidbody>();

        // diag(I, I, I), same I as in LQR
        rb.inertiaTensor = Vector3.one * inertia;
        rb.inertiaTensorRotation = Quaternion.identity;

        pn = new ProportionalNavigation(pnN, pnMaxAcceleration, pnHitRadius, pursuitAngle);
        lqr = new LQRAttitude(inertia, eMax, wMax, uMax);
    }

    void FixedUpdate()
    {
        UpdatePNCommand();

        // d = normalize(v + a·τ)
        Vector3 toTarget = target != null ? target.position - transform.position : Vector3.zero;
        Vector3 desiredDir = LQRAttitude.DesiredDirection(rb.linearVelocity, pnAcceleration, tau, toTarget);

        if (desiredDir.sqrMagnitude < 0.001f)
            return;

        // u = k1·e − k2·ω
        Vector3 forward = transform.forward;
        Vector3 torque = lqr.ComputeTorque(forward, desiredDir, rb.angularVelocity);
        rb.AddTorque(torque, ForceMode.Force);

        // v = slerp(v, |v|·forward, alignRate·dt)
        Vector3 currentVel = rb.linearVelocity;
        float speed = currentVel.magnitude;
        if (speed > 0.01f)
        {
            Vector3 targetVel = forward * speed;
            rb.linearVelocity = Vector3.Slerp(currentVel, targetVel, alignRate * Time.fixedDeltaTime);
        }
    }

    private void UpdatePNCommand()
    {
        if (target == null)
        {
            pnAcceleration = Vector3.zero;
            LastPNStatus = PNStatus.NotClosing;
            return;
        }

        if (target != cachedTarget)
        {
            cachedTarget = target;
            cachedTargetRb = target.GetComponent<Rigidbody>();
        }
        Vector3 targetVelocity = cachedTargetRb != null ? cachedTargetRb.linearVelocity : Vector3.zero;

        PNCommand cmd = pn.Compute(
            transform.position,
            rb.linearVelocity,
            target.position,
            targetVelocity
        );

        pnAcceleration = cmd.Acceleration;
        LastPNStatus = cmd.Status;
    }
}
