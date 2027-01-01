using System;
using UnityEngine;

/// <summary>HSI: compass with the course to the active waypoint.</summary>
public static class SituationPage
{
    private const float CenterY = 2f;
    private const float Radius = 168f;
    private const float DotStep = 34f;
    private const float NmPerDot = 1f;

    private static readonly string[] CompassWords = { "N", "3", "6", "E", "12", "15", "S", "21", "24", "W", "30", "33" };

    public static void Draw(DisplayPen pen, DisplayData data)
    {
        float heading = data.Flight.HeadingDegrees;
        Compass(pen, heading);

        float bearing = 0f, distance = 0f, course = 0f, right = 0f;
        if (data.HasWaypoint)
        {
            data.LocateWaypoint(out bearing, out distance);
            data.Leg(out course, out right);
            Course(pen, course - heading, right);
            Marker(pen, bearing - heading, data.ActiveWaypoint + 1);
        }
        // The dark patch keeps the jet visible in front of the white bar.
        pen.Color = DisplayColors.Background;
        pen.FillCircle(0f, CenterY, 27f);
        pen.Use(DisplayColors.White, 3f);
        MfdPages.Jet(pen, 0f, CenterY, 24f, false);

        Boxes(pen, data, heading, bearing, distance, course);
        Glide(pen);
        Steering(pen, data.HasWaypoint, Mathf.DeltaAngle(heading, bearing));
    }

    private static void Compass(DisplayPen pen, float heading)
    {
        pen.MoveTo(0f, CenterY);
        for (int i = 0; i < 72; i++)
        {
            Vector2 direction = DisplayPen.Compass(i * 5f - heading);
            float inner = Radius - (i % 2 == 0 ? 17f : 9f);
            pen.Use(DisplayColors.White, i % 2 == 0 ? 5f : 3.4f);
            pen.Line(direction.x * inner, direction.y * inner, direction.x * Radius, direction.y * Radius);
        }
        pen.Width = 6f;
        for (int i = 0; i < 4; i++)
        {
            Vector2 direction = DisplayPen.Compass(45f + i * 90f);
            pen.Line(direction.x * (Radius + 6f), direction.y * (Radius + 6f), direction.x * (Radius + 22f), direction.y * (Radius + 22f));
        }
        for (int i = 0; i < CompassWords.Length; i++)
        {
            Vector2 place = DisplayPen.Compass(i * 30f - heading) * (Radius - 44f);
            pen.Text(CompassWords[i], place.x, place.y, 23f);
        }
        pen.Home();
        pen.Width = 4.4f;
        pen.Line(0f, 220f, 0f, CenterY + Radius + 2f);
    }

    /// <summary>The needle shows the course, the white bar the side on which it lies.</summary>
    private static void Course(DisplayPen pen, float angle, float rightNm)
    {
        pen.MoveTo(0f, CenterY, -angle);
        pen.Color = DisplayColors.Blue;
        pen.Triangle(-19f, 146f, 19f, 146f, 0f, 174f, true);
        pen.FillRect(0f, 139f, 13f, 16f);
        pen.Color = DisplayColors.Yellow;
        pen.FillRect(0f, 94f, 15f, 72f);
        pen.FillRect(0f, -92f, 15f, 72f);
        pen.Use(DisplayColors.White, 4.4f);
        pen.Line(0f, -131f, 0f, -186f);
        for (int i = -2; i <= 2; i++)
        {
            if (i != 0)
                pen.Dot(i * DotStep, 0f, 4.4f);
        }
        pen.FillRect(Mathf.Clamp(-rightNm / NmPerDot, -2.25f, 2.25f) * DotStep, 0f, 11f, 108f);
        pen.Home();
    }

    /// <summary>Green arrow with the number of the waypoint, red dot on the opposite side.</summary>
    private static void Marker(DisplayPen pen, float angle, int number)
    {
        Vector2 direction = DisplayPen.Compass(angle);
        pen.Color = DisplayColors.Ground;
        pen.FillCircle(-direction.x * (Radius + 20f), CenterY - direction.y * (Radius + 20f), 13f);

        pen.MoveTo(0f, CenterY, -angle);
        Span<Vector2> arrow = stackalloc Vector2[5];
        arrow[0] = new Vector2(-16f, Radius + 7f);
        arrow[1] = new Vector2(16f, Radius + 7f);
        arrow[2] = new Vector2(16f, Radius + 31f);
        arrow[3] = new Vector2(0f, Radius + 45f);
        arrow[4] = new Vector2(-16f, Radius + 31f);
        pen.Color = DisplayColors.Background;
        pen.Fill(arrow);
        pen.Use(DisplayColors.Green, 3.8f);
        pen.Polyline(arrow, true);
        pen.Home();
        pen.Text(pen.Write.Start().Whole(number), direction.x * (Radius + 21f), CenterY + direction.y * (Radius + 21f), 18f);
    }

    private static void Boxes(DisplayPen pen, DisplayData data, float heading, float bearing, float distance, float course)
    {
        pen.Use(DisplayColors.White, 3.4f);
        pen.Rect(0f, 254f, 92f, 68f);
        pen.Text("NAV", 0f, 270f, 23f);
        pen.Text(pen.Write.Start().Degrees(heading).Add('°'), 1f, 238f, 23f);

        pen.Use(DisplayColors.Green, 4.2f);
        pen.Rect(-220f, 254f, 152f, 72f);
        pen.Rect(220f, 254f, 152f, 72f);
        pen.Color = DisplayColors.White;
        pen.Text("TCN", -220f, 271f, 22f);
        pen.Text("···°/··.·", -220f, 238f, 21f);
        if (data.HasWaypoint)
        {
            pen.Text(pen.Write.Start().Add("STPT ").Whole(data.ActiveWaypoint + 1), 220f, 271f, 22f);
            pen.Text(pen.Write.Start().Degrees(bearing).Add("°/").Distance(distance), 220f, 238f, 21f);
        }
        else
        {
            pen.Text("STPT -", 220f, 271f, 22f);
            pen.Text("---°/--.-", 220f, 238f, 21f);
        }

        pen.Width = 3.4f;
        pen.Text("HDG", -240f, -189f, 22f);
        pen.Rect(-240f, -228f, 84f, 36f);
        pen.Text(pen.Write.Start().Degrees(heading).Add('°'), -239f, -228f, 23f);
        pen.Text("CRS", 240f, -189f, 22f);
        pen.Rect(240f, -228f, 84f, 36f);
        DisplayText number = data.HasWaypoint ? pen.Write.Start().Degrees(course) : pen.Write.Start().Dashes(3);
        pen.Text(number.Add('°'), 241f, -228f, 23f);
    }

    /// <summary>Height scale of the landing aid. It stays empty without a signal.</summary>
    private static void Glide(DisplayPen pen)
    {
        pen.Use(DisplayColors.White, 3f);
        pen.Rect(238f, CenterY, 20f, 208f);
        for (int i = -2; i <= 2; i++)
        {
            if (i != 0)
                pen.Line(231f, CenterY + i * 39f, 245f, CenterY + i * 39f);
        }
    }

    /// <summary>The small jet shows how far to turn to the waypoint, 15 degrees to each side.</summary>
    private static void Steering(DisplayPen pen, bool shown, float turn)
    {
        pen.Use(DisplayColors.White, 4f);
        pen.Line(-120f, -205f, 120f, -205f);
        pen.Width = 3.4f;
        for (int i = -3; i <= 3; i++)
            pen.Line(i * 40f, -205f, i * 40f, -217f);
        pen.Text("15", -145f, -206f, 19f);
        pen.Text("15", 145f, -206f, 19f);
        if (!shown)
            return;
        pen.Color = DisplayColors.Green;
        MfdPages.Jet(pen, Mathf.Clamp(turn, -15f, 15f) * 8f, -234f, 15f, true);
    }
}
