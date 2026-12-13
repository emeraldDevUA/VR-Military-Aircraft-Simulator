using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

public static class CockpitSurfaceFinishes
{
    private const string ModelPath = "Assets/SourceFiles/Models/F2_with_interactive_cockpit.fbx";
    private const string MaterialFolder = "Assets/Materials/Cockpit";

    [MenuItem("Tools/Cockpit/Apply HDRP Surface Finishes")]
    public static void Apply()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Environment improvements.unity" &&
            scene.path != "Assets/Scenes/Interactive_Cockpit_Cesium_Scene.unity")
        {
            Debug.LogError("Open Environment improvements or Interactive Cockpit Cesium Scene first.");
            return;
        }

        Shader lit = Shader.Find("HDRP/Lit");
        if (lit == null)
        {
            Debug.LogError("HDRP/Lit is unavailable.");
            return;
        }

        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets/Materials", "Cockpit");

        Material plastic = GetFinish(lit, "Matte Button Plastic", new Color32(43, 45, 46, 255), 0f, 0.26f);
        Material paintedMetal = GetFinish(lit, "Charcoal Painted Metal", new Color32(62, 65, 66, 255), 0f, 0.38f);
        Material rubber = GetFinish(lit, "Matte Grip Rubber", new Color32(34, 35, 36, 255), 0f, 0.16f);
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Apply cockpit surface finishes");
        int assigned = 0;
        int skipped = 0;

        foreach (GameObject root in scene.GetRootGameObjects())
        foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(renderer.gameObject) != ModelPath)
                continue;

            Material finish = CockpitSurfaceAppearance.PickFinish(renderer.gameObject.name, plastic, paintedMetal, rubber);

            if (finish == null)
                continue;

            Mesh mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            Material[] slots = renderer.sharedMaterials;
            if (mesh == null || mesh.subMeshCount != 1 || slots.Length != 1)
            {
                skipped++;
                continue;
            }
            if (slots[0] == finish)
                continue;

            Undo.RecordObject(renderer, "Apply cockpit surface finish");
            renderer.sharedMaterial = finish;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            assigned++;
        }

        Undo.CollapseUndoOperations(group);
        AssetDatabase.SaveAssets();
        if (assigned > 0)
            EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"Cockpit finishes: {assigned} renderers updated, {skipped} skipped because their slot layout needs inspection. Save the scene to keep the assignments.");
    }

    private static Material GetFinish(Shader shader, string name, Color color, float metallic, float smoothness)
    {
        string path = Path.Combine(MaterialFolder, name + ".mat").Replace('\\', '/');
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
            return material;

        material = new Material(shader) { name = name };
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        HDMaterial.ValidateMaterial(material);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
