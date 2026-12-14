using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

// The HUD controller builds its materials at runtime with Shader.Find and HDRP surface settings.
// These assets ship the same shader variants so player builds match the editor.
public static class HudRuntimeMaterials
{
    private const string Dir = "Assets/Resources/HudRuntime";
    private static readonly Color GlassTint = new Color(0.35f, 0.93f, 0.6f, 0.22f);

    [MenuItem("Tools/Flight Sim/Create HUD Runtime Materials")]
    public static void Ensure()
    {
        Directory.CreateDirectory(Dir);
        Transparent("HudUnlitTransparent", "HDRP/Unlit", Color.white);
        Transparent("HudLitTransparent", "HDRP/Lit", Color.white);
        Transparent("HudCombinerGlass", "HDRP/Unlit", GlassTint);
        CreateText();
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

        material.SetColor(shaderName == "HDRP/Unlit" ? "_UnlitColor" : "_BaseColor", color);
        HDMaterial.SetSurfaceType(material, true);
        HDMaterial.ValidateMaterial(material);
        EditorUtility.SetDirty(material);
    }

    private static void CreateText()
    {
        string path = $"{Dir}/HudTextOverlay.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
            return;
        Shader overlay = Shader.Find("TextMeshPro/Mobile/Distance Field Overlay");
        if (overlay == null)
            return;
        AssetDatabase.CreateAsset(new Material(overlay), path);
    }
}
