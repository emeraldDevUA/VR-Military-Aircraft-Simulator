using System;
using UnityEngine;

public enum MfdPage
{
    Attitude,
    Situation,
    Warfare,
    Radar
}

/// <summary>Where the keys around a screen are, in page units.</summary>
public sealed class MfdKeys
{
    public static readonly MfdKeys Side = new MfdKeys(new[] { -189f, -94f, 0f, 94f, 189f }, new[] { -201f, -107f, -13f, 81f });
    public static readonly MfdKeys Lower = new MfdKeys(new[] { -184f, -97f, 0f, 87f, 184f }, new[] { -178f, -92f, -5f, 92f });

    /// <summary>The five keys below the screen, left to right.</summary>
    public readonly float[] Bottom;
    /// <summary>Right side: shorter range, longer range, previous and next waypoint or target.</summary>
    public readonly float[] Right;

    private MfdKeys(float[] bottom, float[] right)
    {
        Bottom = bottom;
        Right = right;
    }
}

/// <summary>Draws a page of the three big screens with its menu. The page is 600 units wide, its middle is 0, 0.</summary>
public static class MfdPages
{
    private static readonly string[] Menu = { "SWAP", "ADI", "HSI", "EW", "FCR" };
    private const float LabelX = 278f;

    public static void Draw(DisplayPen pen, DisplayData data, MfdPage page, MfdKeys keys, float height)
    {
        pen.Clear();
        pen.Color = DisplayColors.Background;
        pen.FillRect(0f, 0f, DisplaySurface.PageWidth, height);

        switch (page)
        {
            case MfdPage.Attitude: AttitudePage.Draw(pen, data); break;
            case MfdPage.Situation: SituationPage.Draw(pen, data); break;
            case MfdPage.Warfare: WarfarePage.Draw(pen, data); break;
            case MfdPage.Radar: RadarPage.Draw(pen, data); break;
        }

        pen.Home();
        for (int i = 0; i < Menu.Length; i++)
        {
            pen.Color = i == (int)page + 1 ? DisplayColors.Green : DisplayColors.Blue;
            pen.Text(Menu[i], keys.Bottom[i], -276f, 25f);
        }
        SideLabels(pen, data, page, keys);
    }

    private static void SideLabels(DisplayPen pen, DisplayData data, MfdPage page, MfdKeys keys)
    {
        pen.Color = DisplayColors.White;
        if (page == MfdPage.Warfare || page == MfdPage.Radar)
        {
            Arrow(pen, keys.Right[0], -1f);
            Arrow(pen, keys.Right[1], 1f);
            float range = page == MfdPage.Radar ? data.RadarRangeNm : data.MapRangeNm;
            pen.Text(pen.Write.Start().Whole(range), LabelX, (keys.Right[0] + keys.Right[1]) * 0.5f, 25f);
        }
        if (page == MfdPage.Attitude)
            return;

        Arrow(pen, keys.Right[2], -1f);
        Arrow(pen, keys.Right[3], 1f);
        float middle = (keys.Right[2] + keys.Right[3]) * 0.5f;
        if (page == MfdPage.Radar)
            pen.Text("TGT", LabelX - 4f, middle, 19f);
        else if (data.HasWaypoint)
            pen.Text(pen.Write.Start().Whole(data.ActiveWaypoint + 1), LabelX, middle, 25f);
        else
            pen.Text("-", LabelX, middle, 25f);
    }

    private static void Arrow(DisplayPen pen, float y, float up) =>
        pen.Triangle(LabelX - 13f, y - 10f * up, LabelX + 13f, y - 10f * up, LabelX, y + 12f * up, true);

    /// <summary>The jet from above, nose up.</summary>
    public static void Jet(DisplayPen pen, float x, float y, float size, bool filled)
    {
        pen.MoveTo(x, y);
        if (filled)
        {
            pen.Triangle(-0.22f * size, 0.2f * size, 0.22f * size, 0.2f * size, 0f, size, true);
            pen.FillRect(0f, -0.3f * size, 0.44f * size, size);
            pen.Triangle(-0.95f * size, -0.45f * size, 0.95f * size, -0.45f * size, 0f, 0.5f * size, true);
            pen.Triangle(-0.5f * size, -0.98f * size, 0.5f * size, -0.98f * size, 0f, -0.45f * size, true);
        }
        else
        {
            pen.Polyline(JetOutline(stackalloc Vector2[14], size), true);
        }
        pen.Home();
    }

    private static ReadOnlySpan<Vector2> JetOutline(Span<Vector2> points, float size)
    {
        ReadOnlySpan<float> half = stackalloc float[]
        {
            0.2f, 0.36f, 0.9f, -0.28f, 0.9f, -0.5f, 0.22f, -0.38f, 0.2f, -0.72f, 0.46f, -0.96f
        };
        int count = half.Length / 2;
        points[0] = new Vector2(0f, size);
        points[count + 1] = new Vector2(0f, -0.96f * size);
        for (int i = 0; i < count; i++)
        {
            Vector2 corner = new Vector2(half[i * 2], half[i * 2 + 1]) * size;
            points[1 + i] = new Vector2(-corner.x, corner.y);
            points[2 * count + 1 - i] = corner;
        }
        return points;
    }
}
