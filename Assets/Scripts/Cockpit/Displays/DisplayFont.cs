using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>Letters made of strokes, like the plain ones of cockpit screens. Sizes are for a capital height of 1.</summary>
public static class DisplayFont
{
    public sealed class Glyph
    {
        public DisplayPen.Stroke[] Strokes;
        public float Width;
        public float Advance;
    }

    /// <summary>Line width of the letters.</summary>
    public const float Weight = 0.15f;

    private const float Gap = 0.22f;
    private const int CurveSteps = 4;

    // Width, then the path in a grid 10 high: M = go to, L = line to, Q = curve to (bend, end).
    private static readonly Dictionary<char, string> Shapes = new Dictionary<char, string>
    {
        { 'A', "6 M0,0 L3,10 L6,0 M1.1,3.4 L4.9,3.4" },
        { 'B', "6 M0,5.4 L3.4,5.4 Q5.7,5.4 5.7,7.7 Q5.7,10 3.4,10 L0,10 L0,0 L3.5,0 Q6,0 6,2.7 Q6,5.4 3.4,5.4" },
        { 'C', "6 M6,8 Q5.4,10 3.1,10 Q0,10 0,5 Q0,0 3.1,0 Q5.4,0 6,2" },
        { 'D', "6 M0,0 L0,10 L2.4,10 Q6,10 6,5 Q6,0 2.4,0 L0,0" },
        { 'E', "5.6 M5.6,10 L0,10 L0,0 L5.6,0 M0,5.3 L4.6,5.3" },
        { 'F', "5.6 M5.6,10 L0,10 L0,0 M0,5.3 L4.6,5.3" },
        { 'G', "6 M6,8 Q5.4,10 3.1,10 Q0,10 0,5 Q0,0 3.1,0 Q5,0 6,1.5 L6,4.6 L3.5,4.6" },
        { 'H', "6 M0,0 L0,10 M6,0 L6,10 M0,5.2 L6,5.2" },
        { 'I', "3.2 M1.6,0 L1.6,10 M0,10 L3.2,10 M0,0 L3.2,0" },
        { 'J', "5.4 M5.4,10 L5.4,2.8 Q5.4,0 2.7,0 Q0,0 0,2.8" },
        { 'K', "6 M0,0 L0,10 M5.8,10 L0,4 M2,6 L6,0" },
        { 'L', "5.4 M0,10 L0,0 L5.4,0" },
        { 'M', "6.6 M0,0 L0,10 L3.3,4.4 L6.6,10 L6.6,0" },
        { 'N', "6 M0,0 L0,10 L6,0 L6,10" },
        { 'O', "6 M3,10 Q0,10 0,5 Q0,0 3,0 Q6,0 6,5 Q6,10 3,10" },
        { 'P', "6 M0,0 L0,10 L3.3,10 Q6,10 6,7.2 Q6,4.4 3.3,4.4 L0,4.4" },
        { 'Q', "6 M3,10 Q0,10 0,5 Q0,0 3,0 Q6,0 6,5 Q6,10 3,10 M3.6,2.8 L6.2,-0.6" },
        { 'R', "6 M0,0 L0,10 L3.3,10 Q6,10 6,7.2 Q6,4.4 3.3,4.4 L0,4.4 M3.2,4.4 L6,0" },
        { 'S', "6 M5.8,8.1 Q5.2,10 3,10 Q0.2,10 0.2,7.6 Q0.2,5.6 3,5.1 Q6,4.6 6,2.5 Q6,0 3,0 Q0.6,0 0,2" },
        { 'T', "6 M0,10 L6,10 M3,10 L3,0" },
        { 'U', "6 M0,10 L0,3.4 Q0,0 3,0 Q6,0 6,3.4 L6,10" },
        { 'V', "6 M0,10 L3,0 L6,10" },
        { 'W', "7 M0,10 L1.6,0 L3.5,6.4 L5.4,0 L7,10" },
        { 'X', "6 M0,0 L6,10 M0,10 L6,0" },
        { 'Y', "6 M0,10 L3,5 L6,10 M3,5 L3,0" },
        { 'Z', "6 M0,10 L6,10 L0,0 L6,0" },
        { '0', "6 M3,10 Q0.3,10 0.3,5 Q0.3,0 3,0 Q5.7,0 5.7,5 Q5.7,10 3,10" },
        { '1', "6 M1.3,7.9 L3.4,10 L3.4,0" },
        { '2', "6 M0.4,7.7 Q0.8,10 3.1,10 Q5.8,10 5.8,7.4 Q5.8,5.6 3.8,3.7 L0.2,0 L6,0" },
        { '3', "6 M0.4,8.2 Q1,10 3,10 Q5.6,10 5.6,7.7 Q5.6,5.4 2.7,5.4 M2.7,5.4 Q6,5.4 6,2.7 Q6,0 3,0 Q0.6,0 0,2" },
        { '4', "6 M4.6,0 L4.6,10 L0,3 L6,3" },
        { '5', "6 M5.5,10 L0.9,10 L0.5,5.4 Q1.5,6.4 3.1,6.4 Q6,6.4 6,3.2 Q6,0 2.9,0 Q0.7,0 0,1.9" },
        { '6', "6 M5.5,8.4 Q4.8,10 3.2,10 Q0.2,10 0.2,4.2 Q0.2,0 3.1,0 Q6,0 6,3.1 Q6,6.1 3.2,6.1 Q0.9,6.1 0.2,3.8" },
        { '7', "6 M0,10 L6,10 L2.2,0" },
        { '8', "6 M3,5.4 Q0.5,5.4 0.5,7.7 Q0.5,10 3,10 Q5.5,10 5.5,7.7 Q5.5,5.4 3,5.4 Q0,5.4 0,2.7 Q0,0 3,0 Q6,0 6,2.7 Q6,5.4 3,5.4" },
        { '9', "6 M0.5,1.6 Q1.2,0 2.8,0 Q5.8,0 5.8,5.8 Q5.8,10 2.9,10 Q0,10 0,6.9 Q0,3.9 2.8,3.9 Q5.1,3.9 5.8,6.2" },
        { ' ', "6" },
        { '.', "1.6 M0.8,0.3 L0.8,0.31" },
        { ',', "1.6 M1,0.5 L0.3,-1.6" },
        { '·', "6 M3,5 L3,5.01" },
        { ':', "1.6 M0.8,2.4 L0.8,2.41 M0.8,7.2 L0.8,7.21" },
        { '\'', "1.6 M0.8,10 L0.8,7.4" },
        { '-', "4.4 M0,5 L4.4,5" },
        { '+', "5 M0,5 L5,5 M2.5,2.5 L2.5,7.5" },
        { '/', "4.6 M0,-0.4 L4.6,10.4" },
        { '°', "2.8 M1.4,10 Q0,10 0,8.6 Q0,7.2 1.4,7.2 Q2.8,7.2 2.8,8.6 Q2.8,10 1.4,10" },
        { '(', "2.4 M2.4,10.6 Q0,8 0,5 Q0,2 2.4,-0.6" },
        { ')', "2.4 M0,10.6 Q2.4,8 2.4,5 Q2.4,2 0,-0.6" },
        { '<', "5 M5,9 L0,5 L5,1" },
        { '>', "5 M0,9 L5,5 L0,1" },
        { '=', "5 M0,6.8 L5,6.8 M0,3.2 L5,3.2" },
        { '%', "6 M0.4,0 L5.6,10 M1.2,8.4 L1.2,8.41 M4.8,1.6 L4.8,1.61" },
        { '_', "6 M0,-0.4 L6,-0.4" },
        { '?', "6 M0.4,7.7 Q0.8,10 3.1,10 Q5.8,10 5.8,7.5 Q5.8,5.8 3,4.6 L3,3 M3,0.3 L3,0.31" }
    };

    private static readonly Glyph[] Common = new Glyph[256];
    private static readonly Glyph Blank;

    static DisplayFont()
    {
        foreach (KeyValuePair<char, string> shape in Shapes)
            Common[shape.Key] = Build(shape.Value);
        for (char letter = 'a'; letter <= 'z'; letter++)
            Common[letter] = Common[char.ToUpperInvariant(letter)];
        Blank = Common[' '];
    }

    public static Glyph Get(char letter) => letter < Common.Length && Common[letter] != null ? Common[letter] : Blank;

    /// <summary>Width of a text for a capital height of 1, without the gap after the last letter.</summary>
    public static float Measure(ReadOnlySpan<char> text)
    {
        float width = 0f;
        foreach (char letter in text)
            width += Get(letter).Advance;
        return text.Length == 0 ? 0f : width - Gap;
    }

    private static Glyph Build(string shape)
    {
        string[] steps = shape.Split(' ');
        var strokes = new List<DisplayPen.Stroke>();
        var path = new List<Vector2>();
        for (int i = 1; i < steps.Length; i++)
        {
            char step = steps[i][0];
            if (step == 'M')
                Finish(path, strokes);
            Vector2 point = Point(steps[i].Substring(1));
            if (step == 'Q')
            {
                Vector2 from = path[path.Count - 1];
                Vector2 end = Point(steps[++i]);
                for (int k = 1; k <= CurveSteps; k++)
                {
                    float t = (float)k / CurveSteps;
                    path.Add(Vector2.Lerp(Vector2.Lerp(from, point, t), Vector2.Lerp(point, end, t), t));
                }
                continue;
            }
            path.Add(point);
        }
        Finish(path, strokes);
        float width = Number(steps[0]) * 0.1f;
        return new Glyph { Strokes = strokes.ToArray(), Width = width, Advance = width + Gap };
    }

    private static void Finish(List<Vector2> path, List<DisplayPen.Stroke> strokes)
    {
        if (path.Count > 1)
        {
            bool closed = path.Count > 3 && (path[0] - path[path.Count - 1]).sqrMagnitude < 1e-8f;
            if (closed)
                path.RemoveAt(path.Count - 1);
            var buffer = new DisplayPen.Stroke[path.Count];
            int count = DisplayPen.Connect(path.ToArray(), closed, buffer);
            for (int i = 0; i < count; i++)
                strokes.Add(buffer[i]);
        }
        path.Clear();
    }

    private static Vector2 Point(string pair)
    {
        int comma = pair.IndexOf(',');
        return new Vector2(Number(pair.Substring(0, comma)), Number(pair.Substring(comma + 1))) * 0.1f;
    }

    private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
}
