using System;
using UnityEngine;

/// <summary>
/// The head-up display. Page units are degrees from the jet's nose, so that every symbol lies on
/// the thing outside that it stands for. The glass reaches 6 up and 13.7 down. Each eye looks
/// through it from its own side, so only the middle 7.2 to the left and right are there for both.
/// </summary>
public static class HudPage
{
    private const float LineWidth = 0.085f;
    private const float ScaleY = -3.9f;
    private const float ScaleReach = 3.4f;
    private const float ScaleStep = 0.36f;
    private const float SpeedX = -4.35f;
    private const float HeightX = 4.15f;
    private const float HeadingY = -11.55f;
    private const float HeadingReach = 4.2f;
    private const float HeadingStep = 0.24f;
    private const float LadderReach = 3.9f;
    private const float LadderBottom = -9.9f;
    private const float LadderTop = 6.5f;
    private const float MaximumLoad = 9f;

    public static void Draw(DisplayPen pen, DisplayData data)
    {
        FlightDataSnapshot flight = data.Flight;
        pen.Clear();
        pen.Width = LineWidth;

        Vector2 path = FlightPath(pen, flight.AngleOfAttackDegrees, flight.SideslipDegrees);
        Ladder(pen, flight.PitchDegrees, flight.RollDegrees, path);
        Nose(pen);
        SpeedScale(pen, flight.IndicatedAirspeedKnots);
        HeightScale(pen, flight.AltitudeFeet);
        HeadingScale(pen, flight.HeadingDegrees);

        pen.Text(pen.Write.Start().Fraction(flight.GLoad, 1).Add(' ').Fraction(MaximumLoad, 1), SpeedX, 0.35f, 0.55f, DisplayPen.Align.Right);
        pen.Text(pen.Write.Start().Fraction(flight.MachNumber, 2).Add('M'), -7f, -8.3f, 0.55f, DisplayPen.Align.Left);
        pen.Text("NAV", -7f, -9.25f, 0.55f, DisplayPen.Align.Left);
        if (data.HasWaypoint)
            Waypoint(pen, data);
        if (data.TryGetTarget(out RadarContact target) && data.TrySight(target, out Vector2 place))
            pen.Rect(place.x, place.y, 1.3f, 1.3f);
    }

    /// <summary>Where the nose points: two wings with a W between them.</summary>
    private static void Nose(DisplayPen pen)
    {
        Span<Vector2> mark = stackalloc Vector2[7];
        mark[0] = new Vector2(-1.05f, 0f);
        mark[1] = new Vector2(-0.46f, 0f);
        mark[2] = new Vector2(-0.23f, -0.46f);
        mark[3] = new Vector2(0f, 0f);
        mark[4] = new Vector2(0.23f, -0.46f);
        mark[5] = new Vector2(0.46f, 0f);
        mark[6] = new Vector2(1.05f, 0f);
        pen.Polyline(mark);
    }

    /// <summary>
    /// Lines at every 5 degrees, solid above the horizon and dashed below it. They slide sideways,
    /// so that the flight path marker stays in the gap.
    /// </summary>
    private static void Ladder(DisplayPen pen, float pitch, float roll, Vector2 path)
    {
        var along = new Vector2(Mathf.Cos(roll * Mathf.Deg2Rad), Mathf.Sin(roll * Mathf.Deg2Rad));
        var across = new Vector2(-along.y, along.x);
        Vector2 middle = along * Vector2.Dot(along, path);
        pen.MoveTo(middle.x, middle.y, roll);
        Span<Vector2> window = stackalloc Vector2[4];
        window[0] = new Vector2(-LadderReach, LadderBottom);
        window[1] = new Vector2(LadderReach, LadderBottom);
        window[2] = new Vector2(LadderReach, LadderTop);
        window[3] = new Vector2(-LadderReach, LadderTop);
        pen.ClipTo(window);
        float horizon = Tangent(-pitch);
        pen.Line(-LadderReach, horizon, -0.75f, horizon);
        pen.Line(0.75f, horizon, LadderReach, horizon);

        int first = Mathf.CeilToInt((pitch - 14f) / 5f);
        int last = Mathf.FloorToInt((pitch + 14f) / 5f);
        for (int i = first; i <= last; i++)
        {
            if (i == 0)
                continue;
            float y = Tangent(i * 5f - pitch);
            // Past the vertical the numbers go down again and the horizon is on the other side.
            bool upsideDown = Mathf.Abs(i) > 18;
            int value = upsideDown ? 180 - Mathf.Abs(i * 5) : Mathf.Abs(i * 5);
            float hook = i > 0 == upsideDown ? 0.35f : -0.35f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 number = middle + along * (3.2f * side) + across * y;
                if (Mathf.Abs(number.x) > LadderReach - 0.35f || number.y < LadderBottom + 0.3f || number.y > LadderTop - 0.3f)
                    continue;
                pen.Text(pen.Write.Start().Whole(value), 3.2f * side, y, 0.5f);
                pen.Line(2.6f * side, y, 2.6f * side, y + hook);
                if (i > 0)
                    pen.Line(1.15f * side, y, 2.6f * side, y);
                for (int dash = 0; i < 0 && dash < 3; dash++)
                    pen.Line((1.15f + dash * 0.54f) * side, y, (1.52f + dash * 0.54f) * side, y);
            }
        }
        pen.ClipOff();
        pen.Home();
    }

    /// <summary>Where the jet is really going. At the edge of the picture it stops and gets a cross.</summary>
    private static Vector2 FlightPath(DisplayPen pen, float angleOfAttack, float sideslip)
    {
        float x = Tangent(Mathf.Clamp(sideslip, -60f, 60f));
        float y = Tangent(Mathf.Clamp(-angleOfAttack, -60f, 60f));
        var place = new Vector2(Mathf.Clamp(x, -3f, 3f), Mathf.Clamp(y, -9.2f, 4.6f));
        pen.MoveTo(place.x, place.y);
        pen.Circle(0f, 0f, 0.36f);
        pen.Line(-0.95f, 0f, -0.36f, 0f);
        pen.Line(0.36f, 0f, 0.95f, 0f);
        pen.Line(0f, 0.36f, 0f, 0.75f);
        if (place.x != x || place.y != y)
        {
            pen.Line(-0.6f, -0.6f, 0.6f, 0.6f);
            pen.Line(-0.6f, 0.6f, 0.6f, -0.6f);
        }
        pen.Home();
        return place;
    }

    private static void SpeedScale(DisplayPen pen, float knots)
    {
        float value = knots / 10f;
        for (int i = Mathf.Max(0, First(value)); i <= Last(value); i++)
        {
            float y = ScaleY + (i - value) * ScaleStep;
            bool major = i % 5 == 0;
            pen.Line(SpeedX, y, SpeedX - (major ? 0.5f : 0.28f), y);
            if (major && Mathf.Abs(y - ScaleY) > 1f)
                pen.Text(pen.Write.Start().Whole(i), SpeedX - 0.7f, y, 0.5f, DisplayPen.Align.Right);
        }
        ValueBox(pen, SpeedX - 1.7f, 1.8f);
        pen.Text(pen.Write.Start().Whole(knots), SpeedX - 1.7f, ScaleY, knots < 1000f ? 0.62f : 0.5f);
    }

    private static void HeightScale(DisplayPen pen, float feet)
    {
        float value = feet / 100f;
        for (int i = First(value); i <= Last(value); i++)
        {
            float y = ScaleY + (i - value) * ScaleStep;
            bool major = i % 5 == 0;
            pen.Line(HeightX, y, HeightX + (major ? 0.5f : 0.28f), y);
            if (!major || Mathf.Abs(y - ScaleY) <= 1f)
                continue;
            DisplayText number = pen.Write.Start();
            if (i < 0)
                number.Add('-');
            number.Whole(Mathf.Abs(i) / 10).Add(',').Whole(Mathf.Abs(i) % 10);
            pen.Text(number, HeightX + 0.7f, y, 0.5f, DisplayPen.Align.Left);
        }
        ValueBox(pen, HeightX + 1.8f, 2.5f);
        pen.Text(pen.Write.Start().Whole(Mathf.Round(feet / 10f) * 10f, 1, true), HeightX + 1.8f, ScaleY, 0.5f);
    }

    private static void HeadingScale(DisplayPen pen, float heading)
    {
        int first = Mathf.CeilToInt((heading - HeadingReach / HeadingStep) / 5f);
        int last = Mathf.FloorToInt((heading + HeadingReach / HeadingStep) / 5f);
        pen.Line(-HeadingReach, HeadingY, HeadingReach, HeadingY);
        for (int i = first; i <= last; i++)
        {
            float x = (i * 5f - heading) * HeadingStep;
            bool major = i % 2 == 0;
            pen.Line(x, HeadingY, x, HeadingY + (major ? 0.5f : 0.28f));
            if (major)
                pen.Text(pen.Write.Start().Whole(Mathf.Repeat(i / 2, 36), 2), x, HeadingY + 0.95f, 0.5f);
        }
        pen.Rect(0f, HeadingY - 1.1f, 2f, 0.98f);
        pen.Text(pen.Write.Start().Degrees(heading), 0f, HeadingY - 1.1f, 0.62f);
    }

    /// <summary>Bearing, distance and flying time to the waypoint, and its place on the heading scale.</summary>
    private static void Waypoint(DisplayPen pen, DisplayData data)
    {
        data.LocateWaypoint(out float bearing, out float distance);
        pen.Text(pen.Write.Start().Degrees(bearing).Add("°/").Distance(distance), HeightX, -8.3f, 0.5f, DisplayPen.Align.Left);
        float speed = data.GroundSpeedKnots;
        DisplayText text = pen.Write.Start();
        float seconds = speed > 30f ? distance / speed * 3600f : 6000f;
        if (seconds < 6000f)
            text.Whole(Mathf.Floor(seconds / 60f), 2).Add(':').Whole(Mathf.Floor(seconds % 60f), 2);
        else
            text.Add("--:--");
        pen.Text(text, HeightX, -9.25f, 0.5f, DisplayPen.Align.Left);

        float x = Mathf.Clamp(Mathf.DeltaAngle(data.Flight.HeadingDegrees, bearing) * HeadingStep, -HeadingReach, HeadingReach);
        pen.Triangle(x - 0.26f, HeadingY - 0.5f, x + 0.26f, HeadingY - 0.5f, x, HeadingY - 0.08f, true);
    }

    private static void ValueBox(DisplayPen pen, float x, float width) => pen.Rect(x, ScaleY, width, 0.98f);

    private static int First(float value) => Mathf.CeilToInt(value - ScaleReach / ScaleStep);

    private static int Last(float value) => Mathf.FloorToInt(value + ScaleReach / ScaleStep);

    /// <summary>Page units grow like the tangent, as on a flat picture in front of the eye.</summary>
    private static float Tangent(float degrees) => Mathf.Tan(degrees * Mathf.Deg2Rad) * Mathf.Rad2Deg;
}
