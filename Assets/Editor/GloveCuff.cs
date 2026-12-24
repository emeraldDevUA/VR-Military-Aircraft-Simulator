using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Replaces the flat end of the glove mesh with a cuff that bends at the wrist and closes over the sleeve.
public static class GloveCuff
{
    // Depths are metres ahead of the wrist joint in glove space, so the cuff's are negative.
    private const float GloveCut = -0.008f;
    private const float BendStart = 0.012f;
    private const float BendEnd = -0.027f;
    private static readonly float[] Rings = { -0.014f, -0.02f, -0.027f, -0.035f, -0.043f, -0.05f, -0.051f, -0.056f };
    private const float HemStart = -0.0505f;
    private const float HemHeight = 0.0015f;
    private const float Clearance = 0.0025f;
    // Body scale over glove scale in the flight scenes. The cuff bone makes up the difference elsewhere.
    private const float SleeveScale = 0.847f;

    public static void Fit(CockpitPilotBody.Arm arm, SkinnedMeshRenderer body, bool left, string folder)
    {
        CockpitHand hand = arm.glove;
        arm.Measure(left);
        float scale = arm.lower.lossyScale.x / hand.wrist.lossyScale.x / SleeveScale;
        hand.cuffBend = AddBone(hand.wrist, "Cuff Bend", (1f + scale) / 2f);
        hand.cuff = AddBone(hand.wrist, "Cuff", scale);

        Matrix4x4 cuffSpace = Matrix4x4.TRS(arm.hand.position, arm.lower.rotation * arm.cuffFromLower, hand.cuff.lossyScale).inverse;
        List<Vector3> sleeve = Sleeve(body, arm.lower, cuffSpace);
        if (sleeve.Count == 0)
        {
            Debug.LogWarning($"No sleeve found for {hand.name}");
            return;
        }

        var skin = hand.GetComponentInChildren<SkinnedMeshRenderer>();
        string name = (left ? "Left" : "Right") + "Glove";
        Mesh mesh = Build(skin.sharedMesh, System.Array.IndexOf(skin.bones, hand.wrist), hand.FingerAxis, sleeve);
        mesh.name = name;
        skin.sharedMesh = PilotBodyInstaller.SaveMesh(mesh, folder + name + ".asset");
        skin.bones = skin.bones.Concat(new[] { hand.cuffBend, hand.cuff }).ToArray();
    }

    private static Transform AddBone(Transform wrist, string name, float scale)
    {
        Transform bone = new GameObject(name).transform;
        bone.SetParent(wrist.parent, false);
        bone.localPosition = wrist.localPosition;
        bone.localRotation = wrist.localRotation;
        bone.localScale = wrist.localScale * scale;
        return bone;
    }

    // Forearm triangles of the body mesh in cuff space.
    private static List<Vector3> Sleeve(SkinnedMeshRenderer body, Transform forearm, Matrix4x4 cuffSpace)
    {
        Mesh mesh = body.sharedMesh;
        int bone = System.Array.IndexOf(body.bones, forearm);
        Matrix4x4 m = cuffSpace * forearm.localToWorldMatrix * mesh.bindposes[bone];
        BoneWeight[] weights = mesh.boneWeights;
        Vector3[] vertices = mesh.vertices;
        int[] triangles = mesh.triangles;
        var result = new List<Vector3>();
        for (int t = 0; t < triangles.Length; t += 3)
        {
            var corners = new[] { triangles[t], triangles[t + 1], triangles[t + 2] };
            if (corners.All(c => weights[c].boneIndex0 == bone && weights[c].weight0 >= 0.5f))
                result.AddRange(corners.Select(c => m.MultiplyPoint3x4(vertices[c])));
        }
        return result;
    }

    // Points where the sleeve crosses a plane across the forearm.
    private static List<Vector3> Section(List<Vector3> sleeve, Vector3 forward, float depth)
    {
        var points = new List<Vector3>();
        for (int t = 0; t < sleeve.Count; t += 3)
        {
            for (int e = 0; e < 3; e++)
            {
                Vector3 a = sleeve[t + e], b = sleeve[t + (e + 1) % 3];
                float da = Vector3.Dot(a, forward) - depth, db = Vector3.Dot(b, forward) - depth;
                if (da * db <= 0f && da != db)
                    points.Add(Vector3.Lerp(a, b, da / (da - db)));
            }
        }
        return points;
    }

    private static Mesh Build(Mesh source, int wristBone, Vector3 forward, List<Vector3> sleeve)
    {
        Matrix4x4 toWrist = source.bindposes[wristBone];
        Matrix4x4 fromWrist = toWrist.inverse;
        int bendBone = source.bindposes.Length, cuffBone = bendBone + 1;
        var glove = new SkinnedMeshCutter(source);
        for (int v = 0; v < glove.vertices.Count; v++)
        {
            glove.vertices[v] = toWrist.MultiplyPoint3x4(glove.vertices[v]);
            glove.normals[v] = toWrist.MultiplyVector(glove.normals[v]).normalized;
        }
        float Depth(Vector3 p) => Vector3.Dot(p, forward);

        List<int> triangles = glove.Cut(source.triangles, v => GloveCut - Depth(glove.vertices[v]));
        for (int v = 0; v < glove.vertices.Count; v++)
            glove.weights[v] = Bend(glove.weights[v], Depth(glove.vertices[v]), bendBone, cuffBone);

        List<int> rim = Rim(glove.vertices, triangles);
        int n = rim.Count;
        Vector3[] outward = rim.Select(i => Vector3.ProjectOnPlane(glove.vertices[i], forward).normalized).ToArray();
        float[] rimRadius = rim.Select(i => Vector3.ProjectOnPlane(glove.vertices[i], forward).magnitude).ToArray();
        float sleeveEnd = sleeve.Max(Depth) - 0.0005f;

        var rings = new List<Vector3[]> { rim.Select(i => glove.vertices[i]).ToArray() };
        foreach (float depth in Rings)
        {
            List<Vector3> section = Section(sleeve, forward, Mathf.Min(depth, sleeveEnd));
            float flare = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(GloveCut, sleeveEnd, depth));
            float lift = Clearance + (depth < HemStart ? HemHeight : 0f);
            rings.Add(outward.Select((o, i) => forward * depth + o * Mathf.Lerp(rimRadius[i], section.Max(p => Vector3.Dot(p, o)) + lift, flare)).ToArray());
        }

        int Add(Vector3 position, Vector3 normal, int like) =>
            glove.Add(position, normal, like, Bend(new BoneWeight { boneIndex0 = wristBone, weight0 = 1f }, Depth(position), bendBone, cuffBone));
        void Join(int[] front, int[] back)
        {
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                triangles.AddRange(new[] { front[j], front[i], back[i], front[j], back[i], back[j] });
            }
        }

        int[] previous = rim.ToArray();
        for (int r = 1; r < rings.Count; r++)
        {
            var ring = new int[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 around = rings[r][(i + 1) % n] - rings[r][(i + n - 1) % n];
                Vector3 along = rings[Mathf.Min(r + 1, rings.Count - 1)][i] - rings[r - 1][i];
                Vector3 normal = Vector3.Cross(around, along).normalized;
                ring[i] = Add(rings[r][i], Vector3.Dot(normal, outward[i]) < 0f ? -normal : normal, rim[i]);
            }
            Join(previous, ring);
            previous = ring;
        }

        // Folds the hem in to under the sleeve.
        Vector3[] edge = rings[rings.Count - 1];
        Join(edge.Select((p, i) => Add(p, -forward, rim[i])).ToArray(),
            edge.Select((p, i) => Add(p - outward[i] * (Clearance + HemHeight + 0.01f), -forward, rim[i])).ToArray());

        for (int v = 0; v < glove.vertices.Count; v++)
        {
            glove.vertices[v] = fromWrist.MultiplyPoint3x4(glove.vertices[v]);
            glove.normals[v] = fromWrist.MultiplyVector(glove.normals[v]).normalized;
        }
        var mesh = new Mesh();
        glove.Write(mesh, source.bindposes.Concat(new[] { toWrist, toWrist }).ToArray(), new[] { triangles });
        return mesh;
    }

    // Hands the weight over from the hand to the forearm across the wrist.
    private static BoneWeight Bend(BoneWeight w, float depth, int bendBone, int cuffBone)
    {
        float t = 2f * Mathf.InverseLerp(BendStart, BendEnd, depth);
        if (t <= 0f)
            return w;
        return SkinnedMeshCutter.Pack(SkinnedMeshCutter.Bones(w, Mathf.Max(0f, 1f - t))
            .Append((bendBone, 1f - Mathf.Abs(t - 1f))).Append((cuffBone, Mathf.Max(0f, t - 1f))));
    }

    // The open edge left by the cut, in triangle order.
    private static List<int> Rim(List<Vector3> vertices, List<int> triangles)
    {
        var ids = new Dictionary<Vector3Int, int>();
        int Weld(int v)
        {
            Vector3Int key = Vector3Int.RoundToInt(vertices[v] * 100000f);
            if (!ids.TryGetValue(key, out int id))
                ids[key] = id = v;
            return id;
        }
        var edges = new Dictionary<(int from, int to), int>();
        for (int t = 0; t < triangles.Count; t += 3)
        {
            for (int e = 0; e < 3; e++)
            {
                int a = Weld(triangles[t + e]), b = Weld(triangles[t + (e + 1) % 3]);
                if (a != b)
                    edges[(a, b)] = triangles[t + e];
            }
        }
        var next = edges.Where(e => !edges.ContainsKey((e.Key.to, e.Key.from))).ToDictionary(e => e.Key.from, e => (e.Key.to, vertex: e.Value));

        var rim = new List<int>();
        int start = next.Keys.First(), at = start;
        do
        {
            rim.Add(next[at].vertex);
            at = next[at].to;
        } while (at != start && rim.Count <= next.Count);
        if (rim.Count != next.Count)
            Debug.LogWarning($"Glove has {next.Count} open edges but the cuff joins {rim.Count}");
        return rim;
    }
}
