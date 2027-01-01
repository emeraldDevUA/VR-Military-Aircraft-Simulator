using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shows what a DisplayPen has drawn: one mesh with one material.</summary>
public sealed class DisplaySurface
{
    /// <summary>Width of a screen page in page units.</summary>
    public const float PageWidth = 600f;

    private const string ShaderFolder = "HudRuntime/";
    // The tone mapping of HDRP darkens bright colours. With this factor they look as chosen.
    private const float ToneMappingFactor = 1.5f;
    private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
        | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

    private static readonly VertexAttributeDescriptor[] Layout =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 3)
    };

    private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");

    private readonly Mesh mesh;
    private int capacity;

    public DisplayPen Pen { get; } = new DisplayPen();
    public Transform Transform { get; }
    public Material Material { get; }

    /// <summary>1 is normal.</summary>
    public float Brightness { set => Material.SetFloat(BrightnessId, value * ToneMappingFactor); }

    public DisplaySurface(string name, Transform parent, string shader)
    {
        mesh = new Mesh { name = name };
        mesh.MarkDynamic();
        Material = new Material(LoadShader(shader));
        Brightness = 1f;
        var holder = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        Transform = holder.transform;
        Transform.SetParent(parent, false);
        holder.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = holder.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = Material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    /// <summary>A page in front of the screen mesh that the display hangs on. The mesh faces the pilot with +Z.</summary>
    public static DisplaySurface OnScreen(Component display, float offsetMeters, out float pageHeight)
    {
        pageHeight = 0f;
        Transform parent = display.transform.parent;
        MeshFilter screen = parent != null ? parent.GetComponent<MeshFilter>() : null;
        Bounds bounds = screen != null && screen.sharedMesh != null ? screen.sharedMesh.bounds : default;
        if (bounds.size.x <= 0f || bounds.size.y <= 0f)
        {
            Debug.LogError(display.name + " must be a child of the screen mesh.", display);
            return null;
        }

        float unit = bounds.size.x / PageWidth;
        pageHeight = bounds.size.y / unit;
        var surface = new DisplaySurface(display.name + "_Page", display.transform, "CockpitScreen");
        surface.Transform.localPosition = new Vector3(bounds.center.x, bounds.center.y, bounds.max.z + offsetMeters);
        surface.Transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        surface.Transform.localScale = new Vector3(unit, unit, unit);
        surface.SetBounds(new Bounds(Vector3.zero, new Vector3(PageWidth, pageHeight, 1f)));
        return surface;
    }

    public static Shader LoadShader(string name) => Resources.Load<Shader>(ShaderFolder + name);

    public void SetBounds(Bounds bounds) => mesh.bounds = bounds;

    /// <summary>Puts the drawing on the display.</summary>
    public void Show()
    {
        int count = Pen.VertexCount;
        if (count > capacity)
            Grow(Pen.Vertices.Length);
        mesh.SetVertexBufferData(Pen.Vertices, 0, 0, count, 0, Quiet);
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, count / 4 * 6) { bounds = mesh.bounds, vertexCount = count }, Quiet);
    }

    public void Destroy()
    {
        Object.Destroy(mesh);
        Object.Destroy(Material);
    }

    private void Grow(int size)
    {
        capacity = size;
        Bounds bounds = mesh.bounds;
        mesh.SetVertexBufferParams(size, Layout);
        var indices = new int[size / 4 * 6];
        for (int quad = 0; quad < size / 4; quad++)
        {
            int index = quad * 6;
            int corner = quad * 4;
            indices[index] = corner;
            indices[index + 1] = corner + 1;
            indices[index + 2] = corner + 2;
            indices[index + 3] = corner;
            indices[index + 4] = corner + 2;
            indices[index + 5] = corner + 3;
        }
        mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
        mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Quiet);
        mesh.subMeshCount = 1;
        mesh.bounds = bounds;
    }
}
