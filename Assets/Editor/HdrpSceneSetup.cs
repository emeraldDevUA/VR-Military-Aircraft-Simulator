using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.XR.Interaction.Toolkit.AffordanceSystem.Receiver.Rendering;
using UnityEngine.XR.Interaction.Toolkit.AffordanceSystem.Rendering;

public static class HdrpSceneSetup
{
    private const float SunLux = 100000f;
    private const int SunShadowPixels = 2048;
    private const float ShadowDistance = 150f;
    private const float FixedEv = 14f;
    private const float CockpitFillLumen = 10000f;
    private const string ExposureProfilePath = "Assets/Settings/FlightExposure.asset";
    private const string ExposureVolumeName = "Flight Exposure";
    private const string CockpitFillName = "Cockpit Fill Light";

    private static readonly string[] Scenes =
    {
        "Assets/Scenes/Flight_Scene.unity",
        "Assets/Scenes/VR_Cockpit_Test.unity",
    };

    [MenuItem("Tools/Flight Sim/Set Up Flight Scenes For HDRP")]
    public static void Run()
    {
        UrpToHdrpMaterials.ConvertAll();
        HudRuntimeMaterials.Ensure();
        ReimportModelsWithStaleMaterials();

        foreach (string scene in Scenes)
            SetUpScene(scene);

        VRFlightTestSceneBuilder.Build();
        Check(Scenes.Append(VRFlightTestSceneBuilder.ScenePath));
    }

    [MenuItem("Tools/Flight Sim/Check Flight Scenes For HDRP")]
    public static void CheckAll() => Check(Scenes.Append(VRFlightTestSceneBuilder.ScenePath));

    internal static void SetUpScene(string path)
    {
        foreach (string prefab in AssetDatabase.GetDependencies(path, true).Where(p => p.EndsWith(".prefab")))
            CleanPrefab(prefab);

        var scene = EditorSceneManager.OpenScene(path);
        int removed = 0;
        foreach (GameObject go in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Select(t => t.gameObject))
            if (!PrefabUtility.IsPartOfPrefabInstance(go))
                removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);

        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!light.TryGetComponent(out HDAdditionalLightData data))
                data = light.gameObject.AddComponent<HDAdditionalLightData>();
            if (light.type == LightType.Directional)
            {
                light.lightUnit = LightUnit.Lux;
                light.intensity = SunLux;
                data.SetShadowResolution(SunShadowPixels);
                EditorUtility.SetDirty(data);
            }
            EditorUtility.SetDirty(light);
        }

        // SMAA keeps thin panel text from shimmering in the headset without the ghosting TAA adds.
        foreach (Camera camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!camera.TryGetComponent(out HDAdditionalCameraData data))
                data = camera.gameObject.AddComponent<HDAdditionalCameraData>();
            data.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.SMAAQuality = HDAdditionalCameraData.SMAAQualityLevel.High;
            EditorUtility.SetDirty(data);
        }

        EnsureExposureVolume();
        EnsureCockpitFill();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"HDRP setup {path}: removed {removed} missing scripts");
    }

    // Auto exposure pumps as the head turns between cockpit and sky, which is uncomfortable in VR.
    // The physically based sky matches the sun, so sky, ground and ambient light stay in balance.
    private static void EnsureExposureVolume()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ExposureProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ExposureProfilePath);
        }

        var exposure = Override<Exposure>(profile);
        exposure.mode.Override(ExposureMode.Fixed);
        exposure.fixedExposure.Override(FixedEv);
        Override<VisualEnvironment>(profile).skyType.Override((int)SkyType.PhysicallyBased);
        Override<PhysicallyBasedSky>(profile);
        Override<MotionBlur>(profile).intensity.Override(0f);
        // The cockpit needs fine shadows of its own: with coarse ones the sunlit patches jump while the jet flies.
        var shadows = Override<HDShadowSettings>(profile);
        shadows.maxShadowDistance.Override(ShadowDistance);
        shadows.cascadeShadowSplitCount.Override(4);
        shadows.cascadeShadowSplit0.Override(2f / ShadowDistance);
        shadows.cascadeShadowSplit1.Override(8f / ShadowDistance);
        shadows.cascadeShadowSplit2.Override(35f / ShadowDistance);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        GameObject go = GameObject.Find(ExposureVolumeName) ?? new GameObject(ExposureVolumeName);
        if (!go.TryGetComponent(out Volume volume))
            volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10;
        volume.sharedProfile = profile;
    }

    private static T Override<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (!profile.TryGet(out T component))
        {
            component = profile.Add<T>(true);
            AssetDatabase.AddObjectToAsset(component, profile);
        }
        component.active = true;
        EditorUtility.SetDirty(component);
        return component;
    }

    // The pilot's eyes cannot adapt to the shaded cockpit, so a soft fill keeps the panel readable.
    private static void EnsureCockpitFill()
    {
        PlayerControllerScript jet = Object.FindFirstObjectByType<PlayerControllerScript>();
        Camera head = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(c => c.CompareTag("MainCamera"));
        if (jet == null || head == null)
            return;

        Transform fill = jet.transform.Find(CockpitFillName);
        if (fill == null)
        {
            fill = new GameObject(CockpitFillName).transform;
            fill.SetParent(jet.transform, false);
        }
        fill.position = head.transform.position + jet.transform.right * 0.2f + jet.transform.up * 0.05f;

        if (!fill.TryGetComponent(out Light light))
            light = fill.gameObject.AddComponent<Light>();
        if (!fill.TryGetComponent(out HDAdditionalLightData _))
            fill.gameObject.AddComponent<HDAdditionalLightData>();
        light.type = LightType.Point;
        light.lightUnit = LightUnit.Lumen;
        light.intensity = CockpitFillLumen;
        light.range = 1.6f;
        light.shadows = LightShadows.None;
        light.color = new Color(1f, 0.96f, 0.9f);
        EditorUtility.SetDirty(light);
    }

    private static void CleanPrefab(string path)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        int removed = root.GetComponentsInChildren<Transform>(true)
            .Sum(t => GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject));
        if (removed > 0)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log($"HDRP setup {path}: removed {removed} missing scripts");
        }
        PrefabUtility.UnloadPrefabContents(root);
    }

    private static void ReimportModelsWithStaleMaterials()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            bool stale = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Any(IsBroken);
            if (stale)
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }

    // HDRP draws these legacy light modes with its magenta error material.
    private static readonly HashSet<string> LegacyLightModes = new HashSet<string>
    {
        "Always", "ForwardBase", "Deferred", "PrepassBase", "Vertex", "VertexLMRGBM", "VertexLM",
    };

    private static bool IsBroken(Material material)
    {
        Shader shader = material.shader;
        if (shader == null || !shader.isSupported || shader.name == "Hidden/InternalErrorShader")
            return true;
        var lightMode = new ShaderTagId("LightMode");
        for (int i = 0; i < shader.passCount; i++)
            if (!LegacyLightModes.Contains(shader.FindPassTagValue(i, lightMode).name))
                return false;
        return shader.passCount > 0;
    }

    private static void Check(IEnumerable<string> scenes)
    {
        foreach (string path in scenes)
        {
            EditorSceneManager.OpenScene(path);
            var broken = new SortedSet<string>();
            foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (Material material in renderer.sharedMaterials)
                    if (material != null && IsBroken(material))
                        broken.Add($"{material.name} ({AssetDatabase.GetAssetPath(material)}) on {renderer.name}");
            CheckAffordanceColors(broken);
            foreach (string line in broken)
                Debug.LogWarning($"HDRP check {path}: {line}");
            Debug.Log($"HDRP check {path}: {broken.Count} broken materials");
        }
    }

    // XRI affordances read their colour property from the material every frame.
#pragma warning disable CS0618
    private static void CheckAffordanceColors(ISet<string> broken)
    {
        foreach (var receiver in Object.FindObjectsByType<ColorMaterialPropertyAffordanceReceiver>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var helper = receiver.GetComponent<MaterialPropertyBlockHelper>();
            if (helper == null || string.IsNullOrEmpty(receiver.colorPropertyName))
                continue;
            Renderer renderer = helper.rendererTarget != null ? helper.rendererTarget : helper.GetComponent<Renderer>();
            if (renderer == null || helper.materialIndex >= renderer.sharedMaterials.Length)
                continue;
            Material material = renderer.sharedMaterials[helper.materialIndex];
            if (material != null && !material.HasColor(receiver.colorPropertyName))
                broken.Add($"{material.name} has no {receiver.colorPropertyName} for affordance on {receiver.name}");
        }
    }
#pragma warning restore CS0618
}
