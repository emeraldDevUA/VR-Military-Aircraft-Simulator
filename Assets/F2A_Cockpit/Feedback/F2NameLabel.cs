using System.Collections.Generic;
using UnityEngine;

// One floating name: a dark plate with one or two lines of text above a control. Its size follows the distance,
// so it always looks equally big. The letters come from a picture that holds distances to the edge of each letter
// (font Inter, see F2_Label_Letters_License.txt), so they stay sharp.
internal sealed class F2NameLabel
{
    // Width of the signs from space to ~, in units of the font size.
    private static readonly float[] Widths =
    {
        0.2684f, 0.3272f, 0.5349f, 0.6452f, 0.6526f, 1.0092f, 0.6673f, 0.3309f, 0.3915f, 0.3915f, 0.6471f, 0.6471f,
        0.2684f, 0.6471f, 0.2684f, 0.3824f, 0.6471f, 0.6471f, 0.6471f, 0.6471f, 0.6471f, 0.6471f, 0.6471f, 0.6471f,
        0.6471f, 0.6471f, 0.2684f, 0.2684f, 0.6452f, 0.6471f, 0.6452f, 0.5496f, 1.0055f, 0.7335f, 0.6599f, 0.7371f,
        0.7224f, 0.6048f, 0.5864f, 0.75f, 0.7445f, 0.4669f, 0.5827f, 0.7096f, 0.5643f, 0.9265f, 0.7592f, 0.7721f,
        0.6471f, 0.7757f, 0.6544f, 0.6526f, 0.6618f, 0.7335f, 0.7353f, 1.0276f, 0.7279f, 0.7188f, 0.6562f, 0.3915f,
        0.3824f, 0.3915f, 0.4853f, 0.4724f, 0.3566f, 0.5772f, 0.6287f, 0.5846f, 0.6268f, 0.5938f, 0.3934f, 0.6287f,
        0.6158f, 0.2665f, 0.2665f, 0.5735f, 0.3033f, 0.9062f, 0.6176f, 0.6103f, 0.625f, 0.625f, 0.4026f, 0.5533f,
        0.3585f, 0.6158f, 0.5919f, 0.8438f, 0.5717f, 0.5938f, 0.568f, 0.3897f, 0.3658f, 0.3915f, 0.6471f
    };

    // How the signs lie in the picture: 10 in a row, sizes in pixels.
    private const float Sheet = 1024f, Cell = 102f, FontPixels = 68f, Left = 17f, Base = 74f;
    // One unit of the label is the height of a capital letter in the first line.
    private const float FontSize = 1f / 0.7279f, SecondLine = 0.86f, LineGap = 0.72f, Side = 0.85f, Edge = 0.62f, Soft = 0.25f;
    private const float FadeInSeconds = 0.12f, FadeOutSeconds = 0.25f;
    private const float Gap = 0.9f, TowardsEye = 0.15f, NearestEye = 0.2f;
    // The label stands aside by this share of its width: to the left for a right hand and to the right for a left hand.
    // It changes the side when the hand comes from there, more than this many metres away from the control.
    private const float AsideShare = 0.34f, OtherSide = 0.03f, AsideSeconds = 0.15f;

    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int LineId = Shader.PropertyToID("_LineColor");

    private readonly MeshRenderer renderer;
    private readonly Transform place;
    private readonly Material material;
    private readonly Mesh mesh;
    private readonly List<Vector3> points = new List<Vector3>(256);
    private readonly List<Vector4> uvs = new List<Vector4>(256);
    private readonly List<Color> colours = new List<Color>(256);
    private readonly List<int> triangles = new List<int>(384);
    private string title, second;
    private float width, height, aside, side;

    public float Alpha { get; private set; }

    public F2NameLabel(MeshRenderer renderer, Material material)
    {
        this.renderer = renderer;
        this.material = material;
        place = renderer.transform;
        mesh = new Mesh { name = "Name" };
        mesh.MarkDynamic();
        renderer.GetComponent<MeshFilter>().sharedMesh = mesh;
        renderer.sharedMaterial = material;
        renderer.enabled = false;
    }

    public void Destroy()
    {
        Object.Destroy(mesh);
        Object.Destroy(material);
        if (renderer != null)
            Object.Destroy(renderer.gameObject);
    }

    public void Hide()
    {
        Alpha = 0f;
        if (renderer != null)
            renderer.enabled = false;
    }

    public void Fade(bool on, float step)
    {
        Alpha = Mathf.MoveTowards(Alpha, on ? 1f : 0f, step / (on ? FadeInSeconds : FadeOutSeconds));
        renderer.enabled = Alpha > 0f;
        if (Alpha > 0f)
            material.SetFloat(AlphaId, Alpha);
    }

    public void Write(string firstLine, string secondLine, Color accent)
    {
        if (ReferenceEquals(title, firstLine) && ReferenceEquals(second, secondLine))
            return;
        title = firstLine;
        second = secondLine;
        points.Clear();
        uvs.Clear();
        colours.Clear();
        triangles.Clear();

        bool hasSecond = !string.IsNullOrEmpty(second);
        width = Mathf.Max(Width(title, 1f), hasSecond ? Width(second, SecondLine) : 0f) + 2f * Side;
        height = 1f + 2f * Edge + (hasSecond ? SecondLine + LineGap : 0f);
        Plate(width * 0.5f, height * 0.5f);
        if (hasSecond)
            Line(second, SecondLine, Edge, Color.Lerp(accent, Color.white, 0.25f));
        Line(title, 1f, height - Edge - 1f, Color.white);

        mesh.Clear();
        mesh.SetVertices(points);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colours);
        mesh.SetTriangles(triangles, 0);
        material.SetColor(LineId, accent);
    }

    // Above the control as the player sees it, upright in the aircraft, and turned to the player's eyes.
    // It also moves to the side where the hand is not, so that the hand does not cover it.
    public void Place(Transform part, Bounds bounds, Vector3 eye, Transform cockpit, float degrees, Vector3 hand, bool isLeftHand, bool mayMove, float step)
    {
        Vector3 centre = part.TransformPoint(bounds.center);
        Vector3 view = eye - centre;
        float distance = Mathf.Max(view.magnitude, NearestEye);
        view = view.sqrMagnitude > 1e-6f ? view.normalized : cockpit.up;
        Vector3 up = Vector3.ProjectOnPlane(cockpit.up, view);
        // Straight below the eyes there is no "above": there the label points to the nose of the aircraft.
        float isBelow = Mathf.InverseLerp(0.4f, 0.15f, up.magnitude);
        if (isBelow > 0f)
            up = Vector3.Lerp(up.normalized, Vector3.ProjectOnPlane(-cockpit.right, view).normalized, isBelow);
        up.Normalize();

        float size = distance * Mathf.Tan(degrees * Mathf.Deg2Rad);
        Vector3 half = bounds.extents;
        float reach = Mathf.Abs(Vector3.Dot(part.TransformVector(half.x, 0f, 0f), up))
            + Mathf.Abs(Vector3.Dot(part.TransformVector(0f, half.y, 0f), up))
            + Mathf.Abs(Vector3.Dot(part.TransformVector(0f, 0f, half.z), up));
        Vector3 right = Vector3.Cross(up, -view);
        if (Alpha < 0.2f)
            side = isLeftHand ? 1f : -1f;
        float handAt = Vector3.Dot(hand - centre, right);
        if (Mathf.Abs(handAt) > OtherSide)
            side = -Mathf.Sign(handAt);
        if (Alpha < 0.2f)
            aside = side;
        else if (mayMove)
            aside = Mathf.MoveTowards(aside, side, step / AsideSeconds);
        Vector3 position = centre + up * (reach + size * Gap) + right * (aside * AsideShare * width * size);
        position = Vector3.Lerp(position, eye, TowardsEye);
        place.SetPositionAndRotation(position, Quaternion.LookRotation(-view, up));
        float scale = place.parent != null ? place.parent.lossyScale.x : 1f;
        place.localScale = Vector3.one * (size * (1f - TowardsEye) / scale);
    }

    private static float Width(string line, float size)
    {
        float width = 0f;
        foreach (char sign in line)
            width += Widths[IndexOf(sign)];
        return width * FontSize * size;
    }

    private static int IndexOf(char sign) => sign >= ' ' && sign <= '~' ? sign - ' ' : '?' - ' ';

    private void Plate(float halfWidth, float halfHeight)
    {
        var centre = new Vector2(0f, halfHeight);
        for (int i = 0; i < 4; i++)
        {
            float x = (i == 1 || i == 2 ? 1f : -1f) * (halfWidth + Soft), y = (i > 1 ? 1f : -1f) * (halfHeight + Soft);
            points.Add(new Vector3(centre.x + x, centre.y + y, 0f));
            uvs.Add(new Vector4(x, y, halfWidth, halfHeight));
            colours.Add(Color.white);
        }
        Quad();
    }

    private void Line(string line, float size, float bottom, Color colour)
    {
        float em = FontSize * size, pixel = em / FontPixels;
        float pen = Width(line, size) * -0.5f;
        foreach (char sign in line)
        {
            int index = IndexOf(sign);
            if (sign != ' ')
            {
                float left = pen - Left * pixel, top = bottom + Base * pixel;
                float u = index % 10 * Cell / Sheet, v = 1f - index / 10 * Cell / Sheet, side = Cell / Sheet;
                for (int i = 0; i < 4; i++)
                {
                    float x = i == 1 || i == 2 ? 1f : 0f, y = i > 1 ? 0f : 1f;
                    points.Add(new Vector3(left + x * Cell * pixel, top - y * Cell * pixel, 0f));
                    uvs.Add(new Vector4(u + x * side, v - y * side, 0f, 0f));
                    colours.Add(colour);
                }
                Quad();
            }
            pen += Widths[index] * em;
        }
    }

    private void Quad()
    {
        int first = points.Count - 4;
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 1);
        triangles.Add(first);
        triangles.Add(first + 3);
        triangles.Add(first + 2);
    }
}
