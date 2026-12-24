using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Bends the seated pilot's spine, neck and arms to follow the headset and controllers.
[DefaultExecutionOrder(200)]
public class CockpitPilotBody : MonoBehaviour
{
    [Serializable]
    public class Arm
    {
        public Transform upper;
        public Transform lower;
        public Transform hand;
        public Transform[] index = new Transform[0];
        public Transform[] thumb = new Transform[0];
        public Transform controller;
        public XRBaseInputInteractor interactor;
        public GameObject controllerModel;
        public CockpitHand glove;

        [NonSerialized] public float weight;
        [NonSerialized] public float grabWeight;
        [NonSerialized] public Vector3 fingerAxis;
        [NonSerialized] public Vector3 palmAxis;
        [NonSerialized] public Vector3 thumbAxis;
        [NonSerialized] public Vector3 hingeAxis;
        [NonSerialized] public Quaternion[] rest;
        [NonSerialized] public InputAction grip;
        [NonSerialized] public InputAction trigger;
        [NonSerialized] public InputAction trackingState;
        [NonSerialized] public Vector3 lastGrab;
        [NonSerialized] public CockpitHand.Shape holdShape;
        [NonSerialized] public Quaternion gloveFromHand;
        [NonSerialized] public Quaternion cuffFromLower;
        [NonSerialized] public Vector3 lowerRest;
        [NonSerialized] public Vector3 gloveWrist;

        // Reads the hand and glove axes from the rest pose.
        public void Measure(bool isLeft)
        {
            Vector3 finger = index.Length > 0 ? index[0].position - hand.position : hand.up;
            Vector3 thumbSide = thumb.Length > 0 ? thumb[0].position - hand.position : hand.right;
            Vector3 palm = Vector3.Cross(finger, thumbSide) * (isLeft ? -1f : 1f);
            fingerAxis = hand.InverseTransformDirection(finger).normalized;
            palmAxis = Vector3.ProjectOnPlane(hand.InverseTransformDirection(palm), fingerAxis).normalized;
            if (glove == null)
                return;
            glove.MeasureAxes();
            Quaternion gloveAxes = Quaternion.Inverse(Quaternion.LookRotation(glove.FingerAxis, glove.PalmAxis));
            gloveFromHand = Quaternion.LookRotation(fingerAxis, palmAxis) * gloveAxes;
            cuffFromLower = Quaternion.Inverse(lower.rotation) * Quaternion.LookRotation(hand.position - lower.position, hand.rotation * palmAxis) * gloveAxes;
        }
    }

    private const int PositionAndRotation = 3;

    public Transform head;
    public Transform rig;

    [Header("Bones")]
    public Transform spine;
    public Transform chest;
    public Transform upperChest;
    public Transform neck;
    public Arm left = new Arm();
    public Arm right = new Arm();

    [Header("Head")]
    [Range(0f, 1f)] public float torsoYaw = 0.4f;
    [Range(0f, 1f)] public float torsoPitch = 0.15f;
    public float maxTorsoTurn = 35f;
    public float maxLean = 35f;
    [Tooltip("Eye position relative to the neck pivot, in head space. Turning the head about this pivot is not a lean.")]
    public Vector3 eyeFromNeck = new Vector3(0f, 0.1f, 0.09f);

    [Header("Hands")]
    [Tooltip("Wrist position in right controller space. The left hand mirrors x.")]
    public Vector3 wristOffset = new Vector3(0.03f, 0f, -0.075f);
    [Tooltip("Extra hand rotation in right controller space, degrees. The left hand mirrors y and z.")]
    public Vector3 handAngles = Vector3.zero;
    public float blendTime = 0.15f;
    public float fingerCurl = 70f;
    public bool hideControllerModels = true;
    [Tooltip("How far the arm may stretch past its length to keep the hand on the controller.")]
    [Range(1f, 1.5f)] public float maxStretch = 1.15f;

    private Transform[] torso;
    private Quaternion[] torsoRest;
    private bool started;

    void Awake()
    {
        torso = upperChest == chest ? new[] { spine, chest, neck } : new[] { spine, chest, upperChest, neck };
        torsoRest = Array.ConvertAll(torso, b => b.localRotation);
        Setup(left, "LeftHand");
        Setup(right, "RightHand");
    }

    private static void Setup(Arm arm, string usage)
    {
        arm.rest = new[] { arm.upper.localRotation, arm.lower.localRotation, arm.hand.localRotation };
        arm.lowerRest = arm.lower.localPosition;
        Array.Resize(ref arm.rest, 3 + arm.index.Length + arm.thumb.Length);
        for (int i = 0; i < arm.index.Length; i++)
            arm.rest[3 + i] = arm.index[i].localRotation;
        for (int i = 0; i < arm.thumb.Length; i++)
            arm.rest[3 + arm.index.Length + i] = arm.thumb[i].localRotation;

        if (arm.glove != null)
            arm.glove.EnsureSetup();
        arm.Measure(usage == "LeftHand");
        Vector3 thumb = arm.thumb.Length > 0 ? arm.thumb[0].position - arm.hand.position : arm.hand.right;
        Vector3 thumbDir = arm.thumb.Length > 1 ? arm.thumb[arm.thumb.Length - 1].position - arm.thumb[0].position : thumb;
        arm.thumbAxis = Vector3.Cross(arm.hand.InverseTransformDirection(thumbDir).normalized, arm.palmAxis).normalized;
        Vector3 hinge = Vector3.Cross(arm.lower.position - arm.upper.position, arm.hand.position - arm.lower.position);
        if (hinge.sqrMagnitude < 1e-8f)
            hinge = Vector3.Cross(arm.lower.position - arm.upper.position, arm.upper.forward);
        arm.hingeAxis = arm.upper.InverseTransformDirection(hinge).normalized;

        arm.grip = new InputAction(usage + " Grip", InputActionType.Value, $"<XRController>{{{usage}}}/{{Grip}}");
        arm.trigger = new InputAction(usage + " Trigger", InputActionType.Value, $"<XRController>{{{usage}}}/{{Trigger}}");
        if (arm.controller != null && arm.controller.TryGetComponent(out TrackedPoseDriver driver))
            arm.trackingState = driver.trackingStateInput.action;
    }

    void Start()
    {
        // Subscribed after every OnEnable, so this runs after the TrackedPoseDrivers in the same input update.
        started = true;
        InputSystem.onAfterUpdate += OnInputUpdate;
    }

    private void OnInputUpdate()
    {
        if (InputState.currentUpdateType == InputUpdateType.BeforeRender)
            Solve();
    }

    void OnEnable()
    {
        foreach (Arm arm in new[] { left, right })
        {
            arm.grip?.Enable();
            arm.trigger?.Enable();
        }
        if (started)
            InputSystem.onAfterUpdate += OnInputUpdate;
    }

    void OnDisable()
    {
        InputSystem.onAfterUpdate -= OnInputUpdate;
        foreach (Arm arm in new[] { left, right })
        {
            arm.grip?.Disable();
            arm.trigger?.Disable();
            if (arm.controllerModel != null)
                arm.controllerModel.SetActive(true);
        }
        RestorePose();
    }

    void OnDestroy()
    {
        foreach (Arm arm in new[] { left, right })
        {
            arm.grip?.Dispose();
            arm.trigger?.Dispose();
        }
    }

    void LateUpdate()
    {
        float step = Time.deltaTime / Mathf.Max(blendTime, 0.001f);
        foreach (Arm arm in new[] { left, right })
        {
            arm.weight = Mathf.MoveTowards(arm.weight, Tracked(arm) ? 1f : 0f, step);
            bool holding = arm.weight > 0f && Grabbed(arm, arm.controller.position, out _);
            if (holding)
                arm.holdShape = CockpitHand.ShapeOf(arm.interactor.firstInteractableSelected as Component);
            arm.grabWeight = Mathf.MoveTowards(arm.grabWeight, holding ? 1f : 0f, step);
            if (arm.glove != null)
                arm.glove.Drive(arm.weight >= 0.5f, Read(arm.grip), Read(arm.trigger), holding ? arm.holdShape : (CockpitHand.Shape?)null, Time.deltaTime);
            bool showModel = !hideControllerModels || arm.weight < 0.5f;
            if (arm.controllerModel != null && arm.controllerModel.activeSelf != showModel)
                arm.controllerModel.SetActive(showModel);
        }
        Solve();
    }

    public void Solve()
    {
        if (head == null || rig == null)
            return;
        RestorePose();
        Lean();
        Turn();
        Reach(left, -1f);
        Reach(right, 1f);
        PlaceGlove(left);
        PlaceGlove(right);
    }

    // The glove follows the controller even where the arm falls short, so what the fingers touch is where the player reached.
    private static void PlaceGlove(Arm arm)
    {
        if (arm.glove == null)
            return;
        arm.glove.Place(arm.weight > 0f ? arm.gloveWrist : arm.hand.position, arm.hand.rotation * arm.gloveFromHand);
        arm.glove.PlaceCuff(arm.hand.position, arm.lower.rotation * arm.cuffFromLower);
    }

    private void RestorePose()
    {
        for (int i = 0; i < torso.Length; i++)
            torso[i].localRotation = torsoRest[i];
        foreach (Arm arm in new[] { left, right })
        {
            arm.upper.localRotation = arm.rest[0];
            arm.lower.localRotation = arm.rest[1];
            arm.hand.localRotation = arm.rest[2];
            arm.lower.localPosition = arm.lowerRest;
            for (int i = 0; i < arm.index.Length; i++)
                arm.index[i].localRotation = arm.rest[3 + i];
            for (int i = 0; i < arm.thumb.Length; i++)
                arm.thumb[i].localRotation = arm.rest[3 + arm.index.Length + i];
        }
    }

    // Moves the neck with the head's lean from the seated position by bending the spine and chest.
    private void Lean()
    {
        Vector3 pivot = head.position - head.rotation * eyeFromNeck;
        Vector3 lean = pivot - (rig.position - rig.rotation * eyeFromNeck);
        Vector3 from = neck.position - spine.position;
        Vector3 to = from + lean;
        Quaternion bend = ClampAngle(Quaternion.FromToRotation(from, to), maxLean);
        Quaternion half = Quaternion.Slerp(Quaternion.identity, bend, 0.5f);
        spine.rotation = half * spine.rotation;
        chest.rotation = half * chest.rotation;
    }

    // Shares the head's yaw and pitch between the torso and the neck.
    private void Turn()
    {
        Quaternion local = Quaternion.Inverse(rig.rotation) * head.rotation;
        Vector3 f = local * Vector3.forward;
        Vector3 flat = new Vector3(f.x, 0f, f.z);
        if (flat.sqrMagnitude < 0.01f)
        {
            Vector3 u = local * Vector3.up * -Mathf.Sign(f.y);
            flat = new Vector3(u.x, 0f, u.z);
        }
        float yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
        Quaternion torsoLocal = ClampAngle(Quaternion.Euler(pitch * torsoPitch, yaw * torsoYaw, 0f), maxTorsoTurn);
        Quaternion torsoTurn = rig.rotation * torsoLocal * Quaternion.Inverse(rig.rotation);
        Quaternion share = Quaternion.Slerp(Quaternion.identity, torsoTurn, 1f / (torso.Length - 1));
        for (int i = 0; i < torso.Length - 1; i++)
            torso[i].rotation = share * torso[i].rotation;
        Quaternion neckTurn = rig.rotation * (local * Quaternion.Inverse(torsoLocal)) * Quaternion.Inverse(rig.rotation);
        neck.rotation = neckTurn * neck.rotation;
    }

    private void Reach(Arm arm, float side)
    {
        if (arm.weight <= 0f)
            return;

        Transform c = arm.controller;
        Quaternion grip = c.rotation * Quaternion.Euler(handAngles.x, handAngles.y * side, handAngles.z * side);
        Vector3 fingers = grip * Vector3.forward;
        Vector3 palm = grip * Vector3.right * -side;
        Quaternion handRotation = Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(Quaternion.LookRotation(arm.fingerAxis, arm.palmAxis));
        CockpitHand glove = arm.glove;
        Quaternion gloveRotation = handRotation * arm.gloveFromHand;
        Vector3 anchor = Vector3.zero;
        Vector3 fist = c.position;
        if (glove != null)
        {
            fist += grip * new Vector3(glove.gripOffset.x * side, glove.gripOffset.y, glove.gripOffset.z);
            anchor = arm.holdShape == CockpitHand.Shape.Pinch ? glove.PinchLocal : glove.GripLocal;
            fist += glove.Offset(anchor - glove.GripLocal, gloveRotation);
        }
        // Kept in rig space: the cockpit can move tens of metres while the release blends out.
        if (Grabbed(arm, fist, out Vector3 grab))
            arm.lastGrab = rig.InverseTransformPoint(grab);
        if (arm.grabWeight > 0f)
            fist = Vector3.Lerp(fist, rig.TransformPoint(arm.lastGrab), arm.grabWeight);

        Vector3 wrist = glove != null
            ? fist - glove.Offset(anchor, gloveRotation)
            : fist + grip * new Vector3(wristOffset.x * side, wristOffset.y, wristOffset.z);

        Vector3 target = Vector3.Lerp(arm.hand.position, wrist, arm.weight);
        Quaternion targetRotation = Quaternion.Slerp(arm.hand.rotation, handRotation, arm.weight);
        Vector3 hint = arm.upper.position + rig.right * (0.3f * side) - rig.up * 0.35f - rig.forward * 0.1f;
        arm.gloveWrist = target;
        TwoBone(arm, target, hint, maxStretch);
        ShareTwist(arm, targetRotation);
        arm.hand.rotation = targetRotation;
        if (glove != null)
            return;

        float curl = arm.weight * Mathf.Lerp(0.45f, 1f, Mathf.Max(Read(arm.grip), arm.grabWeight));
        float indexCurl = Mathf.Max(curl, arm.weight * Read(arm.trigger));
        Curl(arm.index, arm.hand.rotation * Vector3.Cross(arm.fingerAxis, arm.palmAxis), indexCurl);
        Curl(arm.thumb, arm.hand.rotation * arm.thumbAxis, curl * 0.5f);
    }

    private void Curl(Transform[] joints, Vector3 axis, float amount)
    {
        if (amount <= 0f || joints.Length == 0)
            return;
        Quaternion bend = Quaternion.AngleAxis(fingerCurl * amount / Mathf.Max(joints.Length, 1) * 1.5f, axis);
        foreach (Transform joint in joints)
            joint.rotation = bend * joint.rotation;
    }

    private bool Tracked(Arm arm)
    {
        if (arm.controller == null || !arm.controller.gameObject.activeInHierarchy)
            return false;
        InputAction state = arm.trackingState;
        if (state != null && state.enabled && state.controls.Count > 0)
            return (state.ReadValue<int>() & PositionAndRotation) == PositionAndRotation;
        return arm.controller.localPosition != Vector3.zero;
    }

    private static bool Grabbed(Arm arm, Vector3 fist, out Vector3 point)
    {
        point = fist;
        if (arm.interactor == null || !arm.interactor.hasSelection || !(arm.interactor.firstInteractableSelected is XRBaseInteractable control))
            return false;
        float best = float.MaxValue;
        foreach (Collider collider in control.colliders)
        {
            if (collider == null || !collider.enabled || (collider is MeshCollider mesh && !mesh.convex))
                continue;
            Vector3 p = collider.ClosestPoint(fist);
            float d = (p - fist).sqrMagnitude;
            if (d < best)
            {
                best = d;
                point = p;
            }
        }
        return best < float.MaxValue;
    }

    private static float Read(InputAction action) =>
        action != null && action.enabled && action.controls.Count > 0 ? Mathf.Clamp01(action.ReadValue<float>()) : 0f;

    // Analytic two-bone IK: the elbow goes in the plane of the hint and the elbow's hinge is turned into that plane.
    private static void TwoBone(Arm arm, Vector3 target, Vector3 hint, float maxStretch)
    {
        Transform upper = arm.upper, lower = arm.lower, end = arm.hand;
        Vector3 a = upper.position;
        Vector3 toTarget = target - a;
        if (toTarget.sqrMagnitude < 1e-8f)
            return;
        // The stretch goes on the upper arm so the forearm and its cuff still reach the glove.
        float upperRestLength = Vector3.Distance(a, lower.position);
        float length = upperRestLength + Vector3.Distance(lower.position, end.position);
        float extra = Mathf.Clamp(toTarget.magnitude - length, 0f, (maxStretch - 1f) * length);
        if (extra > 0f)
            lower.localPosition = arm.lowerRest * (1f + extra / upperRestLength);
        float upperLength = Vector3.Distance(a, lower.position);
        float lowerLength = Vector3.Distance(lower.position, end.position);
        float distance = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(upperLength - lowerLength) + 0.001f, upperLength + lowerLength - 0.001f);
        Vector3 dir = toTarget.normalized;

        Vector3 bendDir = Vector3.ProjectOnPlane(hint - a, dir);
        if (bendDir.sqrMagnitude < 1e-8f)
            bendDir = Vector3.ProjectOnPlane(lower.position - a, dir);
        bendDir.Normalize();

        float cos = Mathf.Clamp((upperLength * upperLength + distance * distance - lowerLength * lowerLength) / (2f * upperLength * distance), -1f, 1f);
        Vector3 elbow = a + dir * (upperLength * cos) + bendDir * (upperLength * Mathf.Sqrt(1f - cos * cos));
        Vector3 wrist = a + dir * distance;

        upper.rotation = Quaternion.FromToRotation(lower.position - a, elbow - a) * upper.rotation;
        Vector3 bone = elbow - a;
        Vector3 have = Vector3.ProjectOnPlane(upper.rotation * arm.hingeAxis, bone);
        Vector3 want = Vector3.ProjectOnPlane(Vector3.Cross(bone, wrist - elbow), bone);
        if (have.sqrMagnitude > 1e-8f && want.sqrMagnitude > 1e-8f)
            upper.rotation = Quaternion.FromToRotation(have, want) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(end.position - lower.position, wrist - lower.position) * lower.rotation;
    }

    // Moves half of the wrist's roll onto the forearm so the skin at the wrist does not wring.
    private static void ShareTwist(Arm arm, Quaternion handRotation)
    {
        Vector3 axis = (arm.hand.position - arm.lower.position).normalized;
        Vector3 have = Vector3.ProjectOnPlane(arm.hand.rotation * arm.palmAxis, axis);
        Vector3 want = Vector3.ProjectOnPlane(handRotation * arm.palmAxis, axis);
        if (have.sqrMagnitude < 1e-8f || want.sqrMagnitude < 1e-8f)
            return;
        float roll = Vector3.SignedAngle(have, want, axis);
        arm.lower.rotation = Quaternion.AngleAxis(roll * 0.5f, axis) * arm.lower.rotation;
    }

    private static Quaternion ClampAngle(Quaternion q, float max)
    {
        q.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f)
            angle -= 360f;
        if (Mathf.Abs(angle) <= max || float.IsNaN(axis.x))
            return q;
        return Quaternion.AngleAxis(Mathf.Sign(angle) * max, axis);
    }
}
