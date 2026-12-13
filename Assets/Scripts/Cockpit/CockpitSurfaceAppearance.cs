using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[ExecuteAlways]
[DefaultExecutionOrder(-100)]
public sealed class CockpitSurfaceAppearance : MonoBehaviour
{
    [SerializeField] private Material plastic;
    [SerializeField] private Material paintedMetal;
    [SerializeField] private Material rubber;
    [SerializeField] private Texture2D keyAtlas;

    private readonly Dictionary<MeshRenderer, Material> originalMaterials = new();
    private readonly List<GameObject> overlays = new();
    private readonly List<Mesh> overlayMeshes = new();
    private Material legendMaterial;

    public static Material PickFinish(string name, Material plastic, Material paintedMetal, Material rubber)
    {
        bool mfd = name.StartsWith("VR_MFD_L_", StringComparison.Ordinal) ||
            name.StartsWith("VR_MFD_R_", StringComparison.Ordinal) ||
            name.StartsWith("VR_Lower_MFD_", StringComparison.Ordinal);
        if (name.StartsWith("VR_Central_Key_", StringComparison.Ordinal) ||
            name.StartsWith("VR_Left_Panel_Guarded_01_Actuator", StringComparison.Ordinal) ||
            (mfd && name.Contains("_Button_")))
            return plastic;
        if (name.StartsWith("VR_Central_Round_", StringComparison.Ordinal) ||
            name.StartsWith("VR_Lower_Control_Knob_", StringComparison.Ordinal) ||
            name.StartsWith("VR_Left_Panel_Round_", StringComparison.Ordinal))
            return rubber;
        if (name.StartsWith("VR_Central_Backplate", StringComparison.Ordinal) ||
            name.StartsWith("VR_Lower_Control_Backplate", StringComparison.Ordinal) ||
            name.StartsWith("VR_Left_Panel_Backplate", StringComparison.Ordinal) ||
            name.StartsWith("VR_Left_Panel_Backpatch_", StringComparison.Ordinal) ||
            (mfd && name.Contains("_Backplate")))
            return paintedMetal;
        return null;
    }

    private void OnEnable()
    {
        if (!Application.isPlaying)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += Preview;
#endif
            return;
        }
        Apply();
    }

#if UNITY_EDITOR
    private void Preview()
    {
        if (this != null && isActiveAndEnabled && !Application.isPlaying)
            Apply();
    }
#endif

    private void Apply()
    {
        if (plastic == null || keyAtlas == null)
            return;

        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        foreach (CentralAvionicsControlPanelController panel in root.GetComponentsInChildren<CentralAvionicsControlPanelController>(true))
        {
            Transform aircraft = panel.transform;
            while (aircraft != null && aircraft.name != "F2_with_interactive_cockpit")
                aircraft = aircraft.parent;
            if (aircraft == null || panel.transform.parent == null)
                continue;

            legendMaterial ??= new Material(plastic) { name = "Central Key Legends (shared)", hideFlags = HideFlags.HideAndDontSave };
            legendMaterial.SetColor("_BaseColor", Color.white);
            legendMaterial.SetTexture("_BaseColorMap", keyAtlas);
            legendMaterial.SetFloat("_DoubleSidedEnable", 1f);
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(legendMaterial);
            Transform screen = panel.transform.parent;
            Camera pilot = Camera.main;
            Vector3 faceNormal = screen.forward;
            if (pilot != null && Vector3.Dot(faceNormal, pilot.transform.position - screen.position) < 0f)
                faceNormal = -faceNormal;
            foreach (MeshRenderer renderer in aircraft.GetComponentsInChildren<MeshRenderer>(true))
            {
                string part = renderer.gameObject.name;
                Material finish = PickFinish(part, plastic, paintedMetal, rubber);
                Mesh mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (finish == null || mesh == null || mesh.subMeshCount != 1 || renderer.sharedMaterials.Length != 1)
                    continue;

                if (!originalMaterials.TryAdd(renderer, renderer.sharedMaterial))
                    continue;
                renderer.sharedMaterial = finish;
                if (!part.StartsWith("VR_Central_Key_", StringComparison.Ordinal))
                    continue;

                var button = renderer.GetComponent<CockpitMfdButton>();
                var action = button != null ? button.Action : null;
                if (action == null)
                    action = renderer.GetComponent<CockpitMfdButtonAction>();
                if (action == null)
                    continue;

                int tile = (int)action.Kind - (int)CockpitMfdButtonAction.ActionKind.CentralDigit0;
                if (tile >= 0 && tile < 12)
                    AddLegend(renderer.transform, mesh.bounds, faceNormal, screen.right, screen.up, tile);
            }
        }
    }

    [ContextMenu("Log Generated Key Legends")]
    private void LogGeneratedKeyLegends()
    {
        int active = overlays.FindAll(overlay => overlay != null && overlay.activeInHierarchy).Count;
        Debug.Log($"Central keypad: {active} active overlays out of {overlays.Count} generated (expected 12).", this);
    }

    private void AddLegend(Transform key, Bounds bounds, Vector3 pilotNormal, Vector3 panelRight, Vector3 panelUp, int tile)
    {
        Vector3 normal = DominantAxis(key.InverseTransformDirection(pilotNormal));
        Vector3 right = Vector3.ProjectOnPlane(key.InverseTransformDirection(panelRight), normal).normalized;
        if (right.sqrMagnitude < 0.5f)
            return;
        Vector3 up = Vector3.Cross(normal, right);
        if (Vector3.Dot(up, key.InverseTransformDirection(panelUp)) < 0f)
            up = -up;
        Vector3 size = bounds.extents;
        float width = Extent(size, right) * 0.68f;
        float height = Extent(size, up) * 0.68f;
        if (width <= 0f || height <= 0f)
            return;

        Vector3 center = bounds.center + normal * (Extent(size, normal) + Mathf.Min(width, height) * 0.025f);
        Vector3 x = right * width;
        Vector3 y = up * height;
        float u0 = (tile % 4 + 0.04f) / 4f;
        float u1 = (tile % 4 + 0.96f) / 4f;
        float v0 = 1f - (tile / 4 + 0.96f) / 3f;
        float v1 = 1f - (tile / 4 + 0.04f) / 3f;
        var mesh = new Mesh { name = "Key legend overlay", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = new[] { center - x - y, center + x - y, center + x + y, center - x + y };
        mesh.normals = new[] { normal, normal, normal, normal };
        mesh.uv = new[] { new Vector2(u1, v0), new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1) };
        mesh.triangles = Vector3.Dot(Vector3.Cross(right, up), normal) > 0f
            ? new[] { 0, 2, 1, 0, 3, 2 }
            : new[] { 0, 1, 2, 0, 2, 3 };

        var overlay = new GameObject("Key legend", typeof(MeshFilter), typeof(MeshRenderer));
        overlay.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        overlay.layer = key.gameObject.layer;
        overlay.transform.SetParent(key, false);
        overlay.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = overlay.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = legendMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        overlayMeshes.Add(mesh);
        overlays.Add(overlay);
    }

    private static float Extent(Vector3 extents, Vector3 axis) =>
        extents.x * Mathf.Abs(axis.x) + extents.y * Mathf.Abs(axis.y) + extents.z * Mathf.Abs(axis.z);

    private static Vector3 DominantAxis(Vector3 direction)
    {
        int axis = 0;
        if (Mathf.Abs(direction.y) > Mathf.Abs(direction.x))
            axis = 1;
        if (Mathf.Abs(direction.z) > Mathf.Abs(direction[axis]))
            axis = 2;
        Vector3 result = Vector3.zero;
        result[axis] = Mathf.Sign(direction[axis]);
        return result;
    }

    private void OnDisable()
    {
        foreach (var entry in originalMaterials)
            if (entry.Key != null)
                entry.Key.sharedMaterial = entry.Value;
        originalMaterials.Clear();
        foreach (GameObject overlay in overlays)
            Release(overlay);
        foreach (Mesh mesh in overlayMeshes)
            Release(mesh);
        overlays.Clear();
        overlayMeshes.Clear();
        Release(legendMaterial);
        legendMaterial = null;
    }

    private static void Release(UnityEngine.Object asset)
    {
        if (asset == null)
            return;
        if (Application.isPlaying)
            Destroy(asset);
        else
            DestroyImmediate(asset);
    }
}
