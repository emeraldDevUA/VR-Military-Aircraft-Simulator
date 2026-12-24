using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Editable copy of a skinned mesh's vertices that can be cut along a plane.
public class SkinnedMeshCutter
{
    public readonly List<Vector3> vertices;
    public readonly List<Vector3> normals;
    public readonly List<Vector4> tangents;
    public readonly List<Vector2> uvs;
    public readonly List<BoneWeight> weights;

    public SkinnedMeshCutter(Mesh mesh)
    {
        vertices = mesh.vertices.ToList();
        normals = mesh.normals.ToList();
        tangents = mesh.tangents.ToList();
        uvs = mesh.uv.ToList();
        weights = mesh.boneWeights.ToList();
    }

    public int Add(Vector3 vertex, Vector3 normal, int like, BoneWeight weight)
    {
        vertices.Add(vertex);
        normals.Add(normal);
        tangents.Add(tangents[like]);
        uvs.Add(uvs[like]);
        weights.Add(weight);
        return vertices.Count - 1;
    }

    // Keeps the side of each triangle where height is not above zero. New vertices are added along the cut.
    public List<int> Cut(IList<int> triangles, Func<int, float> height)
    {
        var kept = new List<int>(triangles.Count);
        var cuts = new Dictionary<(int, int), int>();
        int Crossing(int below, int above)
        {
            if (!cuts.TryGetValue((below, above), out int v))
            {
                float a = height(below), t = a / (a - height(above));
                v = Add(Vector3.Lerp(vertices[below], vertices[above], t), Vector3.Slerp(normals[below], normals[above], t).normalized, below,
                    Pack(Bones(weights[below], 1f - t).Concat(Bones(weights[above], t))));
                uvs[v] = Vector2.Lerp(uvs[below], uvs[above], t);
                cuts[(below, above)] = v;
            }
            return v;
        }

        var side = new List<int>(4);
        for (int t = 0; t < triangles.Count; t += 3)
        {
            side.Clear();
            for (int e = 0; e < 3; e++)
            {
                int a = triangles[t + e], b = triangles[t + (e + 1) % 3];
                bool keepA = height(a) <= 0f, keepB = height(b) <= 0f;
                if (keepA)
                    side.Add(a);
                if (keepA != keepB)
                    side.Add(keepA ? Crossing(a, b) : Crossing(b, a));
            }
            for (int i = 2; i < side.Count; i++)
                kept.AddRange(new[] { side[0], side[i - 1], side[i] });
        }
        return kept;
    }

    public void Write(Mesh mesh, Matrix4x4[] bindposes, IList<List<int>> submeshes)
    {
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTangents(tangents);
        mesh.SetUVs(0, uvs);
        mesh.boneWeights = weights.ToArray();
        mesh.bindposes = bindposes;
        mesh.subMeshCount = submeshes.Count;
        for (int i = 0; i < submeshes.Count; i++)
            mesh.SetTriangles(submeshes[i], i);
        mesh.RecalculateBounds();
    }

    public static IEnumerable<(int bone, float weight)> Bones(BoneWeight w, float scale = 1f)
    {
        yield return (w.boneIndex0, w.weight0 * scale);
        yield return (w.boneIndex1, w.weight1 * scale);
        yield return (w.boneIndex2, w.weight2 * scale);
        yield return (w.boneIndex3, w.weight3 * scale);
    }

    // Adds up the weight per bone and keeps the four largest.
    public static BoneWeight Pack(IEnumerable<(int bone, float weight)> bones)
    {
        var top = bones.Where(b => b.weight > 0f).GroupBy(b => b.bone, (bone, all) => (bone, weight: all.Sum(b => b.weight)))
            .OrderByDescending(b => b.weight).Take(4).ToList();
        float sum = top.Sum(b => b.weight);
        while (top.Count < 4)
            top.Add((0, 0f));
        return new BoneWeight
        {
            boneIndex0 = top[0].bone, weight0 = top[0].weight / sum,
            boneIndex1 = top[1].bone, weight1 = top[1].weight / sum,
            boneIndex2 = top[2].bone, weight2 = top[2].weight / sum,
            boneIndex3 = top[3].bone, weight3 = top[3].weight / sum,
        };
    }
}
