using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

// The glass of the head-up display as it looks outside play mode. In play mode the HUD controller gives it its own shader.
public static class HudRuntimeMaterials
{
    private const string Dir = "Assets/Resources/HudRuntime";
    private static readonly Color GlassTint = new Color(1f, 0.93f, 0.96f, 0.08f);

    [MenuItem("Tools/Flight Sim/Create HUD Runtime Materials")]
    public static void Ensure()
    {
        Directory.CreateDirectory(Dir);
        Transparent("HudCombinerGlass", "HDRP/Unlit", GlassTint);
        AssetDatabase.SaveAssets();
        Debug.Log("HUD runtime materials ensured");
    }

    private static void Transparent(string name, string shaderName, Color color)
    {
        string path = $"{Dir}/{name}.mat";
        Shader shader = Shader.Find(shaderName);
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
        }

        material.SetColor("_UnlitColor", color);
        HDMaterial.SetSurfaceType(material, true);
        HDMaterial.ValidateMaterial(material);
        EditorUtility.SetDirty(material);
    }
}
