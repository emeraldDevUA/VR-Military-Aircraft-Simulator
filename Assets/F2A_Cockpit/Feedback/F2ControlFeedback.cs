using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Shows the player which control a VR hand is about to use. The control glows softly when the hand comes near, brighter
// when it can be used, and flashes white when it is pressed or taken. After half a second a small label says its name.
// It only watches the hands and the controls: nothing in the cockpit is moved or switched by it.
[DisallowMultipleComponent]
[DefaultExecutionOrder(10000)]
public sealed class F2ControlFeedback : MonoBehaviour
{
    [Serializable]
    public class Part
    {
        public string part;
        [Tooltip("First line of the label.")]
        public string title;
        [Tooltip("Second line, one word for each of the positions below.")]
        public string[] words = new string[0];
        [Tooltip("Degrees or metres away from the rest pose.")]
        public float[] positions = new float[0];
        [Tooltip("The part slides along the axis. If this is off, it turns around it.")]
        public bool slides;
        [Tooltip("Between the positions the label shows percent.")]
        public bool percent;
        public Vector3 axis = Vector3.forward;
        [Tooltip("Radius around the axis in metres if the part is round, so that the light around it is round too. 0 for all others.")]
        public float roundRadius;
        public Vector3 restPosition;
        public Quaternion restRotation = Quaternion.identity;
    }

    [Header("Glow")]
    public bool showGlow = true;
    public Color colour = new Color(0.25f, 0.9f, 0.82f);
    public Color pressedColour = Color.white;
    [Range(0f, 1.5f)] public float glowStrength = 1f;

    [Header("Name label")]
    public bool showNames = true;
    [Tooltip("Seconds until the name of a control appears.")]
    public float nameDelay = 0.5f;
    [Tooltip("Height of the capital letters in degrees, as the player sees them.")]
    [Range(0.3f, 1.5f)] public float nameSize = 0.65f;
    [Tooltip("A label goes away after this many seconds in which nothing changes.")]
    public float nameSeconds = 4f;

    [Header("Set by the tool that makes this object")]
    public Material glowMaterial;
    public Material haloMaterial;
    public Material labelMaterial;
    public Part[] parts = new Part[0];

    // Metres from the finger or the hand to a control at which the glow starts.
    private const float FingerNear = 0.06f, PinchNear = 0.07f, FistNear = 0.12f;
    // Glow from "the hand is near" to "pressed or taken".
    private const float FarLevel = 0.12f, NearLevel = 0.45f, ReadyLevel = 0.75f, UsedLevel = 1f;
    private const float RiseSeconds = 0.08f, FallSeconds = 0.25f;
    // A very quick press lasts only a few frames. The white flash takes at least this long, so that it is always seen.
    private const float FlashSeconds = 0.15f;
    private const float HeldGlowSeconds = 1f, HeldNameSeconds = 2f;
    private const float QuietLevel = 0.35f, QuietAfterSeconds = 6f;
    // The displays of the cockpit have sorting order 0. Glow and names come after them.
    private const int GlowOrder = 90, NameOrder = 100;

    private static readonly Dictionary<string, string> KeyFunctions = new Dictionary<string, string>
    {
        { "NextWaypoint", "NEXT" }, { "PreviousWaypoint", "PREVIOUS" },
        { "NextTarget", "NEXT" }, { "PreviousTarget", "PREVIOUS" },
        { "IncreaseMapRange", "RANGE +" }, { "DecreaseMapRange", "RANGE -" },
        { "IncreaseRadarRange", "RANGE +" }, { "DecreaseRadarRange", "RANGE -" },
        { "SwapScreens", "SWAP SCREENS" }, { "ShowAttitude", "ATTITUDE" }, { "ShowSituation", "COMPASS" },
        { "ShowWarfare", "MAP" }, { "ShowRadar", "RADAR" },
        { "CentralEnter", "ENTER" }, { "CentralClear", "CLEAR" },
        { "ActiveWaypoint", "ACTIVE WAYPOINT" }, { "DisplayBrightness", "DISPLAY BRIGHTNESS" }
    };

    private sealed class Control
    {
        public Transform part;
        public Part info;
        public string function;
        public bool isFinger, isPinch;
        public readonly List<XRBaseInteractable> touches = new List<XRBaseInteractable>();
        public readonly List<MeshFilter> meshes = new List<MeshFilter>();
        public Bounds bounds;
        public float haloShare, fill;
    }

    private sealed class Hand
    {
        public XRPokeInteractor finger;
        public XRBaseInteractor grab;
        public bool isLeft;
        public Behaviour glove;
        public Func<bool> isTracked;
        public Control control, named;
        public float since, usedSince, wordSince, nearness;
        public bool isReady, isUsed, wasNamed;
        public string word;
        public F2NameLabel label;
    }

    private sealed class Highlight
    {
        public Control control;
        public float level, target, white, wantedWhite, flashUntil;
        public Material glow, halo;
        public readonly List<MeshRenderer> copies = new List<MeshRenderer>();
        public MeshRenderer box;
    }

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int StrengthId = Shader.PropertyToID("_Strength");
    private static readonly int FillId = Shader.PropertyToID("_Fill");
    private static readonly int HalfSizeId = Shader.PropertyToID("_HalfSize");
    private static readonly int BoxSizeId = Shader.PropertyToID("_BoxSize");
    private static readonly int RoundId = Shader.PropertyToID("_Round");
    private static readonly string[] Percent = new string[101];

    private readonly Dictionary<object, Control> controls = new Dictionary<object, Control>();
    private readonly List<Control> all = new List<Control>();
    private readonly List<Hand> hands = new List<Hand>();
    private readonly List<Highlight> highlights = new List<Highlight>();
    private readonly Dictionary<int, Material[]> materialLists = new Dictionary<int, Material[]>();
    private readonly List<(MonoBehaviour script, FieldInfo field, float value)> oldTints = new List<(MonoBehaviour, FieldInfo, float)>();
    private Func<IXRInteractor, Component, Vector3> reachOrigin;
    private Transform model;
    private Transform head;
    private Mesh cube;
    private bool tintsAreOff;
    private float nextLook;
    private float now;

    /// <summary>Name labels on or off, for example from a button of a settings menu.</summary>
    public void ShowNames(bool on) => showNames = on;

    /// <summary>Glow on or off. While it is off, the old highlight of the keys comes back.</summary>
    public void ShowGlow(bool on) => showGlow = on;

    /// <summary>Looks for the controls and the hands again. Call it after a script has added VR controls while the game runs.</summary>
    public void Refresh()
    {
        if (model == null)
            return; // Start does it
        SwitchOldTints(true);
        oldTints.Clear();
        foreach (Hand hand in hands)
            hand.label?.Destroy();
        hands.Clear();
        controls.Clear();
        all.Clear();
        FindControls();
        FindHands();
    }

    private void Start()
    {
        model = transform.parent != null ? transform.parent : transform;
        cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        FindControls();
        FindHands();
    }

    private void OnDisable()
    {
        SwitchOldTints(true);
        foreach (Highlight highlight in highlights)
        {
            highlight.level = 0f;
            Draw(highlight);
        }
        foreach (Hand hand in hands)
        {
            hand.control = null;
            hand.label?.Hide();
        }
    }

    private void OnDestroy()
    {
        foreach (Highlight highlight in highlights)
        {
            foreach (MeshRenderer copy in highlight.copies)
            {
                if (copy != null)
                    Destroy(copy.gameObject);
            }
            if (highlight.box != null)
                Destroy(highlight.box.gameObject);
            Destroy(highlight.glow);
            Destroy(highlight.halo);
        }
        foreach (Hand hand in hands)
            hand.label?.Destroy();
    }

    private void LateUpdate()
    {
        float step = Time.timeScale > 0f ? Time.deltaTime : Time.unscaledDeltaTime;
        now += step;
        ForgetLostHands();
        if (hands.Count == 0 && now >= nextLook)
        {
            nextLook = now + 2f;
            FindHands();
        }

        bool anyTracked = false;
        foreach (Highlight highlight in highlights)
        {
            highlight.target = 0f;
            highlight.wantedWhite = 0f;
        }
        foreach (Hand hand in hands)
        {
            bool isTracked = IsTracked(hand);
            anyTracked |= isTracked;
            Look(hand, isTracked);
            if (hand.control != null && showGlow)
                Glow(hand);
        }
        SwitchOldTints(!(showGlow && anyTracked));

        foreach (Highlight highlight in highlights)
        {
            if (showGlow && now < highlight.flashUntil)
            {
                highlight.target = UsedLevel;
                highlight.wantedWhite = 1f;
            }
            if (highlight.level == 0f && highlight.target == 0f)
                continue;
            highlight.level = Mathf.MoveTowards(highlight.level, highlight.target, step / (highlight.target > highlight.level ? RiseSeconds : FallSeconds));
            highlight.white = Mathf.MoveTowards(highlight.white, highlight.wantedWhite, step / (highlight.wantedWhite > highlight.white ? RiseSeconds : FallSeconds));
            Draw(highlight);
        }

        if (head == null || !head.gameObject.activeInHierarchy)
            head = Camera.main != null ? Camera.main.transform : null;
        for (int i = 0; i < hands.Count; i++)
            Name(hands[i], step, IsNamedBefore(i));
    }

    // A script may have removed the hands, for example to put in another player. Then the new ones are looked for.
    private void ForgetLostHands()
    {
        for (int i = hands.Count - 1; i >= 0; i--)
        {
            if (hands[i].finger != null || hands[i].grab != null)
                continue;
            hands[i].label?.Destroy();
            hands.RemoveAt(i);
        }
    }

    // The glove knows whether its controller is seen, but only as long as the glove itself is switched on.
    private static bool IsTracked(Hand hand)
    {
        if (hand.glove != null && hand.glove.isActiveAndEnabled)
            return hand.isTracked();
        return (hand.grab != null ? hand.grab : hand.finger).gameObject.activeInHierarchy;
    }

    // Both hands at the same control: one label is enough.
    private bool IsNamedBefore(int index)
    {
        for (int i = 0; i < index; i++)
        {
            if (hands[i].control != null && hands[i].control == hands[index].control)
                return true;
        }
        return false;
    }

    // Finds the one control that this hand is about to use, is touching or is holding.
    private void Look(Hand hand, bool isTracked)
    {
        Control found = null;
        bool isUsed = false, isReady = false;
        if (isTracked)
        {
            found = Used(hand);
            isUsed = found != null;
            if (!isUsed)
            {
                found = Nearest(hand, true);
                isReady = found != null;
                if (!isReady)
                    found = Nearest(hand, false);
            }
        }

        if (found != hand.control)
        {
            hand.control = found;
            hand.since = now;
            hand.isUsed = false;
            hand.isReady = false;
            hand.word = found != null ? Word(found) : null;
            hand.wordSince = now;
        }
        if (isUsed && !hand.isUsed)
            hand.usedSince = now;
        if (isUsed != hand.isUsed || isReady && !hand.isReady)
            hand.wordSince = now;
        hand.isUsed = isUsed;
        hand.isReady = isReady;
        if (found == null)
            return;
        string word = Word(found);
        if (!ReferenceEquals(word, hand.word))
        {
            hand.word = word;
            hand.wordSince = now;
        }
    }

    private Control Used(Hand hand)
    {
        Control found = Selected(hand.grab);
        return found ?? Selected(hand.finger);
    }

    private Control Selected(XRBaseInteractor interactor)
    {
        if (interactor == null)
            return null;
        List<IXRSelectInteractable> selected = interactor.interactablesSelected;
        for (int i = 0; i < selected.Count; i++)
        {
            if (controls.TryGetValue(selected[i], out Control control))
                return control;
        }
        return null;
    }

    private Control Nearest(Hand hand, bool onlyReady)
    {
        bool canPoint = hand.finger != null && hand.finger.isActiveAndEnabled && hand.finger.allowHover;
        bool canGrab = hand.grab != null && hand.grab.isActiveAndEnabled;
        Vector3 tip = canPoint ? hand.finger.attachTransform.position : Vector3.zero;
        float scale = model.lossyScale.x;
        Control best = null;
        float bestShare = 1f;
        foreach (Control control in all)
        {
            if (control.isFinger ? !canPoint : !canGrab)
                continue;
            float near = (control.isFinger ? FingerNear : control.isPinch ? PinchNear : FistNear) * scale;
            for (int i = 0; i < control.touches.Count; i++)
            {
                XRBaseInteractable touch = control.touches[i];
                if (touch == null || !touch.isActiveAndEnabled)
                    continue;
                XRBaseInteractor interactor = control.isFinger ? hand.finger : hand.grab;
                if (onlyReady && !IsHovering(interactor, touch))
                    continue;
                Vector3 from = control.isFinger ? tip : reachOrigin != null ? reachOrigin(interactor, touch) : interactor.transform.position;
                float share = Distance(touch, from, onlyReady ? float.PositiveInfinity : near) / near;
                // The control that glows already keeps the glow until another one is clearly nearer.
                if (control == hand.control)
                    share -= control.isFinger ? 0.03f : 0.08f;
                if (share >= bestShare && (!onlyReady || best != null))
                    continue;
                best = control;
                bestShare = share;
            }
        }
        if (best != null)
            hand.nearness = 1f - Mathf.Clamp01(bestShare);
        return best;
    }

    private static bool IsHovering(XRBaseInteractor interactor, XRBaseInteractable touch)
    {
        List<IXRHoverInteractor> hovering = touch.interactorsHovering;
        for (int i = 0; i < hovering.Count; i++)
        {
            if (ReferenceEquals(hovering[i], interactor))
                return true;
        }
        return false;
    }

    private static float Distance(XRBaseInteractable touch, Vector3 from, float limit)
    {
        float nearest = float.PositiveInfinity;
        foreach (Collider collider in touch.colliders)
        {
            if (collider == null || !collider.enabled)
                continue;
            if (collider.bounds.SqrDistance(from) > limit * limit)
                continue;
            // Unity gives the nearest point only for simple and convex shapes. For others the box around them has to do.
            Vector3 point = collider is MeshCollider { convex: false } ? collider.bounds.ClosestPoint(from) : collider.ClosestPoint(from);
            nearest = Mathf.Min(nearest, Vector3.Distance(point, from));
        }
        return nearest;
    }

    private void Glow(Hand hand)
    {
        Control control = hand.control;
        float level;
        if (hand.isUsed)
        {
            // The flash says "you have it". After that a glowing stick or throttle would only disturb the flight.
            level = !control.isFinger && now - hand.usedSince > HeldGlowSeconds ? 0f : UsedLevel;
        }
        else if (hand.isReady)
            level = ReadyLevel;
        else
            level = Mathf.Lerp(FarLevel, NearLevel, hand.nearness);
        if (!hand.isUsed && now - Mathf.Max(hand.since, hand.wordSince) > QuietAfterSeconds)
            level *= QuietLevel;
        Highlight highlight = HighlightOf(control);
        highlight.target = Mathf.Max(highlight.target, level);
        // White goes out together with the light. Otherwise it would flash again when the hand lets go.
        if (hand.isUsed && level > 0f)
            highlight.wantedWhite = 1f;
        if (hand.isUsed && hand.usedSince == now)
            highlight.flashUntil = now + FlashSeconds;
    }

    private Highlight HighlightOf(Control control)
    {
        Highlight free = null;
        foreach (Highlight highlight in highlights)
        {
            if (highlight.control == control)
                return highlight;
            if (highlight.level == 0f && highlight.target == 0f)
                free = highlight;
        }
        if (free == null)
        {
            free = new Highlight { glow = new Material(glowMaterial), halo = new Material(haloMaterial) };
            highlights.Add(free);
        }
        Cover(free, control);
        return free;
    }

    // The glow is a second, transparent copy of the part just in front of it. The part keeps its own material.
    private void Cover(Highlight highlight, Control control)
    {
        highlight.control = control;
        highlight.level = 0f;
        highlight.white = 0f;
        highlight.flashUntil = 0f;
        highlight.glow.SetFloat(FillId, control.fill);
        int used = 0;
        foreach (MeshFilter mesh in control.meshes)
        {
            if (mesh == null || mesh.sharedMesh == null)
                continue;
            if (used == highlight.copies.Count)
                highlight.copies.Add(NewRenderer("Glow"));
            if (highlight.copies[used] == null)
                highlight.copies[used] = NewRenderer("Glow");
            MeshRenderer copy = highlight.copies[used++];
            copy.transform.SetParent(mesh.transform, false);
            copy.gameObject.layer = mesh.gameObject.layer;
            copy.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            copy.sharedMaterials = Same(highlight.glow, mesh.sharedMesh.subMeshCount);
        }
        for (int i = used; i < highlight.copies.Count; i++)
        {
            if (highlight.copies[i] != null)
                highlight.copies[i].transform.SetParent(transform, false);
        }
        for (int i = 0; i < highlight.copies.Count; i++)
        {
            if (highlight.copies[i] != null)
                highlight.copies[i].gameObject.SetActive(i < used);
        }

        if (highlight.box == null)
        {
            highlight.box = NewRenderer("Halo");
            highlight.box.GetComponent<MeshFilter>().sharedMesh = cube;
            highlight.box.sharedMaterial = highlight.halo;
        }
        Vector3 size = control.bounds.size + Vector3.one * 0.036f;
        highlight.box.transform.SetParent(control.part, false);
        highlight.box.transform.localPosition = control.bounds.center;
        highlight.box.transform.localScale = size;
        highlight.box.gameObject.layer = control.part.gameObject.layer;
        highlight.halo.SetVector(BoxSizeId, size);
        highlight.halo.SetVector(HalfSizeId, control.bounds.extents);
        Vector4 round = control.info != null ? control.info.axis : Vector3.forward;
        round.w = control.info != null ? control.info.roundRadius : 0f;
        highlight.halo.SetVector(RoundId, round);
    }

    private Material[] Same(Material material, int count)
    {
        // One list per material and number of sub-meshes, so that nothing new is made while the hands move.
        int key = material.GetInstanceID() * 16 + Mathf.Min(count, 15);
        if (!materialLists.TryGetValue(key, out Material[] list))
        {
            list = new Material[Mathf.Max(count, 1)];
            for (int i = 0; i < list.Length; i++)
                list[i] = material;
            materialLists.Add(key, list);
        }
        return list;
    }

    private MeshRenderer NewRenderer(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>();
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        renderer.allowOcclusionWhenDynamic = false;
        renderer.sortingOrder = name == "Name" ? NameOrder : GlowOrder;
        return renderer;
    }

    private void Draw(Highlight highlight)
    {
        float strength = highlight.level * glowStrength;
        bool isOn = strength > 0.001f;
        Color shown = Color.Lerp(colour, pressedColour, highlight.white);
        if (isOn)
        {
            highlight.glow.SetColor(ColorId, shown);
            highlight.glow.SetFloat(StrengthId, strength);
            highlight.halo.SetColor(ColorId, shown);
            highlight.halo.SetFloat(StrengthId, strength * highlight.control.haloShare);
        }
        foreach (MeshRenderer copy in highlight.copies)
        {
            if (copy != null && copy.enabled != isOn)
                copy.enabled = isOn;
        }
        if (highlight.box != null)
            highlight.box.enabled = isOn && highlight.control.haloShare > 0f;
    }

    private void Name(Hand hand, float step, bool isNamedBefore)
    {
        Control control = hand.control;
        bool wanted = showNames && head != null && control != null && control.info != null && !isNamedBefore;
        if (wanted)
        {
            float lastChange = Mathf.Max(hand.since, hand.wordSince);
            bool isHeld = hand.isUsed && !control.isFinger;
            wanted = now - hand.since >= (hand.wasNamed ? Mathf.Min(0.12f, nameDelay) : nameDelay)
                && now - lastChange <= (isHeld ? HeldNameSeconds : nameSeconds)
                && !(isHeld && control.info.percent && now - hand.usedSince > nameSeconds);
        }
        if (hand.label == null)
        {
            if (!wanted)
                return;
            hand.label = new F2NameLabel(NewRenderer("Name"), new Material(labelMaterial));
        }
        // Someone who goes along a row of keys gets the next name at once.
        if (wanted)
            hand.wasNamed = true;
        else if (hand.label.Alpha == 0f)
            hand.wasNamed = false;
        if (wanted)
            hand.label.Write(control.info.title, hand.word ?? control.function, colour);
        hand.label.Fade(wanted, step);
        if (wanted)
            hand.named = control;
        if (hand.label.Alpha > 0f && head != null && hand.named.part != null)
        {
            Transform fist = (hand.grab != null ? hand.grab : hand.finger).transform;
            hand.label.Place(hand.named.part, hand.named.bounds, head.position, model, nameSize, fist.position, hand.isLeft, wanted, step);
        }
    }

    // The word for the position in which the part stands now.
    private static string Word(Control control)
    {
        Part info = control.info;
        if (info == null || info.positions == null || info.positions.Length == 0)
            return null;
        float value;
        if (info.slides)
            value = Vector3.Dot(control.part.localPosition - info.restPosition, info.restRotation * info.axis);
        else
        {
            Quaternion turned = Quaternion.Inverse(info.restRotation) * control.part.localRotation;
            value = 2f * Mathf.Rad2Deg * Mathf.Atan2(turned.x * info.axis.x + turned.y * info.axis.y + turned.z * info.axis.z, turned.w);
        }

        float low = Mathf.Min(info.positions), high = Mathf.Max(info.positions);
        if (!info.slides)
        {
            // An angle comes back between -180 and 180 degrees. A knob with 300 degrees of travel goes past that.
            float middle = (low + high) * 0.5f;
            value = middle + Mathf.DeltaAngle(middle, value);
        }
        int nearest = 0;
        for (int i = 1; i < info.positions.Length; i++)
        {
            if (Mathf.Abs(info.positions[i] - value) < Mathf.Abs(info.positions[nearest] - value))
                nearest = i;
        }
        float distance = Mathf.Abs(info.positions[nearest] - value);
        if (info.percent)
        {
            if (distance < 1.5f && info.words.Length > 0)
                return info.words[nearest];
            // The first position is the lower end: OFF of a lamp, IDLE of the throttle.
            float share = Mathf.InverseLerp(info.positions[0], info.positions[info.positions.Length - 1], value);
            int percent = Mathf.RoundToInt(share * 100f);
            return percent == 0 && info.words.Length == 0 ? "OFF" : Percent[percent] ??= percent + " %";
        }
        if (info.words.Length == 0)
            return null;
        float tolerance = info.slides ? Mathf.Max((high - low) * 0.3f, 0.0004f) : Mathf.Clamp((high - low) * 0.35f, 4f, 12f);
        return distance <= tolerance ? info.words[nearest] : null;
    }

    private void FindControls()
    {
        var names = new Dictionary<string, Part>();
        foreach (Part part in parts)
            names[part.part] = part;
        var byName = new Dictionary<string, Transform>();
        foreach (Transform child in model.GetComponentsInChildren<Transform>(true))
            byName.TryAdd(child.name, child);

        // A switch that is worked with the finger has separate touch areas for its two positions.
        var switchOf = new Dictionary<object, Transform>();
        MonoBehaviour[] scripts = model.GetComponentsInChildren<MonoBehaviour>(true);
        foreach (MonoBehaviour script in scripts)
        {
            if (script == null)
                continue;
            foreach (string field in new[] { "touchWhenOff", "touchWhenOn" })
            {
                if (Read(script, field) is XRBaseInteractable touch && touch != null)
                    switchOf[touch] = script.transform;
            }
            // The project's own highlight. It is switched off as long as a VR hand is there, because this one replaces it.
            if (script.GetType().Name is "CockpitMfdButton" or "CockpitRotaryControl" && Field(script, "tintStrength") is FieldInfo tint && tint.FieldType == typeof(float))
                oldTints.Add((script, tint, (float)tint.GetValue(script)));
        }

        Type handType = Find("CockpitHand");
        MethodInfo shapeOf = handType?.GetMethod("ShapeOf", BindingFlags.Public | BindingFlags.Static);
        MethodInfo origin = handType?.GetMethod("ReachOrigin", BindingFlags.Public | BindingFlags.Static);
        if (origin != null)
            reachOrigin = (Func<IXRInteractor, Component, Vector3>)Delegate.CreateDelegate(typeof(Func<IXRInteractor, Component, Vector3>), origin, false);

        var byPart = new Dictionary<Transform, Control>();
        foreach (XRBaseInteractable touch in model.GetComponentsInChildren<XRBaseInteractable>(true))
        {
            Transform part = PartOf(touch, switchOf, byName);
            if (!byPart.TryGetValue(part, out Control control))
            {
                control = new Control { part = part, isFinger = touch is XRSimpleInteractable };
                names.TryGetValue(part.name, out control.info);
                control.isPinch = shapeOf != null && shapeOf.Invoke(null, new object[] { touch }).ToString() == "Pinch";
                control.function = FunctionOf(touch, control.info);
                Measure(control);
                byPart.Add(part, control);
                all.Add(control);
            }
            control.touches.Add(touch);
            controls[touch] = control;
        }
    }

    private static Transform PartOf(XRBaseInteractable touch, Dictionary<object, Transform> switchOf, Dictionary<string, Transform> byName)
    {
        if (switchOf.TryGetValue(touch, out Transform lever))
            return lever;
        foreach (string ending in new[] { "_Hit", "_Grab" })
        {
            if (touch.name.EndsWith(ending) && byName.TryGetValue(touch.name.Substring(0, touch.name.Length - ending.Length), out Transform part))
                return part;
        }
        foreach (MonoBehaviour script in touch.GetComponents<MonoBehaviour>())
        {
            foreach (string field in new[] { "button", "knob", "handle", "stick" })
            {
                if (Read(script, field) is Component target && target != null)
                    return target.transform;
            }
        }
        return touch.transform;
    }

    // What a key or a knob does in this project, if that is not the same as its name.
    private static string FunctionOf(XRBaseInteractable touch, Part info)
    {
        foreach (MonoBehaviour script in touch.GetComponents<MonoBehaviour>())
        {
            object target = Read(script, "button") ?? Read(script, "rotary");
            object action = target != null ? Read(target, "action") : null;
            if (action is UnityEngine.Object lost && lost == null)
                continue;
            object kind = action != null ? Read(action, "actionKind") ?? Read(action, "function") : null;
            if (kind == null)
                continue;
            string name = kind.ToString();
            if (name.StartsWith("CentralDigit"))
            {
                string digit = name.Substring("CentralDigit".Length);
                return info != null && info.title.Contains(" " + digit) ? null : "DIGIT " + digit;
            }
            if (KeyFunctions.TryGetValue(name, out string words))
                return words;
        }
        return null;
    }

    private static void Measure(Control control)
    {
        bool isFirst = true;
        Matrix4x4 toPart = control.part.worldToLocalMatrix;
        foreach (MeshRenderer renderer in control.part.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (!renderer.enabled || !renderer.TryGetComponent(out MeshFilter mesh) || mesh.sharedMesh == null)
                continue;
            control.meshes.Add(mesh);
            Matrix4x4 matrix = toPart * mesh.transform.localToWorldMatrix;
            Bounds bounds = mesh.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                Vector3 point = matrix.MultiplyPoint3x4(corner);
                if (isFirst)
                    control.bounds = new Bounds(point, Vector3.zero);
                else
                    control.bounds.Encapsulate(point);
                isFirst = false;
            }
        }
        // A small key disappears under the finger, so the panel around it lights up too. A throttle does not need that.
        Vector3 half = control.bounds.extents;
        float longest = Mathf.Max(half.x, half.y, half.z);
        control.haloShare = Mathf.InverseLerp(0.06f, 0.03f, longest);
        // A large part that is filled with light looks painted. Its bright rim is enough.
        control.fill = Mathf.Lerp(1f, 0.25f, Mathf.InverseLerp(0.015f, 0.045f, longest));
    }

    private void FindHands()
    {
        Type handType = Find("CockpitHand");
        PropertyInfo tracked = handType?.GetProperty("Tracked");
        UnityEngine.Object[] gloves = handType != null ? FindObjectsByType(handType, FindObjectsInactive.Include, FindObjectsSortMode.None) : new UnityEngine.Object[0];
        foreach (InteractorHandedness side in new[] { InteractorHandedness.Left, InteractorHandedness.Right })
        {
            var hand = new Hand { isLeft = side == InteractorHandedness.Left };
            foreach (XRBaseInteractor interactor in FindObjectsByType<XRBaseInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (interactor.handedness != side)
                    continue;
                if (interactor is XRPokeInteractor poke)
                    hand.finger = poke;
                else if (interactor is NearFarInteractor or XRDirectInteractor && hand.grab == null)
                    hand.grab = interactor;
            }
            if (hand.finger == null && hand.grab == null)
                continue;
            foreach (UnityEngine.Object glove in gloves)
            {
                if (Read(glove, "isLeft") is bool isLeft && isLeft == hand.isLeft && tracked != null)
                {
                    hand.glove = glove as Behaviour;
                    hand.isTracked = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), glove, tracked.GetGetMethod());
                    if (Read(glove, "grabber") is XRBaseInteractor grabber && grabber != null)
                        hand.grab = grabber;
                }
            }
            hands.Add(hand);
        }
    }

    private void SwitchOldTints(bool on)
    {
        if (tintsAreOff != on)
            return;
        tintsAreOff = !on;
        foreach (var (script, field, value) in oldTints)
        {
            if (script != null)
                field.SetValue(script, on ? value : 0f);
        }
    }

    // The scripts of the project are found by name, so that this file also compiles where they are missing or have changed.
    private static Type Find(string type)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.GetType(type) is Type found)
                return found;
        }
        return null;
    }

    private static FieldInfo Field(object target, string field)
    {
        for (Type type = target.GetType(); type != null; type = type.BaseType)
        {
            FieldInfo found = type.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (found != null)
                return found;
        }
        return null;
    }

    private static object Read(object target, string field) => target != null ? Field(target, field)?.GetValue(target) : null;
}
