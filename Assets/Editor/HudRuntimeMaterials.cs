using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// The HUD controller builds its materials at runtime with Shader.Find and transparent
// keywords. These assets ship the same shader variants so player builds match the editor.
public static class HudRuntimeMaterials
{
    private const string Dir = "Assets/Resources/HudRuntime";

    [MenuItem("Tools/Flight Sim/Create HUD Runtime Materials")]
    public static void Ensure()
    {
        Directory.CreateDirectory(Dir);
        Create("HudUnlitTransparent", "Universal Render Pipeline/Unlit");
        Create("HudLitTransparent", "Universal Render Pipeline/Lit");
        Material glass = Create("HudCombinerGlass", "Universal Render Pipeline/Unlit");
        if (glass != null)
            glass.SetColor("_BaseColor", new Color(0.35f, 0.93f, 0.6f, 0.22f));
        CreateText();
        AssetDatabase.SaveAssets();
        Debug.Log("HUD runtime materials ensured");
    }

    private static Material Create(string name, string shaderName)
    {
        string path = $"{Dir}/{name}.mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
            return existing;
        var material = new Material(Shader.Find(shaderName));
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_ZWrite", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(material, path);
        return material;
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
