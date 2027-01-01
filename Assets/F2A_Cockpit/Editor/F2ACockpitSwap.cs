using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

// Puts the new F-2 cockpit (and the new pilot, if it is in the package) into this project, step by step.
// Every file that is replaced is first copied to F2A_Cockpit_Backup next to the Assets folder.
public static class F2ACockpitSwap
{
    private const string Package = "Assets/F2A_Cockpit/";
    private const string NewModel = Package + "F2A_Cockpit.fbx";
    private const string OldModelId = "277bd2383f6129c43a5db2600498245c";
    private const string NewPilot = Package + "Pilot/";
    private const string OldPilot = "Assets/SourceFiles/Models/Pilot/";
    private const string Backup = "F2A_Cockpit_Backup/";
    private const string AddedList = Backup + "added files.txt";
    private const string CockpitName = "F-2-cockpit";
    private const string SeatStraps = "F-2-seat-straps";
    private const string KnownPart = "VR_Central_Backplate.001";
    private const string PilotBody = "Pilot Body";
    private const string GrabEnding = "_Grab";
    private const string StickCollar = "Side_Stick_Collar";
    private const string KnobBar = "Knob_Pointer";
    private const string KnobScript = "CockpitKnob";
    private const string LightsPrefab = Package + "F2A_Cockpit_Lights.prefab";
    private const string LightsName = "Cockpit Lights";
    private const string FeedbackPrefab = Package + "F2A_Cockpit_Feedback.prefab";
    private const string FeedbackName = "Cockpit Feedback";
    private const string FeedbackScript = "F2ControlFeedback";
    private const string NoOldFiles = "The new cockpit is still in the project, because its old file is not saved on this computer. Go back with Git instead.";
    private const float LowerShouldersBy = 0.09f;
    // Shapes that the project's tools cut out of the models and write into these folders.
    private static readonly string[] GeneratedFolders = { "Assets/SourceFiles/Models/Generated", OldPilot, "Assets/SourceFiles/Models/PilotHands" };
    private static readonly string[] PilotFiles = { "Pilot.fbx", "Pilot.png", "Pilot_Normal.png", "Pilot_MaskMap.png" };
    private static readonly string[] OldCopies = { "Side_Stick", "Throttle_Lever", "Landing_Gear_Handle", "Ejection_Safety_Lever" };

    // The aircraft file is found by its Unity id, because it does not lie in the same folder on every branch of the project.
    private static string OldModel => NowAt(OldModelId) ?? "Assets/Prefabs/F2_with_interactive_cockpit.fbx";

    [MenuItem("Tools/F-2 Cockpit/All Steps For The Open Scene", false, 0)]
    public static void DoAllSteps()
    {
        if (!IsReady() || !HasCockpit() || !MaySave())
            return;
        // In the second scene the files are in already, then only step 3 is left to do. A project without a pilot needs no step 2.
        bool needsModel = !IsSame(NewModel, OldModel);
        bool needsPilot = File.Exists(OldPilot + "Pilot.fbx") && PilotFiles.Any(file => !IsSame(NewPilot + file, OldPilot + file));
        if (!MayReplace(needsModel, needsPilot))
        {
            needsModel &= !HasNewModel();
            needsPilot &= !HasNewPilot();
        }
        if ((!needsModel || ReplaceModelFile()) && (!needsPilot || ReplacePilotFiles()))
            Refresh();
    }

    // The new cockpit is in the project already, but some of its files are not the ones of the package. Either the package is
    // newer now, or somebody has worked on these files. Only the user knows.
    private static bool MayReplace(bool needsModel, bool needsPilot)
    {
        var changed = new List<string>();
        if (needsModel && HasNewModel())
            changed.Add(OldModel);
        if (needsPilot && HasNewPilot())
            changed.AddRange(PilotFiles.Select(file => OldPilot + file).Where(file => File.Exists(file) && !IsSame(NewPilot + Path.GetFileName(file), file)));
        return changed.Count == 0 || Application.isBatchMode || EditorUtility.DisplayDialog("Replace files of the new cockpit?",
            "These files are not the same as in the package:\n\n" + string.Join("\n", changed) + "\n\nHave you just imported a newer package? Then choose Replace.\nHave you changed these files yourself? Then choose Keep Mine.\n\nIf you replace them, copies of them are kept in a folder next to Assets.", "Replace", "Keep Mine");
    }

    [MenuItem("Tools/F-2 Cockpit/1. Replace The Model File", false, 1)]
    public static void ReplaceModel()
    {
        if (!IsPlaying() && ReplaceModelFile())
            OfferRefresh("The new cockpit is in place. For the new pilot run step 2 as well.");
    }

    private static bool ReplaceModelFile()
    {
        if (!IsThere(OldModel, NewModel))
            return false;
        PutAsideOutdatedCopies();
        SaveShapes();
        Replace(NewModel, OldModel);
        var importer = (ModelImporter)AssetImporter.GetAtPath(OldModel);
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { Package + "Materials" }))
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), material);
        }
        importer.SaveAndReimport();
        Debug.Log($"New cockpit is in {OldModel}. Open each scene with the cockpit and run step 3 (step 2 first, if you also want the new pilot). Keep the folder {Package}: the materials, the textures and the Undo menu are in it.");
        return true;
    }

    [MenuItem("Tools/F-2 Cockpit/2. Replace The Pilot Files", false, 2)]
    public static void ReplacePilot()
    {
        if (!IsPlaying() && ReplacePilotFiles())
            OfferRefresh("The new pilot is in place.");
    }

    private static bool ReplacePilotFiles()
    {
        if (!IsThere(PilotFiles.Select(file => NewPilot + file).Prepend(OldPilot + "Pilot.fbx").ToArray()))
            return false;
        AssetDatabase.SaveAssets();
        PutAsideOutdatedCopies();
        SaveShapes();
        foreach (string file in PilotFiles)
            Replace(NewPilot + file, OldPilot + file);
        foreach (string file in PilotFiles.Where(f => f.EndsWith(".png")))
        {
            var from = (TextureImporter)AssetImporter.GetAtPath(NewPilot + file);
            var to = (TextureImporter)AssetImporter.GetAtPath(OldPilot + file);
            var settings = new TextureImporterSettings();
            from.ReadTextureSettings(settings);
            to.SetTextureSettings(settings);
            to.maxTextureSize = from.maxTextureSize;
            to.textureCompression = from.textureCompression;
            to.SaveAndReimport();
        }
        var material = AssetDatabase.LoadAssetAtPath<Material>(OldPilot + "Pilot.mat");
        var newMaterial = AssetDatabase.LoadAssetAtPath<Material>(NewPilot + "F2_Pilot.mat");
        if (material != null && newMaterial != null)
        {
            Save(OldPilot + "Pilot.mat");
            material.shader = newMaterial.shader;
            material.CopyPropertiesFromMaterial(newMaterial);
            foreach (var (property, file) in new[] { ("_BaseColorMap", "Pilot.png"), ("_NormalMap", "Pilot_Normal.png"), ("_MaskMap", "Pilot_MaskMap.png") })
                material.SetTexture(property, AssetDatabase.LoadAssetAtPath<Texture2D>(OldPilot + file));
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
        }
        Debug.Log("New pilot files are in place. Run step 3 in each scene to seat the new pilot.");
        return true;
    }

    // Until step 3 has run, the open scene is half old and half new and looks broken. Nobody should press Play in that state.
    private static void OfferRefresh(string done)
    {
        if (Application.isBatchMode || FindKnownPart() == null)
            return;
        if (EditorUtility.DisplayDialog("F-2 cockpit", done + "\n\nThe open scene looks broken until step 3 has run.", "Run step 3 now", "Later"))
            RefreshOpenScene();
        else
            Debug.LogWarning("Do not press Play in this scene before step 3 has run");
    }

    // Says why nothing happened, in a place where it cannot be overlooked.
    private static bool No(string why)
    {
        Debug.LogWarning(why);
        if (!Application.isBatchMode)
            EditorUtility.DisplayDialog("F-2 cockpit", why, "OK");
        return false;
    }

    private static bool IsPlaying() => EditorApplication.isPlayingOrWillChangePlaymode && !No("Stop play mode first, then run this step again");

    private static bool IsReady()
    {
        if (IsPlaying())
            return false;
        if (PrefabStageUtility.GetCurrentPrefabStage() != null)
            return No("A prefab is open. Go back to the scene first, then run this step again");
        return SceneManager.sceneCount == 1 || No("Several scenes are open. Open only the one that should be refreshed");
    }

    private static Transform FindKnownPart() => UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == KnownPart);

    private static bool HasCockpit() => FindKnownPart() != null || No($"No cockpit in {SceneManager.GetActiveScene().name}. Open a scene that has the cockpit, then run this step again");

    // As in the project's own scene tools: own changes are saved first, so that "reopen without saving" loses nothing.
    private static bool MaySave() => Application.isBatchMode || EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo() || No("You chose Cancel, so this step did not run");

    // The new model has the belts as a part of their own. The new pilot has about 54,000 points, the old one less than 5,000.
    private static bool HasNewModel()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(OldModel);
        return model != null && model.GetComponentsInChildren<Transform>(true).Any(t => t.name == SeatStraps);
    }

    private static bool HasNewPilot() => AssetDatabase.LoadAllAssetsAtPath(OldPilot + "Pilot.fbx").OfType<Mesh>().Any(mesh => mesh.vertexCount > 20000);

    [MenuItem("Tools/F-2 Cockpit/3. Refresh The Open Scene", false, 3)]
    public static void RefreshOpenScene()
    {
        if (IsReady() && HasCockpit() && MaySave())
            Refresh();
    }

    private static void Refresh()
    {
        Scene scene = SceneManager.GetActiveScene();
        Transform known = FindKnownPart();

        // Only what the scene already has is set up again: a scene that is played with the mouse gets no VR controls and no pilot.
        Transform model = known.parent;
        string source = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(known.gameObject);
        if (source != OldModel)
        {
            No($"The cockpit in {scene.name} comes from '{source}', not from {OldModel}. That file was not replaced, so nothing was changed here");
            return;
        }
        bool isNew = HasNewModel();
        bool hasVrControls = model.GetComponentsInChildren<MonoBehaviour>(true).Any(IsVrControl);
        bool hasPilot = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(t => t.name == PilotBody);

        // Helpers of knobs that only the new cockpit has, and the collar of its stick: after "Undo" they would stay behind without their part.
        var names = new HashSet<string>(model.GetComponentsInChildren<Transform>(true).Select(t => t.name));
        foreach (Transform child in model.Cast<Transform>().ToArray())
        {
            bool lostKnob = child.name.StartsWith("VR_") && child.name.EndsWith(GrabEnding) && !names.Contains(child.name.Substring(0, child.name.Length - GrabEnding.Length)) && HasNoKnob(child);
            if (!lostKnob && child.name != StickCollar || !PrefabUtility.IsAddedGameObjectOverride(child.gameObject))
                continue;
            if (lostKnob)
                Debug.Log($"{child.name} was removed, because its knob is not in this cockpit");
            UnityEngine.Object.DestroyImmediate(child.gameObject);
        }
        // The setup tool cut the levers out of the old mesh and added them as extra objects. The new model brings its own.
        foreach (Transform child in model.Cast<Transform>().ToArray())
        {
            if (OldCopies.Contains(child.name) && PrefabUtility.IsAddedGameObjectOverride(child.gameObject))
                UnityEngine.Object.DestroyImmediate(child.gameObject);
        }
        if (model.Find(CockpitName) is Transform cockpit && cockpit.TryGetComponent(out MeshFilter filter))
            PrefabUtility.RevertPropertyOverride(new SerializedObject(filter).FindProperty("m_Mesh"), InteractionMode.AutomatedAction);

        F2CockpitLights lights = AddLights(model, isNew);
        if (hasVrControls && lights != null)
            ConnectLightKnobs(model, lights);
        if (hasVrControls)
            Run("CockpitInteractionSetup", "SetUp", new object[] { null });
        AddFeedback(model, isNew && hasVrControls);
        if (hasPilot)
        {
            Run("PilotBodyInstaller", "Install", new object[] { scene });
            LowerShoulders();
        }
        DrawNewShapes();
        // The new knobs have their own small mark. The bar that the setup tool puts on the old ones would stick out at their side.
        foreach (Transform bar in model.GetComponentsInChildren<Transform>(true).Where(t => t.name == KnobBar))
            bar.gameObject.SetActive(!isNew);
        // The pilot wears the belts. The ones lying on the empty seat would go through the body.
        if (model.Find(SeatStraps) is Transform straps)
            straps.gameObject.SetActive(!UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Any(s => s.sharedMesh != null && s.sharedMesh.name.StartsWith("Pilot")));
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"{scene.name} uses the {(isNew ? "new" : "old")} cockpit (VR controls {(hasVrControls ? "set up again" : "not used here")}, pilot {(hasPilot ? "seated again" : "not used here")}). Look at it, then save the scene.");
    }

    // The project seats the body so that the camera is lower than the pilot's eyes. A player who looks down would then see
    // the life vest from inside. The new pilot sits lower in the back. Hips and legs stay where they are.
    private static void LowerShoulders()
    {
        if (!HasNewPilot())
            return;
        foreach (MonoBehaviour body in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c != null && c.GetType().Name == "CockpitPilotBody"))
        {
            Transform Bone(string field) => body.GetType().GetField(field)?.GetValue(body) as Transform;
            Transform rig = Bone("rig");
            // Only the two lower bones move, so that all layers on the shoulders go down together.
            Transform[] back = new[] { Bone("spine"), Bone("chest") }.Where(b => b != null).Distinct().ToArray();
            foreach (Transform bone in back.Where(b => rig != null))
            {
                bone.position -= rig.up * (LowerShouldersBy / back.Length);
                PrefabUtility.RecordPrefabInstancePropertyModifications(bone);
            }
        }
    }

    private static bool HasNoKnob(Transform grab)
    {
        MonoBehaviour control = grab.GetComponents<MonoBehaviour>().FirstOrDefault(c => c != null && c.GetType().Name == KnobScript);
        return control != null && !IsSet(control, "knob");
    }

    private static bool IsSet(MonoBehaviour script, string field) => script.GetType().GetField(field)?.GetValue(script) as UnityEngine.Object;

    private static bool IsVrControl(MonoBehaviour component)
    {
        for (Type type = component != null ? component.GetType() : null; type != null; type = type.BaseType)
        {
            if (type.Name == "XRBaseInteractable")
                return true;
        }
        return false;
    }

    // The lamps are one object below the model. Everything is off at first, so the scene looks as before.
    private static F2CockpitLights AddLights(Transform model, bool isNew)
    {
        F2CockpitLights found = model.GetComponentInChildren<F2CockpitLights>(true);
        Transform there = found != null ? found.transform : null;
        if (there != null && !isNew)
            UnityEngine.Object.DestroyImmediate(there.gameObject);
        if (!isNew)
            return null;
        if (there == null)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LightsPrefab);
            there = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, model)).transform;
            there.name = LightsName;
        }
        var lights = there.GetComponent<F2CockpitLights>();
        if (lights.enabled)
        {
            // Off and on once: it looks for its parts again, because the model may be another one now.
            lights.enabled = false;
            lights.enabled = true;
        }
        return lights;
    }

    // Glow and name labels for the hands, one object below the model. A scene without VR controls does not need it.
    private static void AddFeedback(Transform model, bool isWanted)
    {
        MonoBehaviour found = model.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(IsFeedback);
        if (found != null && !isWanted)
            UnityEngine.Object.DestroyImmediate(found.gameObject);
        if (found != null || !isWanted)
            return;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FeedbackPrefab);
        // Its script is only there together with the XR Interaction Toolkit.
        if (prefab == null || !prefab.GetComponents<MonoBehaviour>().Any(IsFeedback))
        {
            Debug.LogWarning("Glow and name labels need the package XR Interaction Toolkit 3 or newer, so they were left out");
            return;
        }
        var added = (GameObject)PrefabUtility.InstantiatePrefab(prefab, model);
        added.name = FeedbackName;
        added.layer = model.gameObject.layer;
    }

    private static bool IsFeedback(MonoBehaviour component) => component != null && component.GetType().Name == FeedbackScript;

    // The project's setup tool does not know the five knobs of the lighting panel. They get a copy of a knob that already works.
    private static void ConnectLightKnobs(Transform model, F2CockpitLights lights)
    {
        var knobs = new (string part, UnityAction<int> turn)[]
        {
            ("VR_RightConsole_Light_Primary_Consoles_Knob", lights.TurnPrimaryConsoles),
            ("VR_RightConsole_Light_Primary_Inst_Pnl_Knob", lights.TurnPrimaryInstrumentPanel),
            ("VR_RightConsole_Light_Primary_DED_Knob", lights.TurnDataEntryDisplay),
            ("VR_RightConsole_Light_Flood_Consoles_Knob", lights.TurnFloodConsoles),
            ("VR_RightConsole_Light_Flood_Inst_Pnl_Knob", lights.TurnFloodInstrumentPanel)
        };
        MonoBehaviour working = model.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(c => c != null && c.GetType().Name == KnobScript && IsSet(c, "knob") && IsSet(c, "feel"));
        if (working == null)
        {
            Debug.LogWarning("No knob is set up in this scene yet. Run this step once more to connect the knobs of the lighting panel");
            return;
        }
        foreach (var (part, turn) in knobs)
        {
            Transform knob = model.Find(part);
            if (knob == null)
                continue;
            Transform there = model.Find(part + GrabEnding);
            bool isNew = there == null;
            GameObject grab = isNew ? UnityEngine.Object.Instantiate(working.gameObject, model) : there.gameObject;
            Component control = grab.GetComponent(working.GetType());
            var fields = new SerializedObject(control);
            if (isNew)
            {
                grab.name = part + GrabEnding;
                var box = grab.GetComponent<BoxCollider>();
                box.center = new Vector3(0f, 0f, 0.006f);
                box.size = new Vector3(0.018f, 0.018f, 0.024f);
                fields.FindProperty("rotary").objectReferenceValue = null;
            }
            // Also when it was there: after "Undo" it has lost its knob, and the new model brings the knob back.
            grab.transform.SetPositionAndRotation(knob.position, knob.rotation);
            fields.FindProperty("knob").objectReferenceValue = knob;
            fields.ApplyModifiedPropertiesWithoutUndo();

            // A new one forgets what the copied knob did. One that was there keeps its connections, only the ones to deleted objects go.
            var onStep = (UnityEvent<int>)control.GetType().GetField("onStep").GetValue(control);
            bool connected = false;
            for (int i = onStep.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                UnityEngine.Object target = onStep.GetPersistentTarget(i);
                if (isNew || target == null)
                    UnityEventTools.RemovePersistentListener(onStep, i);
                else if (target == lights)
                    connected = true;
            }
            if (!connected)
                UnityEventTools.AddPersistentListener(onStep, turn);
            EditorUtility.SetDirty(control);
        }
        object feel = working.GetType().GetField("feel").GetValue(working);
        lights.degreesPerClick = (float)feel.GetType().GetField("stepAngle").GetValue(feel);
        PrefabUtility.RecordPrefabInstancePropertyModifications(lights);
    }

    [MenuItem("Tools/F-2 Cockpit/Cockpit Lights On Or Off", false, 20)]
    public static void SwitchLights()
    {
        F2CockpitLights[] all = UnityEngine.Object.FindObjectsByType<F2CockpitLights>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (all.Length == 0)
        {
            Debug.LogWarning("No cockpit lights in this scene. " + WhatIsMissing);
            return;
        }
        bool on = all.All(l => !l.isActiveAndEnabled || l.primaryConsoles + l.primaryInstrumentPanel + l.floodConsoles + l.floodInstrumentPanel + l.utilityLeft + l.utilityRight == 0f);
        foreach (F2CockpitLights lights in all)
        {
            Undo.RecordObjects(new UnityEngine.Object[] { lights, lights.gameObject }, "Cockpit lights");
            if (on)
            {
                lights.gameObject.SetActive(true);
                lights.enabled = true;
            }
            lights.SetAll(on ? 0.7f : 0f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(lights);
            PrefabUtility.RecordPrefabInstancePropertyModifications(lights.gameObject);
        }
        Debug.Log($"Cockpit lights are {(on ? "on" : "off")}. The sliders are in the object '{LightsName}' inside the aircraft, also the ones of the two reading lights{OnlyNow}");
    }

    [MenuItem("Tools/F-2 Cockpit/Name Labels On Or Off", false, 21)]
    public static void SwitchNames() => SwitchFeedback("showNames", "Name labels");

    [MenuItem("Tools/F-2 Cockpit/Control Glow On Or Off", false, 22)]
    public static void SwitchGlow() => SwitchFeedback("showGlow", "Glow of the controls");

    private static void SwitchFeedback(string field, string words)
    {
        MonoBehaviour[] all = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(IsFeedback).ToArray();
        if (all.Length == 0)
        {
            Debug.LogWarning("No glow and no name labels in this scene. They belong to the VR controls of the new cockpit. " + WhatIsMissing);
            return;
        }
        var fields = new SerializedObject(all);
        SerializedProperty property = fields.FindProperty(field);
        bool on = property.hasMultipleDifferentValues || !property.boolValue;
        property.boolValue = on;
        fields.ApplyModifiedProperties();
        Debug.Log($"{words}: {(on ? "on" : "off")}. The settings are in the object '{FeedbackName}' inside the aircraft{OnlyNow}");
    }

    private static string WhatIsMissing => HasNewModel() ? "Run step 3 in a scene that has the cockpit" : "The new cockpit is not in place yet: use All Steps For The Open Scene first";

    private static string OnlyNow => Application.isPlaying ? ". Unity forgets this when you stop Play: use the menu again after that and save the scene" : "";

    [MenuItem("Tools/F-2 Cockpit/Undo: Put The Old Files Back", false, 40)]
    public static void PutBack()
    {
        if (IsPlaying())
            return;
        if (!Directory.Exists(Backup))
        {
            No(IsSame(NewModel, OldModel) ? NoOldFiles : "Nothing was replaced yet, or the old files are already back");
            return;
        }
        if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Put the old files back?", "What is in the project now is kept in a folder next to Assets.", "Put back", "Cancel"))
            return;
        if (!MaySave())
            return;
        string[] added = File.Exists(AddedList) ? File.ReadAllLines(AddedList) : new string[0];
        // Finder and Explorer leave their own files in folders that somebody looks at. An older version of this menu also saved files that it had added itself.
        string[] saved = Directory.GetFiles(Backup, "*", SearchOption.AllDirectories).Select(file => file.Replace('\\', '/'))
            .Where(file => file.StartsWith(Backup + "Assets/") && !IsForeign(Path.GetFileName(file)) && !added.Any(own => file == Backup + own || file == Backup + own + ".meta")).ToArray();
        string now = $"F2A_Cockpit_Before_Undo {DateTime.Now:yyyy-MM-dd HH-mm-ss}/";
        foreach (string place in saved.Select(PlaceOf).Concat(added).Where(File.Exists))
            Copy(place, now + place);
        foreach (string file in saved)
            Copy(file, PlaceOf(file));
        foreach (string file in added)
            AssetDatabase.DeleteAsset(file);
        File.Delete(AddedList);
        // The copies have done their work. If they stayed, a later Undo would bring back this old state over newer work.
        if (saved.All(file => IsSame(file, PlaceOf(file))))
            Directory.Delete(Backup, true);
        AssetDatabase.Refresh();
        if (IsSame(NewModel, OldModel))
        {
            No(NoOldFiles);
            return;
        }
        Debug.Log("The old files are back. Run step 3 in every scene that was saved with the new cockpit, also in the open one, then save it.");
        OfferRefresh("The old files are back. Run step 3 in every scene that was saved with the new cockpit.");
    }

    private static bool IsForeign(string name) => name.StartsWith(".") || name.EndsWith("~") || name == "Thumbs.db" || name == "desktop.ini";

    // The project's tools write new shapes into mesh files that already exist. Unity goes on drawing the old shape
    // (or nothing) until the points are set once more, even after the scene is saved and opened again.
    private static void DrawNewShapes()
    {
        var skins = UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(s => s.sharedMesh);
        var parts = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(f => f.sharedMesh);
        foreach (Mesh mesh in skins.Concat(parts).Where(m => m != null).Distinct())
        {
            string path = AssetDatabase.GetAssetPath(mesh);
            if (!path.StartsWith("Assets/SourceFiles/Models/") || !path.EndsWith(".asset"))
                continue;
            mesh.vertices = mesh.vertices;
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);
        }
    }

    private static void Replace(string from, string to)
    {
        bool addedByThisTool = File.Exists(AddedList) && File.ReadAllLines(AddedList).Contains(to);
        bool isNew = !File.Exists(to) && !addedByThisTool;
        if (File.Exists(to) && !Same(from, to))
        {
            Save(to, addedByThisTool);
            Save(to + ".meta", addedByThisTool);
        }
        Copy(from, to);
        if (isNew)
        {
            Directory.CreateDirectory(Backup);
            File.AppendAllText(AddedList, to + "\n");
        }
        AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceUpdate);
    }

    private static bool IsThere(params string[] files)
    {
        string missing = files.FirstOrDefault(file => !File.Exists(file));
        return missing == null || No($"{missing} is not in this project, so this step replaced nothing" + (missing.StartsWith(Package) ? ". Import the whole package first" : ""));
    }

    // Before the project's own tools can write the new shapes into these files.
    private static void SaveShapes()
    {
        foreach (string file in GeneratedFolders.Where(Directory.Exists).SelectMany(f => Directory.GetFiles(f, "*.asset")))
            Save(file.Replace('\\', '/'));
    }

    private static bool IsSame(string a, string b) => File.Exists(a) && File.Exists(b) && Same(a, b);

    private static bool Same(string a, string b) => new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));

    // A copy that breaks off never gets the name of a finished one.
    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        File.Copy(from, to + ".part~", true);
        File.Delete(to);
        File.Move(to + ".part~", to);
    }

    // Where a saved file belongs. If the project's file has moved to another folder since then, that is its new place.
    private static string PlaceOf(string savedFile)
    {
        string file = savedFile.Replace('\\', '/');
        string ending = file.EndsWith(".meta") ? ".meta" : "";
        string asset = file.Substring(0, file.Length - ending.Length);
        string id = File.Exists(asset + ".meta") ? File.ReadLines(asset + ".meta").FirstOrDefault(line => line.StartsWith("guid: "))?.Substring(6).Trim() : null;
        return (NowAt(id) ?? asset.Substring(Backup.Length)) + ending;
    }

    private static string NowAt(string id)
    {
        string path = string.IsNullOrEmpty(id) ? "" : AssetDatabase.GUIDToAssetPath(id);
        return File.Exists(path) ? path : null;
    }

    // The project went back to its old files without the Undo menu, for example with Git, and they have changed since then.
    // The saved copies are out of date now. They are put aside, so that Undo brings back the old files of today.
    private static void PutAsideOutdatedCopies()
    {
        string[] files = PilotFiles.Select(file => OldPilot + file).Append(OldModel).Where(file => File.Exists(file) && File.Exists(Backup + file)).ToArray();
        if (files.All(file => Same(file, Backup + file)) || HasNewModel() || HasNewPilot())
            return;
        string aside = $"F2A_Cockpit_Backup {DateTime.Now:yyyy-MM-dd HH-mm-ss}/";
        string[] added = File.Exists(AddedList) ? File.ReadAllLines(AddedList) : new string[0];
        Directory.Move(Backup.TrimEnd('/'), aside.TrimEnd('/'));
        if (added.Length > 0)
        {
            Directory.CreateDirectory(Backup);
            File.WriteAllLines(AddedList, added);
        }
    }

    // The first copy is the state before the swap. Everything else that is about to be overwritten goes into a folder with the time in
    // its name: newer work, and files that this tool has added (Undo deletes those instead of putting them back).
    private static void Save(string file, bool isAdded = false)
    {
        if (!File.Exists(file))
            return;
        string copy = Backup + file;
        if (isAdded || File.Exists(copy) && !Same(file, copy))
            copy = $"F2A_Cockpit_Backup {DateTime.Now:yyyy-MM-dd HH-mm}/{file}";
        if (!File.Exists(copy) || !Same(file, copy))
            Copy(file, copy);
    }

    // The project's own tools, found by name so that this file also compiles without them.
    private static void Run(string type, string method, object[] arguments)
    {
        MethodInfo tool = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(type)).FirstOrDefault(t => t != null)?.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
        if (tool == null)
        {
            Debug.LogWarning($"{type}.{method} not found, run that tool by hand");
            return;
        }
        tool.Invoke(null, arguments);
    }
}
