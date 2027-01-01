using System;
using UnityEngine;

/// <summary>
/// Draws one display page out of lines, areas and letters. Everything ends up as quads in one
/// vertex list; the display shaders widen the lines and smooth their edges.
/// </summary>
public sealed class DisplayPen
{
    public enum Align { Left, Center, Right }

    public struct Vertex
    {
        public Vector3 Position;
        public Color32 Color;
        /// <summary>Widening direction (x, y), how much of it runs along the line, side of the line.</summary>
        public Vector4 Widening;
        /// <summary>Distance along the line, where the line ends, half width. Areas have half width -1.</summary>
        public Vector3 Along;
    }

    public struct Stroke
    {
        public Vector2 From;
        public Vector2 Direction;
        public Vector2 StartSide;
        public Vector2 EndSide;
        public float Length;
        public bool StartCap;
        public bool EndCap;
    }

    // A line that goes on into the next one has no end of its own, so the shader must not round it.
    private const float Joined = 1024f;
    private const float NoEnd = 1e6f;
    private const float SharpestJoint = -0.2f;
    private const int MaxClipCorners = 64;

    private Vertex[] vertices = new Vertex[4096];
    private readonly Vector2[] clip = new Vector2[MaxClipCorners];
    private int clipCount;
    private Vector2 origin;
    private float cos = 1f;
    private float sin;

    public Vertex[] Vertices => vertices;
    public int VertexCount { get; private set; }

    public Color32 Color { get; set; } = new Color32(255, 255, 255, 255);

    /// <summary>Line width in page units.</summary>
    public float Width { get; set; } = 3f;

    /// <summary>Scratch text, so that changing numbers create no garbage.</summary>
    public DisplayText Write { get; } = new DisplayText();

    public void Clear()
    {
        VertexCount = 0;
        clipCount = 0;
        Home();
    }

    public void Use(Color32 color, float width)
    {
        Color = color;
        Width = width;
    }

    /// <summary>Moves and turns everything drawn from now on; positive degrees turn left.</summary>
    public void MoveTo(float x, float y, float degrees = 0f)
    {
        origin = new Vector2(x, y);
        cos = Mathf.Cos(degrees * Mathf.Deg2Rad);
        sin = Mathf.Sin(degrees * Mathf.Deg2Rad);
    }

    public void Home() => MoveTo(0f, 0f);

    /// <summary>Keeps only what lies inside this convex shape (page units, corners to the left around).</summary>
    public void ClipTo(ReadOnlySpan<Vector2> corners)
    {
        clipCount = Mathf.Min(corners.Length, MaxClipCorners);
        corners.Slice(0, clipCount).CopyTo(clip);
    }

    public void ClipOff() => clipCount = 0;

    public void Line(float x1, float y1, float x2, float y2)
    {
        Vector2 from = Place(new Vector2(x1, y1));
        Vector2 delta = Place(new Vector2(x2, y2)) - from;
        float length = delta.magnitude;
        Add(new Stroke
        {
            From = from,
            Direction = length > 1e-6f ? delta / length : Vector2.right,
            Length = length,
            StartCap = true,
            EndCap = true
        });
    }

    public void Dot(float x, float y, float radius)
    {
        float before = Width;
        Width = radius * 2f;
        Line(x, y, x, y);
        Width = before;
    }

    public void Polyline(ReadOnlySpan<Vector2> points, bool closed = false)
    {
        Span<Vector2> placed = stackalloc Vector2[points.Length];
        for (int i = 0; i < points.Length; i++)
            placed[i] = Place(points[i]);
        Trace(placed, closed);
    }

    public void Rect(float x, float y, float width, float height)
    {
        Span<Vector2> corners = stackalloc Vector2[4];
        Corners(corners, x, y, width, height);
        Polyline(corners, true);
    }

    public void Circle(float x, float y, float radius) => Arc(x, y, radius, 0f, 360f);

    /// <summary>Part of a circle, angles like a compass: 0 at the top, clockwise.</summary>
    public void Arc(float x, float y, float radius, float fromDegrees, float toDegrees)
    {
        bool closed = Mathf.Abs(toDegrees - fromDegrees) > 359.9f;
        Span<Vector2> points = stackalloc Vector2[ArcSteps(radius, toDegrees - fromDegrees) + (closed ? 0 : 1)];
        int steps = closed ? points.Length : points.Length - 1;
        for (int i = 0; i < points.Length; i++)
            points[i] = Place(new Vector2(x, y) + Compass(Mathf.Lerp(fromDegrees, toDegrees, (float)i / steps)) * radius);
        Trace(points, closed);
    }

    /// <summary>Fills a convex shape.</summary>
    public void Fill(ReadOnlySpan<Vector2> corners)
    {
        Span<Vector2> shape = stackalloc Vector2[corners.Length + clipCount + 1];
        for (int i = 0; i < corners.Length; i++)
            shape[i] = Place(corners[i]);
        int count = ClipArea(shape, corners.Length);
        if (count < 3)
            return;
        for (int i = 1; i + 1 < count; i += 2)
        {
            Reserve(4);
            AddCorner(shape[0]);
            AddCorner(shape[i]);
            AddCorner(shape[i + 1]);
            AddCorner(shape[Mathf.Min(i + 2, count - 1)]);
        }

        // A line without width along the edge smooths it.
        float before = Width;
        int clipBefore = clipCount;
        Width = 0f;
        clipCount = 0;
        Trace(shape.Slice(0, count), true);
        clipCount = clipBefore;
        Width = before;
    }

    public void FillRect(float x, float y, float width, float height)
    {
        Span<Vector2> corners = stackalloc Vector2[4];
        Corners(corners, x, y, width, height);
        Fill(corners);
    }

    public void FillCircle(float x, float y, float radius)
    {
        Span<Vector2> points = stackalloc Vector2[ArcSteps(radius, 360f)];
        for (int i = 0; i < points.Length; i++)
            points[i] = new Vector2(x, y) + Compass(-360f * i / points.Length) * radius;
        Fill(points);
    }

    public void Triangle(float x1, float y1, float x2, float y2, float x3, float y3, bool filled)
    {
        Span<Vector2> corners = stackalloc Vector2[3];
        corners[0] = new Vector2(x1, y1);
        corners[1] = new Vector2(x2, y2);
        corners[2] = new Vector2(x3, y3);
        if (filled)
            Fill(corners);
        else
            Polyline(corners, true);
    }

    /// <summary>
    /// Writes a line of text; y is the middle of the capital letters, height their height. An edge makes
    /// the strokes wider on both sides, for a dark border under the same text.
    /// </summary>
    public void Text(ReadOnlySpan<char> text, float x, float y, float height, Align align = Align.Center, float edge = 0f)
    {
        float width = DisplayFont.Measure(text) * height;
        float left = align == Align.Left ? x : align == Align.Right ? x - width : x - width * 0.5f;
        float before = Width;
        Width = height * DisplayFont.Weight + 2f * edge;
        foreach (char letter in text)
        {
            DisplayFont.Glyph glyph = DisplayFont.Get(letter);
            Letter(glyph, left, y - height * 0.5f, height);
            left += glyph.Advance * height;
        }
        Width = before;
    }

    public void Letter(char letter, float x, float y, float height)
    {
        float before = Width;
        Width = height * DisplayFont.Weight;
        DisplayFont.Glyph glyph = DisplayFont.Get(letter);
        Letter(glyph, x - glyph.Width * height * 0.5f, y - height * 0.5f, height);
        Width = before;
    }

    /// <summary>Unit vector for a compass angle: 0 at the top, clockwise.</summary>
    public static Vector2 Compass(float degrees)
    {
        float angle = degrees * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
    }

    /// <summary>Turns a path of points into strokes that meet without overlapping.</summary>
    public static int Connect(ReadOnlySpan<Vector2> points, bool closed, Span<Stroke> strokes)
    {
        int count = 0;
        int segments = closed ? points.Length : points.Length - 1;
        for (int i = 0; i < segments; i++)
        {
            Vector2 delta = points[(i + 1) % points.Length] - points[i];
            float length = delta.magnitude;
            if (length < 1e-5f)
                continue;
            strokes[count++] = new Stroke
            {
                From = points[i],
                Direction = delta / length,
                Length = length,
                StartCap = true,
                EndCap = true
            };
        }

        for (int i = 0; i < count; i++)
        {
            if (i + 1 == count && (!closed || count < 3))
                break;
            ref Stroke a = ref strokes[i];
            ref Stroke b = ref strokes[(i + 1) % count];
            float bend = Vector2.Dot(a.Direction, b.Direction);
            if (bend < SharpestJoint)
                continue;
            Vector2 side = (Side(a.Direction) + Side(b.Direction)) / (1f + bend);
            a.EndSide = side;
            a.EndCap = false;
            b.StartSide = side;
            b.StartCap = false;
        }
        return count;
    }

    private void Trace(ReadOnlySpan<Vector2> points, bool closed)
    {
        Span<Stroke> strokes = stackalloc Stroke[points.Length];
        int count = Connect(points, closed, strokes);
        for (int i = 0; i < count; i++)
            Add(strokes[i]);
    }

    private void Letter(DisplayFont.Glyph glyph, float left, float bottom, float height)
    {
        Vector2 corner = Place(new Vector2(left, bottom));
        for (int i = 0; i < glyph.Strokes.Length; i++)
        {
            Stroke stroke = glyph.Strokes[i];
            stroke.From = corner + Turn(stroke.From * height);
            stroke.Direction = Turn(stroke.Direction);
            stroke.StartSide = Turn(stroke.StartSide);
            stroke.EndSide = Turn(stroke.EndSide);
            stroke.Length *= height;
            Add(stroke);
        }
    }

    private void Add(Stroke stroke)
    {
        if (clipCount > 0 && !ClipLine(ref stroke))
            return;

        Vector2 direction = stroke.Direction;
        Vector2 side = Side(direction);
        Vector2 to = stroke.From + direction * stroke.Length;
        float start = stroke.StartCap ? 0f : Joined;
        float end = start + stroke.Length;
        float limit = stroke.EndCap ? end : NoEnd;

        Reserve(4);
        AddEnd(stroke.From, stroke.StartCap ? side - direction : stroke.StartSide, direction, 1f, start, limit);
        AddEnd(stroke.From, stroke.StartCap ? -side - direction : -stroke.StartSide, direction, -1f, start, limit);
        AddEnd(to, stroke.EndCap ? direction - side : -stroke.EndSide, direction, -1f, end, limit);
        AddEnd(to, stroke.EndCap ? direction + side : stroke.EndSide, direction, 1f, end, limit);
    }

    private void AddEnd(Vector2 position, Vector2 widening, Vector2 direction, float side, float along, float limit)
    {
        ref Vertex vertex = ref vertices[VertexCount++];
        vertex.Position = position;
        vertex.Widening = new Vector4(widening.x, widening.y, Vector2.Dot(widening, direction), side);
        vertex.Along = new Vector3(along, limit, Width * 0.5f);
        vertex.Color = Color;
    }

    private void AddCorner(Vector2 position)
    {
        ref Vertex vertex = ref vertices[VertexCount++];
        vertex.Position = position;
        vertex.Widening = Vector4.zero;
        vertex.Along = new Vector3(0f, 0f, -1f);
        vertex.Color = Color;
    }

    private void Reserve(int more)
    {
        if (VertexCount + more > vertices.Length)
            Array.Resize(ref vertices, vertices.Length * 2);
    }

    private bool ClipLine(ref Stroke stroke)
    {
        float first = 0f;
        float last = stroke.Length;
        for (int i = 0; i < clipCount; i++)
        {
            Vector2 corner = clip[i];
            Vector2 inward = Side(clip[(i + 1) % clipCount] - corner);
            float distance = Vector2.Dot(stroke.From - corner, inward);
            float change = Vector2.Dot(stroke.Direction, inward);
            if (Mathf.Abs(change) < 1e-7f || stroke.Length == 0f)
            {
                if (distance < 0f)
                    return false;
                continue;
            }
            float crossing = -distance / change;
            if (change > 0f)
                first = Mathf.Max(first, crossing);
            else
                last = Mathf.Min(last, crossing);
        }
        if (last < first || last == first && stroke.Length > 0f)
            return false;

        if (last < stroke.Length)
        {
            stroke.EndCap = false;
            stroke.EndSide = Side(stroke.Direction);
        }
        if (first > 0f)
        {
            stroke.StartCap = false;
            stroke.StartSide = Side(stroke.Direction);
            stroke.From += stroke.Direction * first;
        }
        stroke.Length = last - first;
        return true;
    }

    private int ClipArea(Span<Vector2> shape, int count)
    {
        Span<Vector2> rest = stackalloc Vector2[shape.Length];
        for (int i = 0; i < clipCount && count > 0; i++)
        {
            Vector2 corner = clip[i];
            Vector2 inward = Side(clip[(i + 1) % clipCount] - corner);
            int kept = 0;
            Vector2 previous = shape[count - 1];
            float previousDistance = Vector2.Dot(previous - corner, inward);
            for (int k = 0; k < count; k++)
            {
                Vector2 point = shape[k];
                float distance = Vector2.Dot(point - corner, inward);
                if (distance >= 0f != previousDistance >= 0f)
                    rest[kept++] = Vector2.LerpUnclamped(previous, point, previousDistance / (previousDistance - distance));
                if (distance >= 0f)
                    rest[kept++] = point;
                previous = point;
                previousDistance = distance;
            }
            rest.Slice(0, kept).CopyTo(shape);
            count = kept;
        }
        return count;
    }

    private Vector2 Place(Vector2 point) => origin + Turn(point);

    private Vector2 Turn(Vector2 v) => new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);

    private static Vector2 Side(Vector2 direction) => new Vector2(-direction.y, direction.x);

    private static int ArcSteps(float radius, float degrees) =>
        Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(degrees) / (Mathf.Abs(radius) < 25f ? 18f : 5f)), 4, 72);

    private static void Corners(Span<Vector2> corners, float x, float y, float width, float height)
    {
        corners[0] = new Vector2(x - width * 0.5f, y - height * 0.5f);
        corners[1] = new Vector2(x + width * 0.5f, y - height * 0.5f);
        corners[2] = new Vector2(x + width * 0.5f, y + height * 0.5f);
        corners[3] = new Vector2(x - width * 0.5f, y + height * 0.5f);
    }
}
