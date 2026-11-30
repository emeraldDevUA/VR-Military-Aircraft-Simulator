using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class CockpitMeshSplitter
{
    private class Part
    {
        public string name;
        public string parent;
        public string meshName;
        public Bounds region;
        public int pieces;
        public int triangles;
        public float pivotBand = 0.01f;
        public bool pivotAtTop;
        public Vector3? pivot;
    }

    private const string CockpitName = "F-2-cockpit";
    private const string StickName = "Side_Stick";
    private const string OutputFolder = "Assets/SourceFiles/Models/Generated";
    private const string BodyMeshName = "F2_CockpitBody";
    private const float WeldDistance = 0.00002f;

    private static readonly Part[] Parts =
    {
        new Part { name = StickName, meshName = "F2_SideStick", pieces = 5, triangles = 133,
            region = MinMax(new Vector3(-5.98f, 0.28f, 0.222f), new Vector3(-5.85f, 0.50f, 0.295f)) },
        new Part { name = "Side_Stick_Trigger", parent = StickName, meshName = "F2_SideStickTrigger", pieces = 1, triangles = 6, pivotAtTop = true,
            region = MinMax(new Vector3(-5.9505f, 0.4111f, 0.2474f), new Vector3(-5.9217f, 0.4408f, 0.2614f)) },
        new Part { name = "Side_Stick_Paddle", parent = StickName, meshName = "F2_SideStickPaddle", pieces = 1, triangles = 6, pivot = new Vector3(-5.92279f, 0.35459f, 0.2547f),
            region = MinMax(new Vector3(-5.9326f, 0.3392f, 0.2449f), new Vector3(-5.9153f, 0.3738f, 0.2642f)) },
        new Part { name = "Throttle_Lever", meshName = "F2_ThrottleLever", pieces = 1, triangles = 8,
            region = MinMax(new Vector3(-5.8046f, 0.2169f, -0.4420f), new Vector3(-5.6879f, 0.3406f, -0.3961f)) },
        new Part { name = "Landing_Gear_Handle", meshName = "F2_LandingGearHandle", pieces = 1, triangles = 38, pivot = new Vector3(-6.1015f, 0.3434f, -0.2510f),
            region = MinMax(new Vector3(-6.1057f, 0.3436f, -0.2595f), new Vector3(-6.0590f, 0.4147f, -0.2415f)) },
        new Part { name = "Ejection_Safety_Lever", meshName = "F2_EjectionSafetyLever", pieces = 1, triangles = 18, pivot = new Vector3(-5.965f, 0.318f, -0.2115f),
            region = MinMax(new Vector3(-6.0061f, 0.3028f, -0.2258f), new Vector3(-5.9491f, 0.4272f, -0.1972f)) },
    };

    public static bool SplitParts(Transform model)
    {
        Transform cockpit = model.Find(CockpitName);
        if (cockpit == null || !cockpit.TryGetComponent(out MeshFilter filter) || !cockpit.TryGetComponent(out MeshRenderer renderer))
        {
            Debug.LogWarning($"{CockpitName} not found, no parts split");
            return false;
        }

        MeshFilter imported = PrefabUtility.GetCorrespondingObjectFromOriginalSource(filter);
        Mesh source = imported != null ? imported.sharedMesh : null;
        if (source == null)
        {
            Debug.LogWarning($"{CockpitName} has no imported mesh, no parts split");
            return false;
        }

        Vector3[] inModel = source.vertices.Select(v => model.InverseTransformPoint(cockpit.TransformPoint(v))).ToArray();
        int[] owner = AssignParts(source, inModel, out int[] pieces);
        int[] triangles = new int[Parts.Length];
        foreach (int first in AllTriangles(source).Where((_, i) => i % 3 == 0))
        {
            if (owner[first] >= 0)
                triangles[owner[first]]++;
        }

        bool matches = true;
        for (int p = 0; p < Parts.Length; p++)
        {
            if (pieces[p] == Parts[p].pieces && triangles[p] == Parts[p].triangles)
                continue;
            matches = false;
            Debug.LogWarning($"{Parts[p].name}: expected {Parts[p].pieces} pieces and {Parts[p].triangles} triangles, found {pieces[p]} and {triangles[p]}");
        }
        if (!matches)
        {
            Debug.LogWarning($"{CockpitName} may have changed, so nothing was split");
            return false;
        }

        Directory.CreateDirectory(OutputFolder);
        for (int p = 0; p < Parts.Length; p++)
        {
            int index = p;
            Part part = Parts[p];
            Transform parent = part.parent == null ? model : model.Find(part.parent);
            Transform target = parent.Find(part.name);
            if (target == null)
            {
                target = new GameObject(part.name).transform;
                target.SetParent(parent, false);
            }
            Vector3 pivot = part.pivot ?? Pivot(part, inModel.Where((_, i) => owner[i] == index).ToArray());
            target.localPosition = parent == model ? pivot : pivot - parent.localPosition;
            target.localRotation = Quaternion.identity;
            target.localScale = Vector3.one;

            Mesh mesh = BuildPart(source, i => owner[i] == index, target.worldToLocalMatrix * cockpit.localToWorldMatrix);
            GetOrAdd<MeshFilter>(target.gameObject).sharedMesh = SaveMesh(mesh, part.meshName);
            GetOrAdd<MeshRenderer>(target.gameObject).sharedMaterials = renderer.sharedMaterials;
            target.gameObject.layer = cockpit.gameObject.layer;
            EditorUtility.SetDirty(target.gameObject);
        }

        filter.sharedMesh = SaveMesh(BuildBody(source, i => owner[i] < 0), BodyMeshName);
        PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
        Debug.Log($"Split from {CockpitName}: {string.Join(", ", Parts.Select((part, p) => $"{part.name} {triangles[p]}"))}, body {AllTriangles(filter.sharedMesh).Length / 3} triangles");
        return true;
    }

    private static Bounds MinMax(Vector3 min, Vector3 max)
    {
        var bounds = new Bounds();
        bounds.SetMinMax(min, max);
        return bounds;
    }

    private static int[] AssignParts(Mesh mesh, Vector3[] positions, out int[] pieces)
    {
        int[] parent = Enumerable.Range(0, positions.Length).ToArray();
        int Find(int i)
        {
            while (parent[i] != i)
                i = parent[i] = parent[parent[i]];
            return i;
        }

        var welded = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3Int cell = Vector3Int.RoundToInt(positions[i] / WeldDistance);
            if (welded.TryGetValue(cell, out int first))
                parent[Find(i)] = Find(first);
            else
                welded[cell] = i;
        }

        int[] triangles = AllTriangles(mesh);
        for (int i = 0; i < triangles.Length; i += 3)
        {
            parent[Find(triangles[i + 1])] = Find(triangles[i]);
            parent[Find(triangles[i + 2])] = Find(triangles[i]);
        }

        var bounds = new Dictionary<int, Bounds>();
        foreach (int i in triangles)
        {
            int root = Find(i);
            if (bounds.TryGetValue(root, out Bounds b))
            {
                b.Encapsulate(positions[i]);
                bounds[root] = b;
            }
            else
                bounds[root] = new Bounds(positions[i], Vector3.zero);
        }

        pieces = new int[Parts.Length];
        var ownerOf = new Dictionary<int, int>();
        foreach (KeyValuePair<int, Bounds> piece in bounds)
        {
            int owner = System.Array.FindLastIndex(Parts, p => p.region.Contains(piece.Value.min) && p.region.Contains(piece.Value.max));
            if (owner < 0)
                continue;
            ownerOf[piece.Key] = owner;
            pieces[owner]++;
        }
        return Enumerable.Range(0, positions.Length).Select(i => ownerOf.TryGetValue(Find(i), out int owner) ? owner : -1).ToArray();
    }

    private static Vector3 Pivot(Part part, Vector3[] positions)
    {
        float end = part.pivotAtTop ? positions.Max(v => v.y) : positions.Min(v => v.y);
        Vector3[] band = positions.Where(v => Mathf.Abs(v.y - end) <= part.pivotBand).ToArray();
        var bounds = new Bounds(band[0], Vector3.zero);
        foreach (Vector3 v in band)
            bounds.Encapsulate(v);
        return bounds.center;
    }

    private static Mesh BuildBody(Mesh source, System.Func<int, bool> keep)
    {
        Mesh mesh = Object.Instantiate(source);
        for (int s = 0; s < source.subMeshCount; s++)
            mesh.SetTriangles(Filter(source.GetTriangles(s), keep), s);
        return mesh;
    }

    private static Mesh BuildPart(Mesh source, System.Func<int, bool> keep, Matrix4x4 toPart)
    {
        int[] kept = Enumerable.Range(0, source.vertexCount).Where(keep).ToArray();
        var remap = new Dictionary<int, int>();
        for (int i = 0; i < kept.Length; i++)
            remap[kept[i]] = i;

        var mesh = new Mesh { indexFormat = kept.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        Matrix4x4 normalMatrix = toPart.inverse.transpose;
        Vector3[] vertices = source.vertices;
        Vector3[] normals = source.normals;
        Vector4[] tangents = source.tangents;
        Color32[] colors = source.colors32;

        mesh.vertices = kept.Select(i => toPart.MultiplyPoint3x4(vertices[i])).ToArray();
        if (normals.Length > 0)
            mesh.normals = kept.Select(i => normalMatrix.MultiplyVector(normals[i]).normalized).ToArray();
        if (tangents.Length > 0)
            mesh.tangents = kept.Select(i => TransformTangent(toPart, tangents[i])).ToArray();
        if (colors.Length > 0)
            mesh.colors32 = kept.Select(i => colors[i]).ToArray();

        var uv = new List<Vector4>();
        for (int channel = 0; channel < 8; channel++)
        {
            source.GetUVs(channel, uv);
            if (uv.Count > 0)
                mesh.SetUVs(channel, kept.Select(i => uv[i]).ToList());
        }

        bool flip = toPart.determinant < 0f;
        mesh.subMeshCount = source.subMeshCount;
        for (int s = 0; s < source.subMeshCount; s++)
        {
            int[] triangles = Filter(source.GetTriangles(s), keep).Select(i => remap[i]).ToArray();
            if (flip)
                System.Array.Reverse(triangles);
            mesh.SetTriangles(triangles, s);
        }
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector4 TransformTangent(Matrix4x4 matrix, Vector4 tangent)
    {
        Vector3 direction = matrix.MultiplyVector(tangent).normalized;
        return new Vector4(direction.x, direction.y, direction.z, matrix.determinant < 0f ? -tangent.w : tangent.w);
    }

    private static int[] Filter(int[] triangles, System.Func<int, bool> keep)
    {
        var result = new List<int>(triangles.Length);
        for (int i = 0; i < triangles.Length; i += 3)
        {
            if (!keep(triangles[i]))
                continue;
            result.Add(triangles[i]);
            result.Add(triangles[i + 1]);
            result.Add(triangles[i + 2]);
        }
        return result.ToArray();
    }

    private static int[] AllTriangles(Mesh mesh) => Enumerable.Range(0, mesh.subMeshCount).SelectMany(s => mesh.GetTriangles(s)).ToArray();

    private static Mesh SaveMesh(Mesh mesh, string name)
    {
        mesh.name = name;
        string path = $"{OutputFolder}/{name}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        EditorUtility.CopySerialized(mesh, existing);
        Object.DestroyImmediate(mesh);
        EditorUtility.SetDirty(existing);
        AssetDatabase.SaveAssetIfDirty(existing);
        if (EditorUtility.IsDirty(existing))
            throw new IOException($"{path} could not be saved");
        Resources.UnloadAsset(existing);
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }

    private static T GetOrAdd<T>(GameObject go) where T : Component
    {
        T component = go.GetComponent<T>();
        return component != null ? component : go.AddComponent<T>();
    }
}
