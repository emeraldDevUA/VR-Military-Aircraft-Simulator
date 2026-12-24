using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Glove hand placed by CockpitPilotBody. Blends between point, pinch and grab poses and carries the poke point on the index tip.
public class CockpitHand : MonoBehaviour
{
    public enum Shape { Point, Pinch, Grab }

    [Serializable]
    public class Finger
    {
        [Tooltip("Metacarpal to distal. The thumb has no intermediate.")]
        public Transform[] joints = new Transform[0];
        public Transform tip;
        [NonSerialized] public Vector3 bendAxis;
    }

    private const int Point = 0, Pinch = 1, Grab = 2, GrabOnTrigger = 3, Relaxed = 4, PoseCount = 5;

    // Proximal, intermediate and distal curl in degrees for index, middle, ring and little.
    private static readonly Vector3[][] Curls =
    {
        new[] { new Vector3(5f, 5f, 0f), new Vector3(75f, 95f, 50f), new Vector3(80f, 95f, 50f), new Vector3(85f, 90f, 45f) },
        new[] { new Vector3(35f, 50f, 25f), new Vector3(40f, 55f, 30f), new Vector3(50f, 60f, 30f), new Vector3(55f, 60f, 30f) },
        new[] { new Vector3(60f, 75f, 40f), new Vector3(65f, 80f, 45f), new Vector3(70f, 80f, 45f), new Vector3(75f, 80f, 45f) },
        new[] { new Vector3(25f, 40f, 20f), new Vector3(65f, 80f, 45f), new Vector3(70f, 80f, 45f), new Vector3(75f, 80f, 45f) },
        new[] { new Vector3(22f, 32f, 15f), new Vector3(30f, 38f, 18f), new Vector3(36f, 42f, 20f), new Vector3(42f, 44f, 20f) },
    };

    private static readonly float[] ThumbLimits = { 60f, 55f, 70f };
    private static readonly Dictionary<IXRInteractor, CockpitHand> hands = new Dictionary<IXRInteractor, CockpitHand>();

    public bool isLeft;
    public Transform wrist;
    public Transform palm;
    public Finger thumb = new Finger();
    public Finger index = new Finger();
    public Finger middle = new Finger();
    public Finger ring = new Finger();
    public Finger little = new Finger();
    [Tooltip("Rides on the forearm so the glove closes over the sleeve.")]
    public Transform cuff;
    [Tooltip("Halfway between the cuff and the wrist.")]
    public Transform cuffBend;

    [Header("Interaction")]
    public XRBaseInputInteractor grabber;
    public Transform pokePoint;
    public GameObject pokeVisual;

    [Header("Fit")]
    [Tooltip("Where the controller sits in the closed hand, from the palm along its normal.")]
    public float fistDepth = 0.035f;
    [Tooltip("Moves the hand in right controller space. The left hand mirrors x.")]
    public Vector3 gripOffset = Vector3.zero;
    public float poseBlendTime = 0.08f;
    [Range(0f, 1f)] public float pointThreshold = 0.85f;
    [Tooltip("Distance from the index tip back to the poke contact.")]
    public float pokeInset = 0.005f;

    public bool Tracked { get; private set; }
    public bool Holding { get; private set; }
    public bool IsPointing => Tracked && !Holding && weights[Point] >= pointThreshold;
    public Vector3 FingerAxis { get; private set; }
    public Vector3 PalmAxis { get; private set; }
    public Vector3 GripLocal { get; private set; }
    public Vector3 PinchLocal { get; private set; }
    public float Scale { get; private set; } = 1f;
    public Vector3 PinchPoint => wrist.TransformPoint(PinchLocal);

    private Finger[] fingers;
    private Transform[] joints;
    private Quaternion[] rest;
    private Quaternion[][] poses;
    private readonly float[] weights = new float[PoseCount];
    private readonly float[] wanted = new float[PoseCount];
    private bool ready;

    void Awake() => EnsureSetup();

    void OnEnable()
    {
        if (grabber != null)
            hands[grabber] = this;
    }

    void OnDisable()
    {
        if (grabber != null && hands.TryGetValue(grabber, out CockpitHand hand) && hand == this)
            hands.Remove(grabber);
        if (pokeVisual != null)
            pokeVisual.SetActive(true);
    }

    public void EnsureSetup()
    {
        if (ready)
            return;
        ready = true;
        fingers = new[] { index, middle, ring, little };
        var all = new List<Transform>();
        foreach (Finger f in new[] { thumb, index, middle, ring, little })
            all.AddRange(f.joints);
        joints = all.ToArray();
        rest = Array.ConvertAll(joints, j => j.localRotation);
        Scale = Mathf.Abs(wrist.lossyScale.x);

        Vector3 palmNormal = MeasureAxes();
        foreach (Finger f in fingers)
        {
            Vector3 along = f.tip.position - f.joints[1].position;
            Vector3 axis = Vector3.Cross(along, palmNormal).normalized;
            Vector3 moved = Quaternion.AngleAxis(10f, axis) * along - along;
            if (Vector3.Dot(moved, palmNormal) < 0f)
                axis = -axis;
            f.bendAxis = wrist.InverseTransformDirection(axis);
        }

        Vector3 palmCenter = palm != null ? palm.position : Vector3.Lerp(wrist.position, middle.joints[1].position, 0.5f);
        GripLocal = wrist.InverseTransformPoint(palmCenter + palmNormal * fistDepth);

        poses = new Quaternion[PoseCount][];
        for (int p = 0; p < PoseCount; p++)
        {
            Build(p, palmNormal);
            poses[p] = Array.ConvertAll(joints, j => j.localRotation);
            if (p == Pinch)
                PinchLocal = wrist.InverseTransformPoint(Vector3.Lerp(index.tip.position, thumb.tip.position, 0.5f));
        }
        for (int i = 0; i < joints.Length; i++)
            joints[i].localRotation = poses[Relaxed][i];
        weights[Relaxed] = 1f;
    }

    public Vector3 MeasureAxes()
    {
        Vector3 finger = middle.joints[1].position - wrist.position;
        Vector3 thumbSide = Vector3.ProjectOnPlane(index.joints[1].position - little.joints[1].position, finger);
        Vector3 palmNormal = Vector3.Cross(finger, thumbSide).normalized * (isLeft ? -1f : 1f);
        FingerAxis = wrist.InverseTransformDirection(finger).normalized;
        PalmAxis = Vector3.ProjectOnPlane(wrist.InverseTransformDirection(palmNormal), FingerAxis).normalized;
        return palmNormal;
    }

    private void Build(int pose, Vector3 palmNormal)
    {
        for (int i = 0; i < joints.Length; i++)
            joints[i].localRotation = rest[i];
        for (int f = 0; f < fingers.Length; f++)
        {
            Finger finger = fingers[f];
            Vector3 axis = wrist.TransformDirection(finger.bendAxis);
            Vector3 curl = Curls[pose][f];
            for (int j = 1; j < finger.joints.Length && j < 4; j++)
                finger.joints[j].rotation = Quaternion.AngleAxis(curl[j - 1], axis) * finger.joints[j].rotation;
        }

        float skin = 0.012f * Scale;
        Vector3 target;
        switch (pose)
        {
            case Pinch:
                target = index.tip.position + (thumb.joints[1].position - index.tip.position).normalized * skin;
                break;
            case Grab:
                target = Vector3.Lerp(index.joints[2].position, index.joints[3].position, 0.5f) + palmNormal * skin;
                break;
            case Point:
            case GrabOnTrigger:
                target = Vector3.Lerp(middle.joints[2].position, middle.joints[3].position, 0.5f) + palmNormal * skin;
                break;
            case Relaxed:
                target = index.joints[2].position + palmNormal * (2f * skin);
                break;
            default:
                return;
        }
        ReachThumb(target);
    }

    // CCD on the thumb with each joint held within a cone of its rest rotation.
    private void ReachThumb(Vector3 target)
    {
        int count = Mathf.Min(thumb.joints.Length, ThumbLimits.Length);
        int first = Array.IndexOf(joints, thumb.joints[0]);
        for (int iteration = 0; iteration < 24; iteration++)
        {
            for (int j = count - 1; j >= 0; j--)
            {
                Transform joint = thumb.joints[j];
                Vector3 toTip = thumb.tip.position - joint.position;
                Vector3 toTarget = target - joint.position;
                if (toTip.sqrMagnitude < 1e-10f || toTarget.sqrMagnitude < 1e-10f)
                    continue;
                joint.rotation = Quaternion.FromToRotation(toTip, toTarget) * joint.rotation;
                Quaternion change = Quaternion.Inverse(rest[first + j]) * joint.localRotation;
                change.ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f)
                    angle -= 360f;
                if (Mathf.Abs(angle) > ThumbLimits[j] && !float.IsNaN(axis.x))
                    joint.localRotation = rest[first + j] * Quaternion.AngleAxis(Mathf.Sign(angle) * ThumbLimits[j], axis);
            }
            if ((thumb.tip.position - target).sqrMagnitude < 1e-6f * Scale * Scale)
                break;
        }
    }

    // holding is the shape of the control in the hand, or null when the hand is empty.
    public void Drive(bool tracked, float grip, float trigger, Shape? holding, float deltaTime)
    {
        EnsureSetup();
        Tracked = tracked;
        Holding = holding.HasValue;
        Array.Clear(wanted, 0, PoseCount);
        if (!tracked)
            wanted[Relaxed] = 1f;
        else if (holding == Shape.Grab)
        {
            wanted[Grab] = trigger;
            wanted[GrabOnTrigger] = 1f - trigger;
        }
        else if (holding == Shape.Pinch)
            wanted[Pinch] = 1f;
        else if (holding == Shape.Point)
            wanted[Point] = 1f;
        else
        {
            float pinch = trigger * (1f - grip);
            wanted[Grab] = grip;
            wanted[Pinch] = pinch;
            wanted[Point] = 1f - grip - pinch;
        }

        float step = deltaTime / Mathf.Max(poseBlendTime, 0.001f);
        for (int p = 0; p < PoseCount; p++)
            weights[p] = Mathf.MoveTowards(weights[p], wanted[p], step);

        if (pokeVisual != null && pokeVisual.activeSelf == tracked)
            pokeVisual.SetActive(!tracked);
    }

    public void Place(Vector3 position, Quaternion rotation)
    {
        EnsureSetup();
        wrist.SetPositionAndRotation(position, rotation);
        for (int i = 0; i < joints.Length; i++)
        {
            Quaternion q = poses[0][i];
            float total = weights[0];
            for (int p = 1; p < PoseCount; p++)
            {
                if (weights[p] <= 0f)
                    continue;
                total += weights[p];
                q = Quaternion.Slerp(q, poses[p][i], weights[p] / total);
            }
            joints[i].localRotation = q;
        }

        if (pokePoint != null && Tracked)
        {
            Vector3 along = (index.tip.position - index.joints[index.joints.Length - 1].position).normalized;
            pokePoint.SetPositionAndRotation(index.tip.position - along * (pokeInset * Scale), Quaternion.LookRotation(along, rotation * -PalmAxis));
        }
    }

    public void PlaceCuff(Vector3 position, Quaternion rotation)
    {
        if (cuff == null || cuffBend == null)
            return;
        cuff.SetPositionAndRotation(position, rotation);
        cuffBend.SetPositionAndRotation(Vector3.Lerp(position, wrist.position, 0.5f), Quaternion.Slerp(rotation, wrist.rotation, 0.5f));
    }

    // Offset of a wrist-space point from the wrist, in world space, for a wrist rotation.
    public Vector3 Offset(Vector3 local, Quaternion rotation) => rotation * (local * Scale);

    public static Shape ShapeOf(Component control) =>
        control != null && control.TryGetComponent(out CockpitHandHint hint) ? hint.shape : Shape.Grab;

    // Pinch controls measure reach from the fingertips, everything else from the controller.
    public static Vector3 ReachOrigin(IXRInteractor interactor, Component control)
    {
        if (interactor is UnityEngine.Object o && o != null && hands.TryGetValue(interactor, out CockpitHand hand)
            && hand != null && hand.Tracked && ShapeOf(control) == Shape.Pinch)
            return hand.PinchPoint;
        return interactor.transform.position;
    }
}
