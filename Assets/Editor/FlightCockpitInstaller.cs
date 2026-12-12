using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class FlightCockpitInstaller
{
    private const string FlightScenePath = "Assets/Scenes/Flight_Scene.unity";
    private const string CockpitScenePath = "Assets/Scenes/VR_Cockpit_Test.unity";
    private const string ModelName = "F2_with_interactive_cockpit";
    private const string HudSystemName = "FighterHUD_System";
    private const string FallbackName = "XR Simulator Fallback";
    private const string HudName = "F-2-hud";
    private const float GroundEllipsoidHeight = 73.1497f;

    [MenuItem("Tools/Flight Sim/Add Cockpit To Flight Scene")]
    public static void Add()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Scene flightScene = EditorSceneManager.OpenScene(FlightScenePath, OpenSceneMode.Single);
        PlayerControllerScript jet = Object.FindObjectsByType<PlayerControllerScript>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        if (jet == null)
        {
            Debug.LogError($"No PlayerControllerScript in {FlightScenePath}");
            return;
        }
        if (jet.GetComponentsInChildren<Transform>(true).Any(t => t.name == ModelName))
        {
            Debug.LogError("Cockpit already installed in Flight_Scene");
            return;
        }

        Scene cockpitScene = EditorSceneManager.OpenScene(CockpitScenePath, OpenSceneMode.Additive);
        GameObject model = FindRoot(cockpitScene, ModelName);
        GameObject hudSystem = FindRoot(cockpitScene, HudSystemName);
        GameObject fallback = FindRoot(cockpitScene, FallbackName);
        if (model == null || hudSystem == null || fallback == null)
        {
            Debug.LogError($"{ModelName}, {HudSystemName} or {FallbackName} missing in {CockpitScenePath}");
            EditorSceneManager.CloseScene(cockpitScene, true);
            return;
        }

        SceneManager.MoveGameObjectToScene(model, flightScene);
        SceneManager.MoveGameObjectToScene(hudSystem, flightScene);
        SceneManager.MoveGameObjectToScene(fallback, flightScene);
        EditorSceneManager.CloseScene(cockpitScene, true);

        Transform jetHud = jet.GetComponentsInChildren<Transform>(true).First(t => t.name == HudName);
        Transform modelHud = model.GetComponentsInChildren<Transform>(true).First(t => t.name == HudName);
        Align(model.transform, modelHud, jetHud, jet.transform.lossyScale.x);
        SetCombinerGlass(modelHud);
        model.transform.SetParent(jet.transform, true);
        hudSystem.transform.SetParent(model.transform, true);

        FitRig(model);
        SeedThrottle(model, jet);
        HideOldVisuals(jet.transform, model.transform);
        DisableOldCamera(jet);
        JetFlightDataProvider data = WireJet(jet.gameObject);
        WireDisplays(jet.gameObject, data);

        EditorSceneManager.MarkSceneDirty(flightScene);
        EditorSceneManager.SaveScene(flightScene);
        Debug.Log("Cockpit installed into Flight_Scene");
    }

    private static GameObject FindRoot(Scene scene, string name) =>
        scene.GetRootGameObjects().FirstOrDefault(r => r.name == name);

    private static void SetCombinerGlass(Transform modelHud)
    {
        var glass = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/HudRuntime/HudCombinerGlass.mat");
        var renderer = modelHud.GetComponent<MeshRenderer>();
        if (glass == null || renderer == null)
            return;
        renderer.sharedMaterial = glass;
        if (PrefabUtility.IsPartOfPrefabInstance(renderer))
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
    }

    private static void Align(Transform model, Transform modelHud, Transform jetHud, float scale)
    {
        model.localScale = Vector3.one * scale;
        model.rotation = jetHud.rotation * Quaternion.Inverse(modelHud.rotation) * model.rotation;
        model.position += jetHud.position - modelHud.position;
        Debug.Log($"Cockpit aligned: hud delta {(jetHud.position - modelHud.position).magnitude:F4} m, scale {scale:F3}");
    }

    private static void FitRig(GameObject model)
    {
        XROrigin origin = model.GetComponentInChildren<XROrigin>(true);
        Vector3 s = origin.transform.parent.lossyScale;
        origin.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);

        Camera camera = origin.Camera;
        camera.tag = "MainCamera";
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 100000f;
    }

    private static void SeedThrottle(GameObject model, PlayerControllerScript jet)
    {
        CockpitThrottle throttle = model.GetComponentInChildren<CockpitThrottle>(true);
        if (throttle == null)
            return;
        throttle.startValue = jet.initialThrottle;
        EditorUtility.SetDirty(throttle);
    }

    private static void HideOldVisuals(Transform jet, Transform model)
    {
        foreach (Transform child in jet)
        {
            if (child == model || !child.name.StartsWith("F-2"))
                continue;
            var renderer = child.GetComponent<MeshRenderer>();
            if (renderer == null)
                continue;
            renderer.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
    }

    private static void DisableOldCamera(PlayerControllerScript jet)
    {
        Camera old = jet.GetComponentsInChildren<Camera>(true)
            .FirstOrDefault(c => c.GetComponentInParent<XROrigin>() == null);
        if (old == null)
            return;
        old.gameObject.SetActive(false);
        PrefabUtility.RecordPrefabInstancePropertyModifications(old.gameObject);
    }

    private static JetFlightDataProvider WireJet(GameObject jet)
    {
        Rigidbody rb = jet.GetComponent<Rigidbody>();
        rb.interpolation = RigidbodyInterpolation.None;
        PrefabUtility.RecordPrefabInstancePropertyModifications(rb);
        var controllerSo = new SerializedObject(jet.GetComponent<PlayerControllerScript>());
        controllerSo.FindProperty("interpolation").intValue = (int)RigidbodyInterpolation.None;
        controllerSo.ApplyModifiedPropertiesWithoutUndo();
        GetOrAdd<FlightInputRouter>(jet);
        GetOrAdd<InputSourceProvider>(jet);
        GetOrAdd<CockpitInputProvider>(jet);
        JetFlightDataProvider data = GetOrAdd<JetFlightDataProvider>(jet);
        data.altitudeOffsetM = GroundEllipsoidHeight;
        EditorUtility.SetDirty(jet);
        return data;
    }

    private static void WireDisplays(GameObject jet, JetFlightDataProvider data)
    {
        NavigationSelectionState selection = jet.GetComponentInChildren<NavigationSelectionState>(true);
        foreach (MonoBehaviour behaviour in jet.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null || behaviour is MockFlightDataProvider || behaviour is JetFlightDataProvider)
                continue;
            var so = new SerializedObject(behaviour);
            bool changed = Set(so, "flightDataSourceComponent", data)
                         | Set(so, "navigationDataSourceComponent", data)
                         | Set(so, "navigationSelectionState", selection);
            if (changed)
                so.ApplyModifiedPropertiesWithoutUndo();
        }

        foreach (MockFlightDataProvider mock in jet.GetComponentsInChildren<MockFlightDataProvider>(true))
        {
            mock.enabled = false;
            EditorUtility.SetDirty(mock);
        }
    }

    private static bool Set(SerializedObject so, string property, Object value)
    {
        SerializedProperty p = so.FindProperty(property);
        if (p == null || p.propertyType != SerializedPropertyType.ObjectReference)
            return false;
        if (property == "navigationSelectionState" && p.objectReferenceValue != null)
            return false;
        p.objectReferenceValue = value;
        return true;
    }

    private static T GetOrAdd<T>(GameObject go) where T : Component
    {
        T existing = go.GetComponent<T>();
        return existing != null ? existing : go.AddComponent<T>();
    }
}
