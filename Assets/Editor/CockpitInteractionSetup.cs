using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public static partial class CockpitInteractionSetup
{
    private const string FeelPath = "Assets/Settings/Cockpit/CockpitButtonFeel.asset";
    private const string PressClipPath = "Assets/SourceFiles/SoundFX/Cockpit/click_001.ogg";
    private const string ReleaseClipPath = "Assets/SourceFiles/SoundFX/Cockpit/click_004.ogg";
    private const string LayerSettingsPath = "Assets/XRI/Settings/Resources/InteractionLayerSettings.asset";
    private const string CockpitLayerName = "Cockpit";
    private const int CockpitLayerIndex = 1;
    private const string HitSuffix = "_Hit";
    private const float MinNeighbourGap = 0.001f;
    private const string HandleFeelPath = "Assets/Settings/Cockpit/CockpitPullHandleFeel.asset";
    private const string ShaftMaterialPath = "Assets/Settings/Cockpit/EjectionHandleShaft.mat";
    private const string HandleNodeName = "Control_Stick";
    private const string HandleAxisName = "Ejection_Handle_Axis";
    private const string HandleGrabName = "Ejection_Handle_Grab";
    private const string HandleShaftName = "Ejection_Handle_Shaft";
    private const float HandleLean = 10f;
    private const float ShaftDiameter = 0.008f;
    private const float ShaftOverlap = 0.015f;
    private const float PostBottomAboveHandleBottom = 0.034f;
    private const string GrabLayerName = "CockpitGrab";
    private const int GrabLayerIndex = 2;
    private const float GrabPadding = 0.01f;
    private const string LeverFeelPath = "Assets/Settings/Cockpit/CockpitLeverFeel.asset";
    private const string LeverUpClipPath = "Assets/SourceFiles/SoundFX/Cockpit/switch_002.ogg";
    private const string LeverDownClipPath = "Assets/SourceFiles/SoundFX/Cockpit/switch_003.ogg";
    private const string GearHandleName = "Landing_Gear_Handle";
    private const string GearDownName = "F-2-landingOn";
    private const string GearLightName = "F-2-landingOnLight";
    private const string GearUpName = "F-2-landingOff";
    private const float GearHandleTravel = 40f;
    private static readonly Vector3 GearHandleAxis = new Vector3(0.018f, -0.022f, 1f);
    private static readonly Vector3 GearHandleKnob = new Vector3(0.0285f, 0.0563f, 0.0005f);
    private const string SafetyLeverName = "Ejection_Safety_Lever";
    private const float SafetyLeverTravel = 125f;
    private static readonly Vector3 SafetyLeverKnob = new Vector3(-0.0243f, 0.0879f, 0f);

    [MenuItem("Tools/Flight Sim/Set Up Cockpit Interactions")]
    public static void SetUpOpenScene()
    {
        int count = SetUp(out _);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log($"Cockpit interactions set up on {count} buttons");
    }

    public static int SetUp(out bool partsSplit)
    {
        EnsureLayer(CockpitLayerIndex, CockpitLayerName);
        EnsureLayer(GrabLayerIndex, GrabLayerName);
        CockpitButtonFeel feel = GetOrCreateFeel();
        InteractionLayerMask cockpitMask = 1 << CockpitLayerIndex;

        foreach (XRPokeInteractor poker in Object.FindObjectsByType<XRPokeInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            poker.interactionLayers = poker.interactionLayers.value | cockpitMask.value;
            poker.physicsTriggerInteraction = QueryTriggerInteraction.Collide;
            PrefabUtility.RecordPrefabInstancePropertyModifications(poker);
        }

        Vector3? eye = FindEye();
        if (eye == null)
            Debug.LogWarning("No XR Origin or main camera found, press directions may face the wrong way");

        var shapes = new List<KeyShape>();
        foreach (CockpitMfdButton button in Object.FindObjectsByType<CockpitMfdButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (TryMeasure(button, eye ?? button.transform.position - button.transform.forward, out KeyShape shape))
                shapes.Add(shape);
        }

        foreach (KeyShape shape in shapes)
            Apply(shape, PaddingFor(shape, shapes, feel.edgePadding), feel, cockpitMask);

        partsSplit = SetUpEjectionHandle();
        return shapes.Count;
    }

    private struct KeyShape
    {
        public CockpitMfdButton button;
        public Vector3 face;
        public Vector3 inward;
        public Quaternion rotation;
        public float width;
        public float height;
    }

    private static bool TryMeasure(CockpitMfdButton button, Vector3 eye, out KeyShape shape)
    {
        shape = default;
        Transform node = button.transform;
        if (node.parent == null)
            return false;

        Bounds local;
        if (node.TryGetComponent(out Renderer renderer))
            local = renderer.localBounds;
        else if (node.TryGetComponent(out BoxCollider collider))
            local = new Bounds(collider.center, collider.size);
        else
        {
            Debug.LogWarning($"{node.name} has no renderer or BoxCollider, skipped", node);
            return false;
        }

        Vector3[] axes = { node.right, node.up, node.forward };
        Vector3 lossy = node.lossyScale;
        float[] sizes = { Mathf.Abs(local.size.x * lossy.x), Mathf.Abs(local.size.y * lossy.y), Mathf.Abs(local.size.z * lossy.z) };
        int pressAxis = 0;
        for (int i = 1; i < 3; i++)
            if (sizes[i] < sizes[pressAxis])
                pressAxis = i;
        int upAxis = (pressAxis + 2) % 3;
        int sideAxis = (pressAxis + 1) % 3;

        Vector3 center = node.TransformPoint(local.center);
        Vector3 inward = axes[pressAxis] * (Vector3.Dot(axes[pressAxis], center - eye) >= 0f ? 1f : -1f);
        Quaternion rotation = Quaternion.LookRotation(inward, axes[upAxis]);
        bool sideIsRight = Mathf.Abs(Vector3.Dot(rotation * Vector3.right, axes[sideAxis])) > 0.5f;

        shape = new KeyShape
        {
            button = button,
            face = center - inward * (sizes[pressAxis] * 0.5f),
            inward = inward,
            rotation = rotation,
            width = sideIsRight ? sizes[sideAxis] : sizes[upAxis],
            height = sideIsRight ? sizes[upAxis] : sizes[sideAxis],
        };
        return true;
    }

    private static float PaddingFor(KeyShape key, List<KeyShape> all, float wanted)
    {
        float padding = wanted;
        Quaternion toLocal = Quaternion.Inverse(key.rotation);
        foreach (KeyShape other in all)
        {
            if (other.button == key.button || Vector3.Angle(other.inward, key.inward) > 10f)
                continue;
            Vector3 offset = toLocal * (other.face - key.face);
            if (Mathf.Abs(offset.z) > 0.005f || offset.magnitude > 0.05f)
                continue;
            float gapX = Mathf.Abs(offset.x) - (key.width + other.width) * 0.5f;
            float gapY = Mathf.Abs(offset.y) - (key.height + other.height) * 0.5f;
            float gap = Mathf.Max(gapX, gapY);
            padding = Mathf.Min(padding, Mathf.Max(0f, (gap - MinNeighbourGap) * 0.5f));
        }
        return padding;
    }

    private static void Apply(KeyShape key, float padding, CockpitButtonFeel feel, InteractionLayerMask cockpitMask)
    {
        Transform node = key.button.transform;
        string hitName = node.name + HitSuffix;
        Transform hit = node.parent.Find(hitName);
        if (hit == null)
        {
            hit = new GameObject(hitName).transform;
            hit.SetParent(node.parent, false);
        }
        hit.SetPositionAndRotation(key.face + key.inward * feel.travel, key.rotation);
        Vector3 parentScale = node.parent.lossyScale;
        hit.localScale = new Vector3(1f / parentScale.x, 1f / parentScale.y, 1f / parentScale.z);

        MakeTouchable<XRSimpleInteractable>(hit.gameObject, new Vector3(key.width + padding * 2f, key.height + padding * 2f, (feel.travel + feel.hoverDepth) * 2f), cockpitMask);

        CockpitXRButton xrButton = GetOrAdd<CockpitXRButton>(hit.gameObject);
        xrButton.button = key.button;
        xrButton.feel = feel;

        CockpitButtonFeedback feedback = GetOrAdd<CockpitButtonFeedback>(hit.gameObject);
        feedback.cap = node;
        feedback.localPressDirection = node.parent.InverseTransformVector(key.inward);

        EditorUtility.SetDirty(hit.gameObject);
    }

    private static T GetOrAdd<T>(GameObject go) where T : Component
    {
        T component = go.GetComponent<T>();
        return component != null ? component : go.AddComponent<T>();
    }

    private static Vector3? FindEye()
    {
        XROrigin origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
        if (origin != null && origin.Camera != null)
            return origin.Camera.transform.position;
        return Camera.main != null ? Camera.main.transform.position : null;
    }

    private static void EnsureLayer(int index, string layerName)
    {
        var settings = AssetDatabase.LoadMainAssetAtPath(LayerSettingsPath);
        if (settings == null)
        {
            Debug.LogWarning($"{LayerSettingsPath} not found, interaction layer {index} left unnamed");
            return;
        }
        var so = new SerializedObject(settings);
        SerializedProperty entry = so.FindProperty("m_LayerNames").GetArrayElementAtIndex(index);
        if (entry.stringValue == layerName)
            return;
        if (!string.IsNullOrEmpty(entry.stringValue))
            Debug.LogWarning($"Interaction layer {index} was '{entry.stringValue}', renamed to {layerName}");
        entry.stringValue = layerName;
        so.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
    }

    private static bool SetUpEjectionHandle()
    {
        Transform handle = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == HandleNodeName);
        if (handle == null || handle.parent == null || !handle.TryGetComponent(out Renderer renderer))
        {
            Debug.LogWarning($"{HandleNodeName} with a renderer not found, ejection handle not set up");
            return false;
        }

        Transform model = handle.parent;
        bool partsSplit = CockpitMeshSplitter.SplitParts(model);

        InteractionLayerMask grabMask = 1 << GrabLayerIndex;
        foreach (NearFarInteractor grabber in Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            grabber.interactionLayers = grabber.interactionLayers.value | grabMask.value;
            PrefabUtility.RecordPrefabInstancePropertyModifications(grabber);
        }

        XROrigin origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
        Vector3 forward = Vector3.ProjectOnPlane(origin != null ? origin.transform.forward : -model.right, model.up).normalized;
        Vector3 right = Vector3.Cross(model.up, forward);
        Vector3 pull = Quaternion.AngleAxis(-HandleLean, right) * model.up;
        CockpitPullHandleFeel feel = GetOrCreateAsset<CockpitPullHandleFeel>(HandleFeelPath);

        Transform axis = GetOrCreateChild(model, HandleAxisName);
        axis.SetPositionAndRotation(renderer.bounds.center, Quaternion.LookRotation(Vector3.Cross(right, pull), pull));

        Transform grab = GetOrCreateChild(handle, HandleGrabName);
        Bounds local = renderer.localBounds;
        Vector3 lossy = handle.lossyScale;
        BoxCollider box = GetOrAdd<BoxCollider>(grab.gameObject);
        box.isTrigger = false;
        box.center = local.center;
        box.size = local.size + new Vector3(GrabPadding * 2f / Mathf.Abs(lossy.x), GrabPadding * 2f / Mathf.Abs(lossy.y), GrabPadding * 2f / Mathf.Abs(lossy.z));

        CockpitPullHandle control = GetOrAdd<CockpitPullHandle>(grab.gameObject);
        control.requireSafetyLever = true;
        control.handle = handle;
        control.axis = axis;
        control.feel = feel;
        control.interactionLayers = grabMask;
        control.selectMode = InteractableSelectMode.Multiple;

        SetUpShaft(handle, renderer.bounds, pull, feel.travel);
        SetUpGearHandle(model, grabMask);
        control.safetyLever = SetUpSafetyLever(model, grabMask);
        SetUpControls(model, grabMask);
        EditorUtility.SetDirty(grab.gameObject);
        Debug.Log($"Ejection handle set up, pull direction {pull:F3}, travel {feel.travel * 1000f:F0} mm");
        return partsSplit;
    }

    private static void SetUpGearHandle(Transform model, InteractionLayerMask grabMask)
    {
        CockpitLever lever = SetUpLever(model, GearHandleName, GearHandleAxis, GearHandleKnob, GearHandleTravel, true, grabMask, out bool isNew);
        if (lever == null || !isNew)
            return;
        ShowWhen(lever, model.Find(GearDownName), true);
        ShowWhen(lever, model.Find(GearLightName), true);
        ShowWhen(lever, model.Find(GearUpName), false);
    }

    private static CockpitLever SetUpSafetyLever(Transform model, InteractionLayerMask grabMask)
    {
        CockpitLever lever = SetUpLever(model, SafetyLeverName, Vector3.forward, SafetyLeverKnob, SafetyLeverTravel, false, grabMask, out _);
        if (lever == null)
        {
            Debug.LogWarning("The ejection handle will stay locked without its safety lever");
            return null;
        }
        lever.mustReachDown = true;
        return lever;
    }

    private static CockpitLever SetUpLever(Transform model, string name, Vector3 axis, Vector3 knob, float travel, bool startDown, InteractionLayerMask grabMask, out bool isNew)
    {
        isNew = false;
        Transform handle = model.Find(name);
        if (handle == null || !handle.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
        {
            Debug.LogWarning($"{name} not found, lever not set up");
            return null;
        }

        Bounds local = filter.sharedMesh.bounds;
        BoxCollider box = GetOrAdd<BoxCollider>(handle.gameObject);
        box.isTrigger = false;
        box.center = local.center;
        box.size = local.size + Vector3.one * (GrabPadding * 2f);

        isNew = !handle.TryGetComponent(out CockpitLever lever);
        if (isNew)
        {
            lever = handle.gameObject.AddComponent<CockpitLever>();
            lever.startDown = startDown;
        }
        lever.feel = GetOrCreateLeverFeel();
        lever.localAxis = axis.normalized;
        lever.localKnob = knob;
        lever.upAngle = 0f;
        lever.downAngle = -travel;
        lever.interactionLayers = grabMask;
        lever.selectMode = InteractableSelectMode.Single;
        handle.localRotation = Quaternion.AngleAxis(lever.startDown ? lever.downAngle : lever.upAngle, lever.localAxis);
        EditorUtility.SetDirty(handle.gameObject);
        Debug.Log($"{name} set up, {travel:F0} degrees, starts {(lever.startDown ? "down" : "up")}");
        return lever;
    }

    private static void ShowWhen(CockpitLever lever, Transform target, bool down)
    {
        if (target == null)
        {
            Debug.LogWarning("A landing gear model was not found, so the handle will not show or hide it");
            return;
        }
        UnityEventTools.AddBoolPersistentListener(lever.onDown, target.gameObject.SetActive, down);
        UnityEventTools.AddBoolPersistentListener(lever.onUp, target.gameObject.SetActive, !down);
        target.gameObject.SetActive(lever.startDown == down);
        PrefabUtility.RecordPrefabInstancePropertyModifications(target.gameObject);
    }

    private static CockpitLeverFeel GetOrCreateLeverFeel()
    {
        bool exists = AssetDatabase.LoadAssetAtPath<CockpitLeverFeel>(LeverFeelPath) != null;
        CockpitLeverFeel feel = GetOrCreateAsset<CockpitLeverFeel>(LeverFeelPath);
        if (exists)
            return feel;
        feel.upClip = AssetDatabase.LoadAssetAtPath<AudioClip>(LeverUpClipPath);
        feel.downClip = AssetDatabase.LoadAssetAtPath<AudioClip>(LeverDownClipPath);
        EditorUtility.SetDirty(feel);
        AssetDatabase.SaveAssetIfDirty(feel);
        return feel;
    }

    private static void SetUpShaft(Transform handle, Bounds bounds, Vector3 pull, float travel)
    {
        Transform shaft = handle.Find(HandleShaftName);
        if (shaft == null)
        {
            shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
            shaft.name = HandleShaftName;
            Object.DestroyImmediate(shaft.GetComponent<Collider>());
            shaft.SetParent(handle, false);
        }

        var material = AssetDatabase.LoadAssetAtPath<Material>(ShaftMaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("HDRP/Lit"));
            material.SetColor("_BaseColor", new Color(0.35f, 0.36f, 0.38f));
            material.SetFloat("_Metallic", 0.8f);
            material.SetFloat("_Smoothness", 0.5f);
            AssetDatabase.CreateAsset(material, ShaftMaterialPath);
        }
        shaft.GetComponent<MeshRenderer>().sharedMaterial = material;

        float bottom = bounds.min.y + PostBottomAboveHandleBottom;
        Vector3 postBottom = bounds.center + pull * ((bottom - bounds.center.y) / pull.y);
        float length = travel + ShaftOverlap * 2f;
        Vector3 lossy = handle.lossyScale;
        shaft.SetPositionAndRotation(postBottom + pull * (ShaftOverlap - length * 0.5f), Quaternion.FromToRotation(Vector3.up, pull));
        shaft.localScale = new Vector3(ShaftDiameter / lossy.x, length * 0.5f / lossy.y, ShaftDiameter / lossy.z);
    }

    private static Transform GetOrCreateChild(Transform parent, string name)
    {
        Transform child = parent.Find(name);
        if (child == null)
        {
            child = new GameObject(name).transform;
            child.SetParent(parent, false);
        }
        child.localPosition = Vector3.zero;
        child.localRotation = Quaternion.identity;
        child.localScale = Vector3.one;
        return child;
    }

    private static T GetOrCreateAsset<T>(string path) where T : ScriptableObject
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null)
            return asset;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        asset = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.SaveAssets();
        return asset;
    }

    private static CockpitButtonFeel GetOrCreateFeel()
    {
        var feel = AssetDatabase.LoadAssetAtPath<CockpitButtonFeel>(FeelPath);
        if (feel != null)
            return feel;

        Directory.CreateDirectory(Path.GetDirectoryName(FeelPath));
        feel = ScriptableObject.CreateInstance<CockpitButtonFeel>();
        feel.pressClip = AssetDatabase.LoadAssetAtPath<AudioClip>(PressClipPath);
        feel.releaseClip = AssetDatabase.LoadAssetAtPath<AudioClip>(ReleaseClipPath);
        AssetDatabase.CreateAsset(feel, FeelPath);
        AssetDatabase.SaveAssets();
        return feel;
    }
}
