using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEngine;
using UnityEngine.Rendering;

public static class QuestBuildSetup
{
    private const string ProfilePath = "Assets/Settings/Build Profiles/Meta Quest.asset";
    private const string QuestRpPath = "Assets/SourceFiles/Settings/Quest_RPAsset.asset";
    private const string MobileRpPath = "Assets/SourceFiles/Settings/Mobile_RPAsset.asset";
    private const string ScenePath = "Assets/Scenes/VR_Cockpit_Test.unity";
    private const string PackageName = "com.f2sim.vrcockpit";
    private const string ProductName = "F-2 Flight Sim";
    private const string ApkPath = "Builds/Quest/F2Cockpit.apk";

    [MenuItem("Tools/Flight Sim/Set Up Quest Build")]
    public static void SetUp() => Configure(ScenePath);

    [MenuItem("Tools/Flight Sim/Set Up Quest Build (Flight Test)")]
    public static void SetUpFlightTest() => Configure(VRFlightTestSceneBuilder.ScenePath);

    private static void Configure(string scenePath)
    {
        BuildProfile profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(ProfilePath) ?? CreateAndroidProfile();
        if (profile == null)
            return;

        var so = new SerializedObject(profile);
        so.FindProperty("m_OverrideGlobalSceneList").boolValue = true;
        SerializedProperty scenes = so.FindProperty("m_Scenes");
        scenes.arraySize = 1;
        scenes.GetArrayElementAtIndex(0).FindPropertyRelative("m_path").stringValue = scenePath;
        scenes.GetArrayElementAtIndex(0).FindPropertyRelative("m_guid").stringValue = AssetDatabase.AssetPathToGUID(scenePath);
        scenes.GetArrayElementAtIndex(0).FindPropertyRelative("m_enabled").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();

        PlayerSettings.productName = ProductName;
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageName);
        PlayerSettings.Android.forceInternetPermission = true;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;

        BuildProfile.SetActiveBuildProfile(profile);
        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        EditorUserBuildSettings.buildAppBundle = false;
        EditorUserBuildSettings.development = false;

        ApplyQuestRenderPipeline();

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        Debug.Log($"Quest build profile active: {ProfilePath}, scene {scenePath}, package {PackageName}");
    }

    private static void ApplyQuestRenderPipeline()
    {
        var rp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(QuestRpPath);
        if (rp == null)
        {
            AssetDatabase.CopyAsset(MobileRpPath, QuestRpPath);
            rp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(QuestRpPath);
        }

        var so = new SerializedObject(rp);
        so.FindProperty("m_MSAA").intValue = 4;
        so.FindProperty("m_SupportsHDR").boolValue = false;
        so.FindProperty("m_RenderScale").floatValue = 1f;
        so.FindProperty("m_RequireDepthTexture").boolValue = false;
        so.FindProperty("m_RequireOpaqueTexture").boolValue = false;
        so.FindProperty("m_SoftShadowsSupported").boolValue = false;
        so.FindProperty("m_ShadowCascadeCount").intValue = 1;
        so.FindProperty("m_MainLightShadowmapResolution").intValue = 1024;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(rp);

        int active = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            if (!QualitySettings.names[i].StartsWith("Meta Quest"))
                continue;
            QualitySettings.SetQualityLevel(i);
            QualitySettings.renderPipeline = rp;
        }
        QualitySettings.SetQualityLevel(active);
    }

    [MenuItem("Tools/Flight Sim/Build Quest APK")]
    public static void BuildApk()
    {
        var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(ProfilePath);
        if (profile == null)
        {
            Debug.LogError("Run Tools/Flight Sim/Set Up Quest Build first");
            return;
        }

        var options = new BuildPlayerWithProfileOptions
        {
            buildProfile = profile,
            locationPathName = ApkPath,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(options);
        Debug.Log($"Quest APK build {report.summary.result}: {ApkPath}, {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors, {report.summary.totalTime}");
    }

    private static BuildProfile CreateAndroidProfile()
    {
        const string metaQuestPlatformId = "80657fe557de4d17822398b3a01b8c9e";
        Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath));
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        var create = typeof(BuildProfile).GetMethod("CreateInstance", flags, null, new[] { typeof(GUID), typeof(string) }, null);
        if (create == null || !GUID.TryParse(metaQuestPlatformId, out GUID platformId))
        {
            Debug.LogError("Build profile API not found, create a Meta Quest profile in File > Build Profiles and run this again");
            return null;
        }

        create.Invoke(null, new object[] { platformId, ProfilePath });
        AssetDatabase.Refresh();
        return AssetDatabase.LoadAssetAtPath<BuildProfile>(ProfilePath);
    }
}
