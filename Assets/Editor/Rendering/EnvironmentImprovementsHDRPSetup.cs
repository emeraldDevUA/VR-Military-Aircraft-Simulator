using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class EnvironmentImprovementsHDRPSetup
{
    private const string PipelineAssetPath =
        "Assets/EnvironmentImprovements_HDRP/EnvironmentImprovements_HDRP_Asset.asset";

    [MenuItem("Tools/Rendering/HDRP Setup/Use Environment Improvements HDRP Asset")]
    public static void ActivatePipelineAsset()
    {
        RenderPipelineAsset asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(PipelineAssetPath);
        if (asset == null)
        {
            Debug.LogError($"HDRP asset not found at {PipelineAssetPath}. Create it before activating HDRP.");
            return;
        }

        int previousQualityLevel = QualitySettings.GetQualityLevel();
        GraphicsSettings.defaultRenderPipeline = asset;

        for (int qualityLevel = 0; qualityLevel < QualitySettings.names.Length; qualityLevel++)
        {
            QualitySettings.SetQualityLevel(qualityLevel, false);
            QualitySettings.renderPipeline = asset;
        }

        QualitySettings.SetQualityLevel(previousQualityLevel, false);
        AssetDatabase.SaveAssets();
        Debug.Log($"Activated the independent HDRP asset: {PipelineAssetPath}");
    }
}
