using System.Collections.Generic;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class PilotBodyInstaller
{
    private const string PilotFbx = "Assets/SourceFiles/Models/Pilot/Pilot.fbx";
    private const string PilotTexture = "Assets/SourceFiles/Models/Pilot/Pilot.png";
    private const string PilotMaterial = "Assets/SourceFiles/Models/Pilot/Pilot.mat";
    private const string BodyName = "Pilot Body";

    private static readonly string[] Scenes =
    {
        "Assets/Scenes/Flight_Scene.unity",
        "Assets/Scenes/VR_Cockpit_Test.unity",
        "Assets/Scenes/VR_Flight_Test.unity",
    };

    // Relative to the cockpit model, which the flight scenes scale by 1.11: a 1.78 m pilot there.
    private const float BodyScale = 0.855f;
    private const float ThighRise = 12f;
    private const float ArmDrop = 0.85f;
    private static readonly Vector3 EyeFromHead = new Vector3(0f, 0.09f, 0.1f);

    private static readonly Dictionary<string, float> SeatedPose = new Dictionary<string, float>
    {
        { "Spine Front-Back", 0.1f },
        { "Chest Front-Back", 0.05f },
        { "Left Upper Leg Front-Back", -1f },
        { "Right Upper Leg Front-Back", -1f },
        { "Left Upper Leg In-Out", 0.15f },
        { "Right Upper Leg In-Out", 0.15f },
        { "Left Lower Leg Stretch", -0.4f },
        { "Right Lower Leg Stretch", -0.4f },
        { "Left Foot Up-Down", 0.2f },
        { "Right Foot Up-Down", 0.2f },
        { "Left Arm Down-Up", -0.5f },
        { "Right Arm Down-Up", -0.5f },
        { "Left Arm Front-Back", -0.3f },
        { "Right Arm Front-Back", -0.3f },
        { "Left Forearm Stretch", 0.6f },
        { "Right Forearm Stretch", 0.6f },
        { "Left Hand Down-Up", 0.1f },
        { "Right Hand Down-Up", 0.1f },
    };

    [MenuItem("Tools/Cockpit/Seat Pilot Body")]
    public static void InstallAll()
    {
        foreach (string path in Scenes)
        {
            Scene scene = EditorSceneManager.OpenScene(path);
            if (Install(scene) != null)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }
    }

    public static GameObject Install(Scene scene)
    {
        XROrigin origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
        if (origin == null)
        {
            Debug.LogError($"No XR Origin in {scene.name}");
            return null;
        }

        Transform cockpit = origin.transform.parent;
        Transform old = cockpit.Find(BodyName);
        if (old != null)
            Object.DestroyImmediate(old.gameObject);

        var pilot = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PilotFbx), scene);
        pilot.name = BodyName;
        pilot.transform.SetParent(cockpit, false);
        pilot.transform.localScale = Vector3.one * BodyScale;
        var animator = pilot.GetComponent<Animator>();
        pilot.transform.rotation = Quaternion.identity;
        Pose(animator);
        Transform rig = origin.transform;
        pilot.transform.rotation = rig.rotation;
        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        pilot.transform.position += rig.position - (head.position + pilot.transform.rotation * EyeFromHead);

        List<MeshCollider> seat = SeatColliders(cockpit, rig, pilot.transform);
        try
        {
            FitToSeat(pilot, animator, rig, seat);
        }
        finally
        {
            foreach (MeshCollider c in seat)
                Object.DestroyImmediate(c.gameObject);
        }

        Vector3 eyeOffset = rig.InverseTransformPoint(head.position + pilot.transform.rotation * EyeFromHead);
        // The camera sits where the head would be.
        animator.GetBoneTransform(HumanBodyBones.Neck).localScale = Vector3.zero;
        AddBodyIK(pilot, animator, origin);
        Object.DestroyImmediate(animator);
        foreach (SkinnedMeshRenderer skin in pilot.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            skin.sharedMaterial = Material();
            skin.updateWhenOffscreen = true;
        }

        Debug.Log($"Pilot seated in {scene.name}: body eye {eyeOffset:F3} from camera");
        return pilot;
    }

    private static void AddBodyIK(GameObject pilot, Animator animator, XROrigin origin)
    {
        var body = pilot.AddComponent<CockpitPilotBody>();
        body.head = origin.Camera.transform;
        body.rig = origin.transform;
        body.spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        body.chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        body.upperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
        if (body.upperChest == null)
            body.upperChest = body.chest;
        body.neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        body.left = Arm(animator, origin, true);
        body.right = Arm(animator, origin, false);
    }

    private static CockpitPilotBody.Arm Arm(Animator animator, XROrigin origin, bool left)
    {
        string side = left ? "Left" : "Right";
        HumanBodyBones B(string name) => (HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), side + name);
        Transform controller = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == side + " Controller");
        return new CockpitPilotBody.Arm
        {
            upper = animator.GetBoneTransform(B("UpperArm")),
            lower = animator.GetBoneTransform(B("LowerArm")),
            hand = animator.GetBoneTransform(B("Hand")),
            index = new[] { "IndexProximal", "IndexIntermediate", "IndexDistal" }.Select(n => animator.GetBoneTransform(B(n))).Where(t => t != null).ToArray(),
            thumb = new[] { "ThumbProximal", "ThumbIntermediate", "ThumbDistal" }.Select(n => animator.GetBoneTransform(B(n))).Where(t => t != null).ToArray(),
            controller = controller,
            interactor = controller != null ? controller.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(true) : null,
            controllerModel = controller != null ? controller.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == side + " Controller Visual")?.gameObject : null,
        };
    }

    // Leans the body back to the backrest angle, then slides it onto the cushion and against the backrest.
    private static void FitToSeat(GameObject pilot, Animator animator, Transform rig, List<MeshCollider> seat)
    {
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        Vector3 h = rig.InverseTransformPoint(hips.position);
        float? low = Cast(seat, rig, new Vector3(0f, h.y + 0.2f, h.z + 0.45f), Vector3.back);
        float? high = Cast(seat, rig, new Vector3(0f, h.y + 0.5f, h.z + 0.45f), Vector3.back);
        if (low.HasValue && high.HasValue)
        {
            float recline = Mathf.Atan2(low.Value - high.Value, 0.3f) * Mathf.Rad2Deg;
            recline = Mathf.Clamp(recline, 0f, 35f);
            pilot.transform.RotateAround(hips.position, rig.right, -recline);
            foreach (HumanBodyBones leg in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg })
            {
                Transform bone = animator.GetBoneTransform(leg);
                bone.RotateAround(bone.position, rig.right, Mathf.Max(0f, recline - ThighRise));
            }
            foreach (HumanBodyBones arm in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
            {
                Transform bone = animator.GetBoneTransform(arm);
                bone.RotateAround(bone.position, rig.right, recline * ArmDrop);
            }
        }

        var skin = pilot.GetComponentInChildren<SkinnedMeshRenderer>();
        var baked = new Mesh();
        Vector3[] Body()
        {
            skin.BakeMesh(baked, true);
            return baked.vertices.Select(p => rig.InverseTransformPoint(skin.transform.TransformPoint(p))).Where(p => Mathf.Abs(p.x) < 0.12f).ToArray();
        }
        for (int i = 0; i < 8; i++)
        {
            h = rig.InverseTransformPoint(hips.position);
            Vector3 back = Body().Where(p => p.y > h.y + 0.25f && p.y < h.y + 0.45f).OrderBy(p => p.z).First();
            float? rest = Cast(seat, rig, new Vector3(0f, back.y, back.z + 0.45f), Vector3.back);
            float dz = rest.HasValue ? Mathf.Clamp(rest.Value - back.z, -0.1f, 0.1f) : 0f;
            pilot.transform.position += rig.forward * dz;

            h = rig.InverseTransformPoint(hips.position);
            float under = h.z + 0.08f;
            float bottom = Body().Where(p => Mathf.Abs(p.z - under) < 0.04f && p.y < h.y).Min(p => p.y);
            float? cushion = Cast(seat, rig, new Vector3(0f, h.y + 0.2f, under), Vector3.down);
            float dy = cushion.HasValue ? Mathf.Clamp(cushion.Value - bottom, -0.1f, 0.1f) : 0f;
            pilot.transform.position += rig.up * dy;
            if (Mathf.Abs(dz) + Mathf.Abs(dy) < 0.002f)
                break;
        }
        Object.DestroyImmediate(baked);
    }

    private static List<MeshCollider> SeatColliders(Transform cockpit, Transform rig, Transform pilot)
    {
        var colliders = new List<MeshCollider>();
        foreach (MeshFilter filter in cockpit.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || filter.transform.IsChildOf(rig) || filter.transform.IsChildOf(pilot))
                continue;
            var go = new GameObject("SeatProbe") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetPositionAndRotation(filter.transform.position, filter.transform.rotation);
            go.transform.localScale = filter.transform.lossyScale;
            var c = go.AddComponent<MeshCollider>();
            c.sharedMesh = filter.sharedMesh;
            colliders.Add(c);
        }
        Physics.SyncTransforms();
        return colliders;
    }

    // Returns the hit coordinate along the ray axis, in rig space.
    private static float? Cast(List<MeshCollider> colliders, Transform rig, Vector3 local, Vector3 dir)
    {
        var ray = new Ray(rig.TransformPoint(local), rig.TransformDirection(dir));
        float best = float.MaxValue;
        foreach (MeshCollider c in colliders)
        {
            if (c.Raycast(ray, out RaycastHit hit, 2f) && hit.distance < best)
                best = hit.distance;
        }
        if (best == float.MaxValue)
            return null;
        Vector3 p = rig.InverseTransformPoint(ray.GetPoint(best));
        return dir.y != 0f ? p.y : p.z;
    }

    private static void Pose(Animator animator)
    {
        var handler = new HumanPoseHandler(animator.avatar, animator.transform);
        var pose = new HumanPose();
        handler.GetHumanPose(ref pose);
        Vector3 rootPos = animator.transform.position;
        Quaternion rootRot = animator.transform.rotation;
        pose.bodyRotation = Quaternion.identity;
        string[] names = HumanTrait.MuscleName;
        for (int i = 0; i < pose.muscles.Length; i++)
            pose.muscles[i] = SeatedPose.TryGetValue(names[i], out float v) ? v : 0f;
        handler.SetHumanPose(ref pose);
        handler.Dispose();
        animator.transform.SetPositionAndRotation(rootPos, rootRot);
    }

    private static Material Material()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(PilotMaterial);
        if (material != null)
            return material;
        material = new Material(Shader.Find("HDRP/Lit"));
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PilotTexture);
        material.SetTexture("_BaseColorMap", texture);
        material.SetFloat("_Smoothness", 0.25f);
        AssetDatabase.CreateAsset(material, PilotMaterial);
        return material;
    }
}
