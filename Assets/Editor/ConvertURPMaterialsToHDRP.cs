using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class ConvertURPMaterialsToHDRP
{
    [MenuItem("Tools/Rendering/HDRP Setup/Convert Project Materials to HDRP")]
    public static void ConvertProjectMaterials()
    {
        int converted = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is Material material && TryConvert(material))
                    converted++;
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"Converted {converted} URP materials to HDRP-compatible shaders.");
    }

    private static bool TryConvert(Material material)
    {
        if (material == null || material.shader == null)
            return false;

        string sourceName = material.shader.name;
        string targetName;
        switch (sourceName)
        {
            case "Universal Render Pipeline/Lit":
            case "Universal Render Pipeline/Simple Lit":
                targetName = "HDRP/Lit";
                break;
            case "Universal Render Pipeline/Unlit":
            case "Universal Render Pipeline/Particles/Lit":
            case "Universal Render Pipeline/Particles/Unlit":
                targetName = "HDRP/Unlit";
                break;
            default:
                return false;
        }

        Shader target = Shader.Find(targetName);
        if (target == null)
        {
            Debug.LogError($"Could not find shader '{targetName}' while converting {material.name}.", material);
            return false;
        }

        Texture baseMap = GetTexture(material, "_BaseMap", "_MainTex");
        Color baseColor = GetColor(material, Color.white, "_BaseColor", "_Color");
        Texture normalMap = GetTexture(material, "_BumpMap", "_NormalMap");
        float normalScale = GetFloat(material, 1f, "_BumpScale", "_NormalScale");
        Texture metallicMap = GetTexture(material, "_MetallicGlossMap", "_MaskMap");
        float metallic = GetFloat(material, 0f, "_Metallic");
        float smoothness = GetFloat(material, 0.5f, "_Smoothness", "_Glossiness");
        Texture emissionMap = GetTexture(material, "_EmissionMap", "_EmissiveColorMap");
        Color emissionColor = GetColor(material, Color.black, "_EmissionColor", "_EmissiveColor");
        float cutoff = GetFloat(material, 0.5f, "_Cutoff", "_AlphaCutoff");
        bool alphaClip = GetFloat(material, 0f, "_AlphaClip", "_AlphaCutoffEnable") > 0.5f;
        bool transparent = GetFloat(material, 0f, "_Surface", "_SurfaceType") > 0.5f;

        material.shader = target;
        SetTexture(material, "_BaseColorMap", baseMap);
        SetColor(material, "_BaseColor", baseColor);
        SetTexture(material, "_NormalMap", normalMap);
        SetFloat(material, "_NormalScale", normalScale);
        SetTexture(material, "_MaskMap", metallicMap);
        SetFloat(material, "_Metallic", metallic);
        SetFloat(material, "_Smoothness", smoothness);
        SetTexture(material, "_EmissiveColorMap", emissionMap);
        SetColor(material, "_EmissiveColor", emissionColor);
        SetFloat(material, "_AlphaCutoff", cutoff);
        SetFloat(material, "_AlphaCutoffEnable", alphaClip ? 1f : 0f);
        SetFloat(material, "_SurfaceType", transparent ? 1f : 0f);

        if (alphaClip)
            material.EnableKeyword("_ALPHATEST_ON");
        if (transparent)
        {
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
        }
        else
        {
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", alphaClip ? "TransparentCutout" : "Opaque");
            material.renderQueue = alphaClip ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
        }

        EditorUtility.SetDirty(material);
        return true;
    }

    private static Texture GetTexture(Material material, params string[] properties)
    {
        foreach (string property in properties)
            if (material.HasProperty(property))
                return material.GetTexture(property);
        return null;
    }

    private static Color GetColor(Material material, Color fallback, params string[] properties)
    {
        foreach (string property in properties)
            if (material.HasProperty(property))
                return material.GetColor(property);
        return fallback;
    }

    private static float GetFloat(Material material, float fallback, params string[] properties)
    {
        foreach (string property in properties)
            if (material.HasProperty(property))
                return material.GetFloat(property);
        return fallback;
    }

    private static void SetTexture(Material material, string property, Texture value)
    {
        if (material.HasProperty(property) && value != null)
            material.SetTexture(property, value);
    }

    private static void SetColor(Material material, string property, Color value)
    {
        if (material.HasProperty(property))
            material.SetColor(property, value);
    }

    private static void SetFloat(Material material, string property, float value)
    {
        if (material.HasProperty(property))
            material.SetFloat(property, value);
    }
}
