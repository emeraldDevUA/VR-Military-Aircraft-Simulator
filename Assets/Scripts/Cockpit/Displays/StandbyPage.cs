using System;
using UnityEngine;

/// <summary>The standby screen: a small attitude picture with speed, height, angle of attack and climb. The page is 600 units wide.</summary>
public static class StandbyPage
{
    private const float BallY = 2f;
    private const float BallRadius = 114f;
    private const float UnitsPerDegree = 4.4f;
    private const float ScaleX = 186f;
    private const float ScaleReach = 96f;

    public static void Draw(DisplayPen pen, FlightDataSnapshot flight, float height)
    {
        pen.Clear();
        pen.Color = DisplayColors.Background;
        pen.FillRect(0f, 0f, DisplaySurface.PageWidth, height);

        Ball(pen, flight.PitchDegrees, flight.RollDegrees);
        float top = height * 0.5f - 24f;
        pen.Color = DisplayColors.White;
        pen.Text(pen.Write.Start().Degrees(flight.HeadingDegrees).Add('°'), 0f, top - 4f, 38f);

        float bottom = -height * 0.5f + 30f;
        pen.Text(pen.Write.Start().Whole(flight.IndicatedAirspeedKnots), -286f, bottom, 38f, DisplayPen.Align.Left);
        pen.Text(pen.Write.Start().Whole(Mathf.Round(flight.AltitudeFeet / 10f) * 10f), 286f, bottom, 38f, DisplayPen.Align.Right);
        Slip(pen, flight.SideslipDegrees, bottom);

        Scale(pen, "AOA", -1f, flight.AngleOfAttackDegrees, 0f, 30f, 10f);
        Scale(pen, "VV", 1f, flight.VerticalSpeedFeetPerMinute / 1000f, -6f, 6f, 6f);
    }

    private static void Ball(DisplayPen pen, float pitch, float roll)
    {
        Span<Vector2> edge = stackalloc Vector2[40];
        for (int i = 0; i < edge.Length; i++)
            edge[i] = DisplayPen.Compass(-9f * i) * BallRadius + new Vector2(0f, BallY);
        pen.Color = DisplayColors.Sky;
        pen.Fill(edge);

        pen.ClipTo(edge);
        pen.MoveTo(0f, BallY, roll);
        float horizon = Mathf.Clamp(-pitch * UnitsPerDegree, -BallRadius, BallRadius);
        pen.Color = DisplayColors.Ground;
        pen.FillRect(0f, (horizon - BallRadius) * 0.5f - 10f, 2f * BallRadius, horizon + BallRadius + 20f);
        pen.Use(DisplayColors.White, 6f);
        pen.Line(-BallRadius, -pitch * UnitsPerDegree, BallRadius, -pitch * UnitsPerDegree);
        int first = Mathf.CeilToInt((pitch - 22f) / 10f);
        int last = Mathf.FloorToInt((pitch + 22f) / 10f);
        for (int i = first; i <= last; i++)
        {
            float y = (i * 10f - pitch) * UnitsPerDegree;
            if (i != 0)
                pen.Line(-36f, y, 36f, y);
        }
        pen.ClipOff();
        pen.Home();
        pen.Use(DisplayColors.White, 5f);
        pen.Polyline(edge, true);

        pen.Color = DisplayColors.Yellow;
        pen.FillRect(-62f, BallY, 60f, 9f);
        pen.FillRect(62f, BallY, 60f, 9f);
        pen.FillRect(0f, BallY, 10f, 10f);

        pen.Use(DisplayColors.White, 5f);
        for (int i = -3; i <= 3; i++)
        {
            Vector2 direction = DisplayPen.Compass(i * 20f);
            pen.Line(direction.x * (BallRadius + 5f), BallY + direction.y * (BallRadius + 5f),
                direction.x * (BallRadius + 17f), BallY + direction.y * (BallRadius + 17f));
        }
        pen.Color = DisplayColors.Yellow;
        pen.MoveTo(0f, BallY, Mathf.Clamp(roll, -60f, 60f));
        pen.Triangle(-13f, BallRadius + 24f, 13f, BallRadius + 24f, 0f, BallRadius + 3f, true);
        pen.Home();
    }

    /// <summary>Upright scale with a pointer. Values past its ends keep the pointer at the end.</summary>
    private static void Scale(DisplayPen pen, string name, float side, float value, float from, float to, float numberStep)
    {
        float x = ScaleX * side;
        pen.Use(DisplayColors.White, 5f);
        pen.Text(name, x + 42f * side, BallY + ScaleReach + 42f, 28f);
        pen.Line(x, BallY - ScaleReach, x, BallY + ScaleReach);
        for (int i = 0; i <= 6; i++)
        {
            float y = BallY + Mathf.Lerp(-ScaleReach, ScaleReach, i / 6f);
            pen.Line(x, y, x + 14f * side, y);
        }
        for (float number = from; number <= to; number += numberStep)
            pen.Text(pen.Write.Start().Whole(number), x + 46f * side, BallY + Mathf.Lerp(-ScaleReach, ScaleReach, Mathf.InverseLerp(from, to, number)), 28f);

        float place = BallY + Mathf.Lerp(-ScaleReach, ScaleReach, Mathf.InverseLerp(from, to, value));
        pen.Color = side < 0f ? DisplayColors.Yellow : DisplayColors.Green;
        pen.Triangle(x - 3f * side, place, x - 27f * side, place - 13f, x - 27f * side, place + 13f, true);
    }

    private static void Slip(DisplayPen pen, float degrees, float y)
    {
        pen.Use(DisplayColors.White, 5f);
        pen.Rect(0f, y, 150f, 28f);
        pen.Color = DisplayColors.Green;
        pen.FillRect(Mathf.Clamp(degrees * 11f, -60f, 60f), y, 24f, 18f);
    }
}
