using System;
using UnityEngine;

/// <summary>ADI: the blue and red attitude picture with heading, speed and height around it.</summary>
public static class AttitudePage
{
    private const float BallY = 8f;
    private const float BallRadius = 184f;
    private const float BallSide = 156f;
    private const float UnitsPerDegree = 8.1f;
    private const float ScaleX = 181f;
    private const float ScaleReach = 92f;
    private const float ScaleStep = 16.2f;
    private const int BallCorners = 48;

    public static void Draw(DisplayPen pen, DisplayData data)
    {
        FlightDataSnapshot flight = data.Flight;
        Ball(pen, flight.PitchDegrees, flight.RollDegrees);
        BankScale(pen, flight.RollDegrees);
        Wings(pen);
        Heading(pen, flight.HeadingDegrees);
        SpeedScale(pen, flight.IndicatedAirspeedKnots);
        HeightScale(pen, flight.AltitudeFeet);
        Dials(pen, flight.AngleOfAttackDegrees, flight.VerticalSpeedFeetPerMinute / 1000f);
        Slip(pen, flight.SideslipDegrees);

        pen.Color = DisplayColors.White;
        pen.Text(pen.Write.Start().Fraction(flight.GLoad, 1).Add('G'), -294f, 190f, 22f, DisplayPen.Align.Left);
        pen.Text(pen.Write.Start().Fraction(flight.MachNumber, 2).Add('M'), -294f, 160f, 22f, DisplayPen.Align.Left);
        pen.Text(pen.Write.Start().Add("THR ").Whole(flight.Throttle01 * 100f), 294f, 190f, 22f, DisplayPen.Align.Right);
        pen.Color = flight.Engine == EngineState.Fault ? DisplayColors.Ground : DisplayColors.White;
        pen.Text(EngineWord(flight.Engine), 294f, 160f, 22f, DisplayPen.Align.Right);
    }

    private static void Ball(DisplayPen pen, float pitch, float roll)
    {
        Span<Vector2> outline = stackalloc Vector2[BallCorners];
        Outline(outline, BallSide);
        pen.Color = DisplayColors.Sky;
        pen.Fill(outline);

        pen.ClipTo(outline);
        pen.MoveTo(0f, BallY, roll);
        float horizon = -pitch * UnitsPerDegree;
        pen.Color = DisplayColors.Ground;
        if (horizon > -BallRadius)
            pen.FillRect(0f, (Mathf.Min(horizon, BallRadius) - BallRadius) * 0.5f - 20f, 500f, Mathf.Min(horizon, BallRadius) + BallRadius + 40f);

        pen.Use(DisplayColors.White, 3.4f);
        int first = Mathf.CeilToInt((pitch - 24f) / 5f);
        int last = Mathf.FloorToInt((pitch + 24f) / 5f);
        for (int i = first; i <= last; i++)
        {
            if (i == 0)
                continue;
            float y = (i * 5f - pitch) * UnitsPerDegree;
            bool major = i % 2 == 0;
            float half = major ? 50f : 23f;
            pen.Line(-half, y, half, y);
            if (!major || Mathf.Abs(y) > 150f)
                continue;
            int value = Mathf.Abs(i * 5);
            value = value > 90 ? 180 - value : value;
            pen.Text(pen.Write.Start().Whole(value), -73f, y, 20f);
            pen.Text(pen.Write.Start().Whole(value), 73f, y, 20f);
        }

        // The horizon runs past the straight sides.
        Span<Vector2> wide = stackalloc Vector2[BallCorners];
        Outline(wide, BallSide + 18f);
        pen.ClipTo(wide);
        pen.Width = 4.2f;
        pen.Line(-BallRadius, horizon, BallRadius, horizon);
        pen.ClipOff();
        pen.Home();

        pen.Width = 3.4f;
        pen.Polyline(outline, true);
    }

    private static void Outline(Span<Vector2> outline, float side)
    {
        float end = Mathf.Asin(side / BallRadius) * Mathf.Rad2Deg;
        int half = outline.Length / 2;
        for (int i = 0; i < half; i++)
        {
            float angle = Mathf.Lerp(end, -end, i / (half - 1f));
            Vector2 point = DisplayPen.Compass(angle) * BallRadius;
            outline[i] = new Vector2(point.x, BallY + point.y);
            outline[half + i] = new Vector2(-point.x, BallY - point.y);
        }
    }

    private static void BankScale(DisplayPen pen, float roll)
    {
        pen.Use(DisplayColors.White, 4.4f);
        ReadOnlySpan<float> marks = stackalloc float[] { 10f, 20f, 30f, 45f, 60f };
        foreach (float mark in marks)
        {
            float length = mark == 30f || mark == 60f ? 22f : 13f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 direction = DisplayPen.Compass(mark * side);
                Vector2 from = direction * (BallRadius + 3f);
                Vector2 to = direction * (BallRadius + length);
                pen.Line(from.x, BallY + from.y, to.x, BallY + to.y);
            }
        }

        // Points straight up. Past the scale it stays at the end, drawn hollow.
        bool inside = Mathf.Abs(roll) <= 60f;
        pen.Use(DisplayColors.Yellow, 3.4f);
        pen.MoveTo(0f, BallY, Mathf.Clamp(roll, -60f, 60f));
        pen.Triangle(-12f, BallRadius + 20f, 12f, BallRadius + 20f, 0f, BallRadius + 3f, inside);
        pen.Home();
    }

    private static void Wings(DisplayPen pen)
    {
        pen.Color = DisplayColors.Yellow;
        for (int side = -1; side <= 1; side += 2)
        {
            pen.FillRect(82f * side, BallY, 92f, 8f);
            pen.FillRect(39.5f * side, BallY - 5f, 7f, 18f);
        }
        pen.Use(DisplayColors.White, 3.4f);
        pen.Line(-8f, BallY - 8f, 0f, BallY);
        pen.Line(8f, BallY - 8f, 0f, BallY);
    }

    private static void Heading(DisplayPen pen, float heading)
    {
        const float unitsPerDegree = 8.9f;
        pen.Color = DisplayColors.White;
        int first = Mathf.CeilToInt((heading - 16f) / 2f);
        int last = Mathf.FloorToInt((heading + 16f) / 2f);
        for (int i = first; i <= last; i++)
        {
            float x = (i * 2f - heading) * unitsPerDegree;
            bool major = i % 5 == 0;
            pen.Dot(x, 261f, major ? 4.2f : 2.6f);
            if (major)
                pen.Text(pen.Write.Start().Whole(Mathf.Repeat(i / 5, 36), 2), x, 284f, 22f);
        }
        pen.Use(DisplayColors.White, 3.4f);
        pen.Rect(0f, 233f, 92f, 36f);
        pen.Text(pen.Write.Start().Degrees(heading).Add('°'), 1f, 233f, 25f);
    }

    private static void SpeedScale(DisplayPen pen, float knots)
    {
        Scale(pen, knots / 10f, -1f, true);
        Pointer(pen, -1f);
        pen.Text(pen.Write.Start().Whole(knots), -249f, BallY, 27f);
    }

    private static void HeightScale(DisplayPen pen, float feet)
    {
        Scale(pen, feet / 100f, 1f, false);
        Pointer(pen, 1f);
        int rounded = Mathf.RoundToInt(feet / 10f) * 10;
        int thousands = rounded / 1000;
        if (thousands == 0)
        {
            pen.Text(pen.Write.Start().Whole(rounded), 250f, BallY, 27f);
            return;
        }
        // Thousands large, the rest smaller.
        pen.Text(pen.Write.Start().Whole(Mathf.Abs(rounded) % 1000, 3), 291f, BallY - 3f, 20f, DisplayPen.Align.Right);
        pen.Text(pen.Write.Start().Whole(thousands), 242f, BallY, 26f, DisplayPen.Align.Right);
    }

    /// <summary>Moving row of dots, one per 10 knots or 100 feet, with a number at every fifth.</summary>
    private static void Scale(DisplayPen pen, float value, float side, bool knots)
    {
        pen.Color = DisplayColors.White;
        int first = Mathf.CeilToInt(value - ScaleReach / ScaleStep);
        int last = Mathf.FloorToInt(value + ScaleReach / ScaleStep);
        for (int i = first; i <= last; i++)
        {
            if (knots && i < 0)
                continue;
            float y = (i - value) * ScaleStep;
            bool major = i % 5 == 0;
            pen.Dot(ScaleX * side, BallY + y, major ? 4.2f : 2.6f);
            if (!major || Mathf.Abs(y) < 40f)
                continue;
            DisplayText number = knots ? pen.Write.Start().Whole(i * 10) : pen.Write.Start().Fraction(i * 0.1f, 1);
            pen.Text(number, (ScaleX + 14f) * side, BallY + y, 20f, side < 0f ? DisplayPen.Align.Right : DisplayPen.Align.Left);
        }
    }

    private static void Pointer(DisplayPen pen, float side)
    {
        Span<Vector2> box = stackalloc Vector2[5];
        box[0] = new Vector2((ScaleX + 5f) * side, BallY);
        box[1] = new Vector2((ScaleX + 20f) * side, BallY + 21f);
        box[2] = new Vector2(298f * side, BallY + 21f);
        box[3] = new Vector2(298f * side, BallY - 21f);
        box[4] = new Vector2((ScaleX + 20f) * side, BallY - 21f);
        if (side > 0f)
            box.Reverse();
        pen.Color = DisplayColors.Background;
        pen.Fill(box);
        pen.Use(DisplayColors.White, 3.4f);
        pen.Polyline(box, true);
    }

    /// <summary>Left: angle of attack. Right: climb in thousands of feet per minute.</summary>
    private static void Dials(DisplayPen pen, float angleOfAttack, float climb)
    {
        Dial(pen, -1f, (25f - Mathf.Clamp(angleOfAttack, -5f, 25f)) * 6f);
        for (int value = 0; value <= 20; value += 10)
            DialNumber(pen, -1f, (25f - value) * 6f, value);

        Dial(pen, 1f, ClimbAngle(climb));
        for (int value = -1; value <= 1; value++)
            DialNumber(pen, 1f, ClimbAngle(value), value);
        DialNumber(pen, 1f, 5f, 3f);
        DialNumber(pen, 1f, 175f, -3f);
    }

    private static float ClimbAngle(float climb)
    {
        float size = Mathf.Min(Mathf.Abs(climb), 3f);
        float swing = size < 1f ? size * 50f : 50f + (size - 1f) * 20f;
        return 90f - Mathf.Sign(climb) * swing;
    }

    private static void Dial(DisplayPen pen, float side, float needle)
    {
        const float x = 254f;
        const float y = -180f;
        pen.Use(DisplayColors.White, 3f);
        pen.Arc(x * side, y, 36f, 0f, -180f * side);
        pen.Arc(x * side, y, 45f, 0f, -180f * side);
        Vector2 direction = DisplayPen.Compass(-needle * side);
        pen.Use(DisplayColors.Green, 7f);
        pen.Line(x * side - direction.x * 4f, y - direction.y * 4f, x * side + direction.x * 38f, y + direction.y * 38f);
    }

    private static void DialNumber(DisplayPen pen, float side, float angle, float value)
    {
        Vector2 place = DisplayPen.Compass(-angle * side) * 63f;
        pen.Color = DisplayColors.White;
        pen.Text(pen.Write.Start().Whole(value), 254f * side + place.x, -180f + place.y, 18f);
    }

    private static void Slip(DisplayPen pen, float degrees)
    {
        const float y = -203f;
        pen.Use(DisplayColors.White, 3.4f);
        pen.Rect(0f, y, 224f, 25f);
        for (int i = -2; i <= 2; i++)
        {
            if (i != 0)
                pen.Line(i * 43f, y - 5f, i * 43f, y + 5f);
        }
        float x = Mathf.Clamp(degrees * 17f, -98f, 98f);
        pen.Color = DisplayColors.Yellow;
        pen.Triangle(x - 12f, y - 9f, x + 12f, y - 9f, x, y + 10f, true);
    }

    private static string EngineWord(EngineState engine)
    {
        switch (engine)
        {
            case EngineState.Off: return "OFF";
            case EngineState.Starting: return "START";
            case EngineState.Idle: return "IDLE";
            case EngineState.Running: return "RUN";
            case EngineState.Afterburner: return "AB";
            default: return "FAULT";
        }
    }
}
