using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

// HDRP's own upgrader only handles built-in shaders. URP materials keep their saved
// properties after the URP package is gone, so they are read from the serialized data.
// The XRI sample graphs ship without an HDRP target, so their materials are converted too.
public static class UrpToHdrpMaterials
{
    private const string UrpLit = "933532a4fcc9baf4fa0491de14d08ed7";
    private const string UrpSimpleLit = "8d2bb70cbf9db8d4da26e15b26e74248";
    private const string UrpUnlit = "650dd9526735d5b46b79224bc6e94025";
    private const string UrpParticlesUnlit = "0406db5a14f94604a8c57ccfbc9f3b46";
    private const string XriInteractableGraph = "0927d29e476ce5843b1f7d2a96943c51";
    private const string XriFresnelGraph = "e19b5bb6cb8e91e43b1b5d81a069296f";

    private static readonly Regex ShaderGuid = new Regex(@"m_Shader: \{fileID: -?\d+, guid: ([0-9a-f]{32})");

    [MenuItem("Tools/Flight Sim/Convert URP Materials To HDRP")]
    public static void ConvertAll()
    {
        int converted = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".mat"))
                continue;
            Match match = ShaderGuid.Match(File.ReadAllText(path));
            if (!match.Success)
                continue;

            string shader = match.Groups[1].Value;
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (shader == UrpLit || shader == UrpSimpleLit || shader == XriInteractableGraph)
                ToLit(material);
            else if (shader == UrpUnlit || shader == UrpParticlesUnlit || shader == XriFresnelGraph)
                ToUnlit(material);
            else
                continue;

            EditorUtility.SetDirty(material);
            converted++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Converted {converted} URP materials to HDRP");
    }

    private static void ToLit(Material material)
    {
        Saved saved = Saved.Read(material);
        material.shader = Shader.Find("HDRP/Lit");

        material.SetColor("_BaseColor", saved.Color("_BaseColor", Color.white));
        saved.CopyTexture(material, "_BaseMap", "_BaseColorMap");
        saved.CopyTexture(material, "_BumpMap", "_NormalMap");
        saved.CopyTexture(material, "_MetallicGlossMap", "_MaskMap");
        material.SetFloat("_NormalScale", saved.Float("_BumpScale", 1f));
        material.SetFloat("_Metallic", saved.Float("_Metallic", 0f));
        material.SetFloat("_Smoothness", saved.Float("_Smoothness", 0.5f));

        if (saved.Keyword("_EMISSION"))
        {
            material.SetColor("_EmissiveColor", saved.Color("_EmissionColor", Color.black));
            saved.CopyTexture(material, "_EmissionMap", "_EmissiveColorMap");
        }

        Finish(material, saved);
    }

    private static void ToUnlit(Material material)
    {
        Saved saved = Saved.Read(material);
        material.shader = Shader.Find("HDRP/Unlit");
        material.SetColor("_UnlitColor", saved.Color("_BaseColor", Color.white));
        saved.CopyTexture(material, "_BaseMap", "_UnlitColorMap");
        Finish(material, saved);
    }

    private static void Finish(Material material, Saved saved)
    {
        if (saved.Float("_AlphaClip", 0f) > 0.5f)
        {
            material.SetFloat("_AlphaCutoffEnable", 1f);
            material.SetFloat("_AlphaCutoff", saved.Float("_Cutoff", 0.5f));
        }
        if (saved.Float("_Cull", 2f) < 0.5f)
            material.SetFloat("_DoubleSidedEnable", 1f);
        bool transparent = saved.Float("_Surface", 0f) > 0.5f;
        if (transparent)
            material.SetFloat("_BlendMode", HdrpBlendMode(saved.Float("_Blend", 0f)));
        HDMaterial.SetSurfaceType(material, transparent);
        HDMaterial.ValidateMaterial(material);
    }

    // URP: 0 alpha, 1 premultiply, 2 additive, 3 multiply. HDRP: 0 alpha, 1 additive, 4 premultiply.
    private static float HdrpBlendMode(float urpBlend)
    {
        switch (Mathf.RoundToInt(urpBlend))
        {
            case 1: return 4f;
            case 2: return 1f;
            default: return 0f;
        }
    }

    private class Saved
    {
        private readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        private readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        private readonly Dictionary<string, (Texture texture, Vector2 scale, Vector2 offset)> textures =
            new Dictionary<string, (Texture, Vector2, Vector2)>();
        private readonly HashSet<string> keywords = new HashSet<string>();

        public static Saved Read(Material material)
        {
            var saved = new Saved();
            var so = new SerializedObject(material);
            SerializedProperty props = so.FindProperty("m_SavedProperties");

            SerializedProperty texEnvs = props.FindPropertyRelative("m_TexEnvs");
            for (int i = 0; i < texEnvs.arraySize; i++)
            {
                SerializedProperty entry = texEnvs.GetArrayElementAtIndex(i);
                SerializedProperty value = entry.FindPropertyRelative("second");
                saved.textures[entry.FindPropertyRelative("first").stringValue] = (
                    value.FindPropertyRelative("m_Texture").objectReferenceValue as Texture,
                    value.FindPropertyRelative("m_Scale").vector2Value,
                    value.FindPropertyRelative("m_Offset").vector2Value);
            }

            SerializedProperty floats = props.FindPropertyRelative("m_Floats");
            for (int i = 0; i < floats.arraySize; i++)
            {
                SerializedProperty entry = floats.GetArrayElementAtIndex(i);
                saved.floats[entry.FindPropertyRelative("first").stringValue] = entry.FindPropertyRelative("second").floatValue;
            }

            SerializedProperty colors = props.FindPropertyRelative("m_Colors");
            for (int i = 0; i < colors.arraySize; i++)
            {
                SerializedProperty entry = colors.GetArrayElementAtIndex(i);
                saved.colors[entry.FindPropertyRelative("first").stringValue] = entry.FindPropertyRelative("second").colorValue;
            }

            SerializedProperty valid = so.FindProperty("m_ValidKeywords");
            if (valid != null)
                for (int i = 0; i < valid.arraySize; i++)
                    saved.keywords.Add(valid.GetArrayElementAtIndex(i).stringValue);

            return saved;
        }

        public float Float(string name, float fallback) => floats.TryGetValue(name, out float v) ? v : fallback;

        public Color Color(string name, Color fallback) => colors.TryGetValue(name, out Color v) ? v : fallback;

        public bool Keyword(string name) => keywords.Contains(name);

        public void CopyTexture(Material material, string from, string to)
        {
            if (!textures.TryGetValue(from, out var entry) || entry.texture == null)
                return;
            material.SetTexture(to, entry.texture);
            material.SetTextureScale(to, entry.scale);
            material.SetTextureOffset(to, entry.offset);
        }
    }
}
