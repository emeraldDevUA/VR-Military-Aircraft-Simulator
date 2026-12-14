using System.IO;
using System.Linq;
using CesiumForUnity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class VRFlightTestSceneBuilder
{
    private const string SourceScenePath = "Assets/Scenes/Flight_Scene.unity";
    public const string ScenePath = "Assets/Scenes/VR_Flight_Test.unity";
    private const string TexturePath = "Assets/Textures/CheckerGround.png";
    private const string MaterialPath = "Assets/Materials/CheckerGround.mat";
    private static readonly Color GroundTint = new Color(0.3f, 0.3f, 0.3f);
    private const float GroundSize = 100000f;
    private const float CheckerCellMeters = 30f;

    [MenuItem("Tools/Flight Sim/Build VR Flight Test Scene")]
    public static void Build()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        var scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);
        PlayerControllerScript jet = Object.FindObjectsByType<PlayerControllerScript>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        CesiumGeoreference georeference = Object.FindObjectsByType<CesiumGeoreference>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
        if (jet == null || georeference == null)
        {
            Debug.LogError($"Jet or CesiumGeoreference missing in {SourceScenePath}");
            return;
        }

        jet.transform.SetParent(null, true);
        jet.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        RemoveComponent<CesiumOriginShift>(jet.gameObject);
        RemoveComponent<CesiumGlobeAnchor>(jet.gameObject);
        Object.DestroyImmediate(georeference.gameObject);

        var data = jet.GetComponent<JetFlightDataProvider>();
        if (data != null)
            data.altitudeOffsetM = 0f;

        CreateGround();

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddToBuildSettings(ScenePath);
        Debug.Log($"VR flight test scene saved to {ScenePath}");
    }

    private static void RemoveComponent<T>(GameObject go) where T : Component
    {
        T component = go.GetComponent<T>();
        if (component != null)
            Object.DestroyImmediate(component);
    }

    private static void CreateGround()
    {
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = Vector3.one * (GroundSize / 10f);
        ground.GetComponent<MeshRenderer>().sharedMaterial = GetOrCreateCheckerMaterial();
    }

    private static Material GetOrCreateCheckerMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material != null)
        {
            material.SetColor("_BaseColor", GroundTint);
            EditorUtility.SetDirty(material);
            return material;
        }

        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        if (texture == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(TexturePath));
            File.WriteAllBytes(TexturePath, CheckerPng(256, 8));
            AssetDatabase.ImportAsset(TexturePath);
            texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));
        material = new Material(Shader.Find("HDRP/Lit"));
        material.SetTexture("_BaseColorMap", texture);
        float cellsInTexture = 8f;
        float tiling = GroundSize / (CheckerCellMeters * cellsInTexture);
        material.SetTextureScale("_BaseColorMap", Vector2.one * tiling);
        material.SetFloat("_Smoothness", 0f);
        material.SetColor("_BaseColor", GroundTint);
        AssetDatabase.CreateAsset(material, MaterialPath);
        return material;
    }

    private static byte[] CheckerPng(int size, int cells)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
        int cell = size / cells;
        Color32 light = new Color32(200, 200, 200, 255);
        Color32 dark = new Color32(70, 90, 70, 255);
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = ((x / cell) + (y / cell)) % 2 == 0 ? light : dark;
        texture.SetPixels32(pixels);
        byte[] png = texture.EncodeToPNG();
        Object.DestroyImmediate(texture);
        return png;
    }

    private static void AddToBuildSettings(string path)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == path))
            return;
        scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
