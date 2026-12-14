using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

public static partial class CockpitInteractionSetup
{
    private const int GrabPhysicsLayer = 20;
    private const string StickFeelPath = "Assets/Settings/Cockpit/CockpitStickFeel.asset";
    private const string KnobFeelPath = "Assets/Settings/Cockpit/CockpitKnobFeel.asset";
    private const string KnobClipPath = "Assets/SourceFiles/SoundFX/Cockpit/tick_002.ogg";
    private const string PointerMaterialPath = "Assets/Settings/Cockpit/KnobPointer.mat";
    private const string GrabSuffix = "_Grab";
    private const string StickName = "Side_Stick";
    private const string StickGrabName = "Side_Stick_Grab";
    private const string StickCollarName = "Side_Stick_Collar";
    private const string CollarMaterialPath = "Assets/Settings/Cockpit/StickCollar.mat";
    private const string ThrottleName = "Throttle";
    private const string CentralKnobPrefix = "VR_Central_Round_";
    private const string LowerKnobPrefix = "VR_Lower_Control_Knob_";
    private const string PointerName = "Knob_Pointer";
    private const string ToggleName = "VR_Lower_Control_Switch_C_Lever.002";
    private const string GuardName = "VR_Left_Panel_Guarded_01_Guard";
    private const string GuardBaseName = "VR_Left_Panel_Guarded_01_Base";
    private const string ActuatorName = "VR_Left_Panel_Guarded_01_Actuator";
    private static readonly string[] KnobPrefixes = { CentralKnobPrefix, "VR_Left_Panel_Round_", LowerKnobPrefix };
    private static readonly Bounds StickGrabBox = new Bounds(new Vector3(-5.917f, 0.416f, 0.256f), new Vector3(0.12f, 0.16f, 0.075f));
    private static readonly Bounds ThrottleGrabBox = new Bounds(new Vector3(0.0018f, -0.144f, 0.0654f), new Vector3(0.118f, 0.097f, 0.086f));
    private static readonly Vector3 ThrottleGrip = new Vector3(0.002f, -0.1414f, 0.0647f);

    private static void SetUpControls(Transform model, InteractionLayerMask grabMask)
    {
        SetUpStick(model, grabMask);
        SetUpThrottle(model, grabMask);
        SetUpKnobs(model, grabMask);
        SetUpSwitches(model);
        UseGrabPhysicsLayer(model, grabMask);
        AddPokeGates();
        SetUpControlsApi(model);
    }

    private static void SetUpControlsApi(Transform model)
    {
        CockpitControls controls = GetOrAdd<CockpitControls>(model.gameObject);
        controls.knobs.Clear();
        controls.buttons.Clear();
        controls.FindControls();
        EditorUtility.SetDirty(controls);
    }

    private static void SetUpStick(Transform model, InteractionLayerMask grabMask)
    {
        Transform stick = model.Find(StickName);
        Transform trigger = stick != null ? stick.Find("Side_Stick_Trigger") : null;
        Transform paddle = stick != null ? stick.Find("Side_Stick_Paddle") : null;
        if (trigger == null || paddle == null)
        {
            Debug.LogWarning($"{StickName} or its trigger or paddle not found, side stick not set up");
            return;
        }

        AddCollar(stick);
        Transform grab = GetOrCreateChild(model, StickGrabName);
        SetBox(grab.gameObject, StickGrabBox);
        CockpitStick control = GetOrAdd<CockpitStick>(grab.gameObject);
        control.stick = stick;
        control.trigger = trigger;
        control.paddle = paddle;
        control.feel = GetOrCreateAsset<CockpitStickFeel>(StickFeelPath);
        PrepareGrab(control, grabMask);
        Debug.Log("Side stick set up");
    }

    private static void AddCollar(Transform stick)
    {
        Transform collar = GetOrCreatePrimitive(stick, StickCollarName, PrimitiveType.Cylinder);
        collar.GetComponent<MeshRenderer>().sharedMaterial = GetOrCreateMaterial(CollarMaterialPath, new Color(0.05f, 0.05f, 0.055f));
        collar.localPosition = new Vector3(0f, -0.002f, 0f);
        collar.localRotation = Quaternion.identity;
        collar.localScale = new Vector3(0.023f, 0.003f, 0.023f);
    }

    private static Transform GetOrCreatePrimitive(Transform parent, string name, PrimitiveType type)
    {
        Transform child = parent.Find(name);
        if (child != null)
            return child;
        child = GameObject.CreatePrimitive(type).transform;
        child.name = name;
        Object.DestroyImmediate(child.GetComponent<Collider>());
        child.SetParent(parent, false);
        return child;
    }

    private static Material GetOrCreateMaterial(string path, Color color)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
            return material;
        material = new Material(Shader.Find("HDRP/Lit"));
        material.SetColor("_BaseColor", color);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static void SetUpThrottle(Transform model, InteractionLayerMask grabMask)
    {
        Transform throttle = model.Find(ThrottleName);
        if (throttle == null)
        {
            Debug.LogWarning($"{ThrottleName} not found, throttle not set up");
            return;
        }
        SetBox(throttle.gameObject, ThrottleGrabBox);
        CockpitThrottle control = GetOrAdd<CockpitThrottle>(throttle.gameObject);
        control.localAxis = Vector3.forward;
        control.localGrip = ThrottleGrip;
        control.idleAngle = 8f;
        control.fullAngle = -28f;
        PrepareGrab(control, grabMask);
        Debug.Log("Throttle set up");
    }

    private static void SetUpKnobs(Transform model, InteractionLayerMask grabMask)
    {
        CockpitKnobFeel feel = AssetDatabase.LoadAssetAtPath<CockpitKnobFeel>(KnobFeelPath);
        if (feel == null)
        {
            feel = GetOrCreateAsset<CockpitKnobFeel>(KnobFeelPath);
            feel.stepClip = AssetDatabase.LoadAssetAtPath<AudioClip>(KnobClipPath);
            EditorUtility.SetDirty(feel);
            AssetDatabase.SaveAssetIfDirty(feel);
        }

        Transform[] knobs = model.Cast<Transform>().Where(t => t.GetComponent<MeshFilter>() != null && KnobPrefixes.Any(p => t.name.StartsWith(p))).ToArray();
        foreach (Transform knob in knobs)
        {
            Transform grab = GetOrCreateChild(model, knob.name + GrabSuffix);
            grab.SetPositionAndRotation(knob.position, knob.rotation);
            float width = knob.name.StartsWith(LowerKnobPrefix) ? 0.024f : 0.018f;
            SetBox(grab.gameObject, new Bounds(new Vector3(0f, 0f, 0.006f), new Vector3(width, width, 0.024f)));

            CockpitKnob control = GetOrAdd<CockpitKnob>(grab.gameObject);
            control.knob = knob;
            control.rotary = knob.GetComponent<CockpitRotaryControl>();
            control.feel = feel;
            PrepareGrab(control, grabMask);
            if (knob.name.StartsWith(CentralKnobPrefix))
                AddPointer(knob);
        }
        Debug.Log($"{knobs.Length} knobs set up");
    }

    private static void AddPointer(Transform knob)
    {
        Transform pointer = GetOrCreatePrimitive(knob, PointerName, PrimitiveType.Cube);
        pointer.GetComponent<MeshRenderer>().sharedMaterial = GetOrCreateMaterial(PointerMaterialPath, Color.white);
        pointer.localPosition = new Vector3(0f, 0.0036f, 0.0057f);
        pointer.localRotation = Quaternion.identity;
        pointer.localScale = new Vector3(0.0013f, 0.005f, 0.0006f);
    }

    private static void SetUpSwitches(Transform model)
    {
        Transform[] nodes = model.GetComponentsInChildren<Transform>(true);
        Transform Node(string name) => nodes.FirstOrDefault(t => t.name == name);
        Transform toggle = Node(ToggleName);
        Transform guard = Node(GuardName);
        Transform guardBase = Node(GuardBaseName);
        Transform actuator = Node(ActuatorName);

        if (toggle == null || toggle.parent == null)
            Debug.LogWarning($"{ToggleName} not found, toggle not set up");
        else
        {
            XRSimpleInteractable touch = SetUpTouch(model, "Centre_Toggle_Touch", toggle.parent, 0f, new Vector2(0.022f, 0.022f), 0.0111f);
            SetUpSwitch(toggle, touch, touch, 17f, -17f);
            Debug.Log("Centre toggle set up");
        }

        if (guard == null || guardBase == null || actuator == null)
        {
            Debug.LogWarning("Guarded switch parts not found, guarded switch not set up");
            return;
        }
        CockpitPokeSwitch cover = SetUpSwitch(guard,
            SetUpTouch(model, "Guard_Touch_Closed", guardBase, 0f, new Vector2(0.019f, 0.032f), 0.00385f),
            SetUpTouch(model, "Guard_Touch_Open", guardBase, 0.015f, new Vector2(0.019f, 0.010f), 0.0226f), 0f, -90f);
        CockpitPokeSwitch control = SetUpSwitch(actuator,
            SetUpTouch(model, "Guarded_Switch_Touch_Off", guardBase, -0.004f, new Vector2(0.019f, 0.024f), 0.001f),
            SetUpTouch(model, "Guarded_Switch_Touch_On", guardBase, -0.004f, new Vector2(0.019f, 0.024f), 0.0033f), 0f, -40f);
        control.cover = cover;
        cover.covered = control;
        Debug.Log("Guarded switch set up");
    }

    private static CockpitPokeSwitch SetUpSwitch(Transform node, XRSimpleInteractable touchOff, XRSimpleInteractable touchOn, float offAngle, float onAngle)
    {
        CockpitPokeSwitch control = GetOrAdd<CockpitPokeSwitch>(node.gameObject);
        control.touchWhenOff = touchOff;
        control.touchWhenOn = touchOn;
        control.localAxis = Vector3.right;
        control.offAngle = offAngle;
        control.onAngle = onAngle;
        control.feel = GetOrCreateLeverFeel();
        EditorUtility.SetDirty(control);
        return control;
    }

    private static XRSimpleInteractable SetUpTouch(Transform model, string name, Transform frame, float up, Vector2 size, float plane)
    {
        CockpitButtonFeel feel = GetOrCreateFeel();
        Transform hit = GetOrCreateChild(model, name);
        hit.SetPositionAndRotation(frame.position + frame.rotation * new Vector3(0f, up, plane), Quaternion.LookRotation(-frame.forward, frame.up));
        return MakeTouchable<CockpitTouchArea>(hit.gameObject, new Vector3(size.x, size.y, (feel.travel + feel.hoverDepth) * 2f), 1 << CockpitLayerIndex);
    }

    private static T MakeTouchable<T>(GameObject hit, Vector3 size, InteractionLayerMask mask) where T : XRSimpleInteractable
    {
        BoxCollider box = GetOrAdd<BoxCollider>(hit);
        box.isTrigger = true;
        box.center = Vector3.zero;
        box.size = size;

        T interactable = GetOrAdd<T>(hit);
        interactable.interactionLayers = mask;
        interactable.selectMode = InteractableSelectMode.Multiple;
        var interactableSo = new SerializedObject(interactable);
        SerializedProperty colliders = interactableSo.FindProperty("m_Colliders");
        colliders.arraySize = 1;
        colliders.GetArrayElementAtIndex(0).objectReferenceValue = box;
        interactableSo.ApplyModifiedPropertiesWithoutUndo();

        var filterSo = new SerializedObject(GetOrAdd<XRPokeFilter>(hit));
        filterSo.FindProperty("m_PokeCollider").objectReferenceValue = box;
        filterSo.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(hit);
        return interactable;
    }

    private static void SetBox(GameObject target, Bounds bounds)
    {
        BoxCollider box = GetOrAdd<BoxCollider>(target);
        box.isTrigger = false;
        box.center = bounds.center;
        box.size = bounds.size;
    }

    private static void PrepareGrab(XRBaseInteractable control, InteractionLayerMask grabMask)
    {
        control.interactionLayers = grabMask;
        control.selectMode = InteractableSelectMode.Single;
        EditorUtility.SetDirty(control);
    }

    private static void UseGrabPhysicsLayer(Transform model, InteractionLayerMask grabMask)
    {
        var tags = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("ProjectSettings/TagManager.asset"));
        SerializedProperty layer = tags.FindProperty("layers").GetArrayElementAtIndex(GrabPhysicsLayer);
        if (layer.stringValue != GrabLayerName)
        {
            if (!string.IsNullOrEmpty(layer.stringValue))
            {
                Debug.LogError($"Physics layer {GrabPhysicsLayer} is already used by '{layer.stringValue}', cockpit grabs were left on their current layers");
                return;
            }
            layer.stringValue = GrabLayerName;
            tags.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        foreach (XRBaseInteractable control in model.GetComponentsInChildren<XRBaseInteractable>(true))
        {
            if (control.interactionLayers.value != grabMask.value)
                continue;
            control.gameObject.layer = GrabPhysicsLayer;
            PrefabUtility.RecordPrefabInstancePropertyModifications(control.gameObject);
        }
        foreach (SphereInteractionCaster caster in Object.FindObjectsByType<SphereInteractionCaster>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            caster.physicsLayerMask = 1 << GrabPhysicsLayer;
            PrefabUtility.RecordPrefabInstancePropertyModifications(caster);
        }
    }

    private static void AddPokeGates()
    {
        foreach (NearFarInteractor grab in Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            XRPokeInteractor poke = grab.transform.parent != null ? grab.transform.parent.GetComponentInChildren<XRPokeInteractor>(true) : null;
            if (poke == null)
            {
                Debug.LogWarning($"No poke interactor found beside {grab.name}", grab);
                continue;
            }
            CockpitPokeGate gate = GetOrAdd<CockpitPokeGate>(poke.gameObject);
            gate.poke = poke;
            gate.grab = grab;
            EditorUtility.SetDirty(gate);
        }
    }
}
