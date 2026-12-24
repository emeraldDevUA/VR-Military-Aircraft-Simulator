using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Generates reusable Open Fracture fragment containers for selected scene objects.
/// </summary>
public sealed class OpenFractureBatchPrefractureWindow : EditorWindow
{
    private readonly List<GameObject> targets = new List<GameObject>();
    private string outputFolder = "Assets/FracturedMeshes/Generated";
    private int fragmentCount = 12;
    private Material insideMaterial;
    private bool xAxis = true;
    private bool yAxis = true;
    private bool zAxis = true;
    private bool detectFloatingFragments;

    [MenuItem("Tools/Open Fracture/Batch Prefracture Selected Meshes")]
    private static void OpenWindow()
    {
        var window = GetWindow<OpenFractureBatchPrefractureWindow>();
        window.titleContent = new GUIContent("Batch Prefracture");
        window.minSize = new Vector2(430f, 340f);
        window.AddCurrentSelection();
        window.Show();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Prefracture scene mesh objects", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Select GameObjects with a MeshFilter and MeshRenderer. The tool saves fragment meshes and an inactive fragment-container prefab without changing the source object's active state.",
            MessageType.Info);

        DrawTargets();

        EditorGUILayout.Space();
        fragmentCount = EditorGUILayout.IntSlider("Fragment Count", fragmentCount, 2, 128);
        insideMaterial = (Material)EditorGUILayout.ObjectField("Inside Material", insideMaterial, typeof(Material), false);

        EditorGUILayout.LabelField("Fracture Axes", EditorStyles.miniBoldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            xAxis = EditorGUILayout.ToggleLeft("X", xAxis);
            yAxis = EditorGUILayout.ToggleLeft("Y", yAxis);
            zAxis = EditorGUILayout.ToggleLeft("Z", zAxis);
        }
        detectFloatingFragments = EditorGUILayout.Toggle("Detect Floating Fragments", detectFloatingFragments);

        EditorGUILayout.Space();
        outputFolder = EditorGUILayout.TextField("Output Folder", outputFolder);
        EditorGUILayout.HelpBox("Each run creates a new subfolder per object. Fragment mesh assets and a <ObjectName>Fragments.prefab are saved there.", MessageType.None);

        using (new EditorGUI.DisabledScope(targets.Count == 0 || !IsValidAssetFolderPath(outputFolder)))
        {
            if (GUILayout.Button("Generate Fragments", GUILayout.Height(32f)))
                GenerateAll();
        }

        if (!IsValidAssetFolderPath(outputFolder))
            EditorGUILayout.HelpBox("Output Folder must be a project path beginning with Assets/.", MessageType.Warning);
    }

    private void DrawTargets()
    {
        EditorGUILayout.LabelField($"Targets ({targets.Count})", EditorStyles.miniBoldLabel);
        for (int i = targets.Count - 1; i >= 0; i--)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                targets[i] = (GameObject)EditorGUILayout.ObjectField(targets[i], typeof(GameObject), true);
                if (GUILayout.Button("Remove", GUILayout.Width(62f)))
                    targets.RemoveAt(i);
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Add Current Selection"))
                AddCurrentSelection();
            if (GUILayout.Button("Clear"))
                targets.Clear();
        }
    }

    private void AddCurrentSelection()
    {
        foreach (GameObject selected in Selection.gameObjects)
        {
            if (selected != null && !targets.Contains(selected))
                targets.Add(selected);
        }
    }

    private void GenerateAll()
    {
        EnsureAssetFolder(outputFolder);

        var failures = new List<string>();
        int generated = 0;
        for (int i = 0; i < targets.Count; i++)
        {
            GameObject target = targets[i];
            if (target == null)
                continue;

            EditorUtility.DisplayProgressBar("Open Fracture", $"Prefracturing {target.name}...", i / (float)targets.Count);
            try
            {
                GenerateForTarget(target);
                generated++;
            }
            catch (Exception exception)
            {
                failures.Add($"{target.name}: {exception.Message}");
                Debug.LogException(exception, target);
            }
        }

        EditorUtility.ClearProgressBar();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (failures.Count == 0)
            EditorUtility.DisplayDialog("Prefracture Complete", $"Generated fragment assets and prefabs for {generated} object(s).", "OK");
        else
            EditorUtility.DisplayDialog("Prefracture Finished with Errors", $"Generated {generated} object(s).\n\n{string.Join("\n", failures)}", "OK");
    }

    private void GenerateForTarget(GameObject source)
    {
        if (EditorUtility.IsPersistent(source) || !source.scene.IsValid())
            throw new InvalidOperationException("Select a scene instance. Drag a prefab into the scene before prefracturing it.");

        MeshFilter sourceFilter = source.GetComponent<MeshFilter>();
        MeshRenderer sourceRenderer = source.GetComponent<MeshRenderer>();
        if (sourceFilter == null || sourceFilter.sharedMesh == null)
            throw new InvalidOperationException("The selected object needs a MeshFilter with a mesh.");
        if (sourceRenderer == null)
            throw new InvalidOperationException("The selected object needs a MeshRenderer.");
        if (!sourceFilter.sharedMesh.isReadable)
            throw new InvalidOperationException("The source mesh is not readable. Enable Read/Write in its model import settings.");
        if (!xAxis && !yAxis && !zAxis)
            throw new InvalidOperationException("Enable at least one fracture axis.");

        Vector3 scaleToCheck = source.transform.parent != null
            ? source.transform.parent.lossyScale
            : source.transform.lossyScale;
        if (!Mathf.Approximately(scaleToCheck.x, scaleToCheck.y) ||
            !Mathf.Approximately(scaleToCheck.x, scaleToCheck.z))
            throw new InvalidOperationException("Open Fracture requires a uniformly scaled parent. Apply or fix the nonuniform parent scale first.");

        string objectFolder = CreateUniqueFolder(outputFolder, SanitizeName(source.name));
        string meshFolder = CreateUniqueFolder(objectFolder, "Meshes");
        string outputPath = meshFolder;

        Transform containerParent = source.transform.parent;
        bool parentToSource = containerParent == null;
        if (parentToSource)
            containerParent = source.transform;

        GameObject fragmentRoot = new GameObject(source.name + "Fragments");
        Undo.RegisterCreatedObjectUndo(fragmentRoot, "Create Open Fracture Container");
        fragmentRoot.transform.SetParent(containerParent, false);
        if (parentToSource)
        {
            fragmentRoot.transform.localPosition = Vector3.zero;
            fragmentRoot.transform.localRotation = Quaternion.identity;
        }
        else
        {
            fragmentRoot.transform.position = source.transform.position;
            fragmentRoot.transform.rotation = source.transform.rotation;
        }
        fragmentRoot.transform.localScale = Vector3.one;

        GameObject temporarySource = new GameObject(source.name + "_FractureSource");
        GameObject template = null;
        try
        {
            temporarySource.hideFlags = HideFlags.HideAndDontSave;
            temporarySource.tag = source.tag;
            temporarySource.transform.position = source.transform.position;
            temporarySource.transform.rotation = source.transform.rotation;
            temporarySource.transform.localScale = parentToSource ? Vector3.one : source.transform.localScale;

            temporarySource.AddComponent<MeshFilter>().sharedMesh = sourceFilter.sharedMesh;
            temporarySource.AddComponent<MeshRenderer>().sharedMaterials = sourceRenderer.sharedMaterials;
            var sourceBody = temporarySource.AddComponent<Rigidbody>();
            if (source.TryGetComponent(out Rigidbody originalBody))
                sourceBody.mass = Mathf.Max(0.001f, originalBody.mass);

            Collider originalCollider = source.GetComponent<Collider>();
            Collider fractureCollider;
            if (originalCollider is MeshCollider originalMeshCollider)
            {
                var meshCollider = temporarySource.AddComponent<MeshCollider>();
                meshCollider.sharedMesh = originalMeshCollider.sharedMesh != null ? originalMeshCollider.sharedMesh : sourceFilter.sharedMesh;
                meshCollider.sharedMaterial = originalMeshCollider.sharedMaterial;
                meshCollider.isTrigger = originalMeshCollider.isTrigger;
                meshCollider.convex = true;
                fractureCollider = meshCollider;
            }
            else
            {
                var boxCollider = temporarySource.AddComponent<BoxCollider>();
                if (originalCollider != null)
                {
                    boxCollider.sharedMaterial = originalCollider.sharedMaterial;
                    boxCollider.isTrigger = originalCollider.isTrigger;
                }
                fractureCollider = boxCollider;
            }

            template = new GameObject("FragmentTemplate");
            template.hideFlags = HideFlags.HideAndDontSave;
            template.tag = source.tag;
            template.AddComponent<MeshFilter>();
            var templateRenderer = template.AddComponent<MeshRenderer>();
            Material exterior = sourceRenderer.sharedMaterial;
            templateRenderer.sharedMaterials = new[] { exterior, insideMaterial != null ? insideMaterial : exterior };

            var templateCollider = template.AddComponent<MeshCollider>();
            templateCollider.convex = true;
            templateCollider.sharedMaterial = fractureCollider.sharedMaterial;
            templateCollider.isTrigger = fractureCollider.isTrigger;

            var templateBody = template.AddComponent<Rigidbody>();
            templateBody.constraints = RigidbodyConstraints.FreezeAll;
            templateBody.useGravity = true;
            var unfreeze = template.AddComponent<UnfreezeFragment>();
            unfreeze.unfreezeAll = true;
            unfreeze.triggerOptions = new TriggerOptions
            {
                triggerType = TriggerType.Collision,
                minimumCollisionForce = 0f,
                filterCollisionsByTag = false
            };

            var options = new FractureOptions
            {
                fragmentCount = fragmentCount,
                xAxis = xAxis,
                yAxis = yAxis,
                zAxis = zAxis,
                detectFloatingFragments = detectFloatingFragments,
                asynchronous = false,
                insideMaterial = insideMaterial != null ? insideMaterial : exterior,
                textureScale = Vector2.one,
                textureOffset = Vector2.zero
            };

            Fragmenter.Fracture(temporarySource, options, template, fragmentRoot.transform, true, outputPath);
        }
        catch
        {
            Undo.DestroyObjectImmediate(fragmentRoot);
            throw;
        }
        finally
        {
            DestroyImmediate(temporarySource);
            if (template != null)
                DestroyImmediate(template);
        }

        fragmentRoot.SetActive(false);
        string prefabPath = AssetDatabase.GenerateUniqueAssetPath($"{objectFolder}/{SanitizeName(source.name)}Fragments.prefab");
        PrefabUtility.SaveAsPrefabAsset(fragmentRoot, prefabPath);
        EditorUtility.SetDirty(fragmentRoot);
        Selection.activeGameObject = fragmentRoot;
    }

    private static string CreateUniqueFolder(string parent, string desiredName)
    {
        string candidate = $"{parent}/{desiredName}";
        int suffix = 1;
        while (AssetDatabase.IsValidFolder(candidate))
            candidate = $"{parent}/{desiredName}_{suffix++:00}";
        AssetDatabase.CreateFolder(parent, candidate.Substring(parent.Length + 1));
        return candidate;
    }

    private static void EnsureAssetFolder(string folder)
    {
        if (!IsValidAssetFolderPath(folder))
            throw new InvalidOperationException("Output Folder must be a project path beginning with Assets/.");

        if (AssetDatabase.IsValidFolder(folder))
            return;

        string[] parts = folder.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static bool IsValidAssetFolderPath(string path)
    {
        return !string.IsNullOrWhiteSpace(path) &&
               (path == "Assets" || path.StartsWith("Assets/", StringComparison.Ordinal)) &&
               !path.Contains("\\");
    }

    private static string SanitizeName(string value)
    {
        foreach (char invalid in System.IO.Path.GetInvalidFileNameChars())
            value = value.Replace(invalid, '_');
        return string.IsNullOrWhiteSpace(value) ? "FracturedObject" : value;
    }
}
