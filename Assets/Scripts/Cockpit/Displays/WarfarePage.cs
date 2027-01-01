using System;
using UnityEngine;

/// <summary>EW: the surroundings from above with the route, the radar's view and the contacts.</summary>
public static class WarfarePage
{
    private const float CenterY = 14f;
    private const float Radius = 226f;
    private const float InnerRadius = Radius * 0.5f;

    private static readonly string[] CompassWords = { "N", "E", "S", "W" };

    public static void Draw(DisplayPen pen, DisplayData data)
    {
        float heading = data.Flight.HeadingDegrees;
        Rings(pen, heading, data.MapRangeNm);

        Span<Vector2> ring = stackalloc Vector2[48];
        for (int i = 0; i < ring.Length; i++)
            ring[i] = DisplayPen.Compass(-7.5f * i) * Radius + new Vector2(0f, CenterY);
        pen.ClipTo(ring);
        Route(pen, data, heading);
        Contacts(pen, data, heading);
        pen.ClipOff();

        if (data.HasWaypoint)
        {
            data.LocateWaypoint(out float bearing, out _);
            pen.MoveTo(0f, CenterY, heading - bearing);
            pen.Use(DisplayColors.White, 3.4f);
            Span<Vector2> shield = stackalloc Vector2[5];
            shield[0] = new Vector2(-9f, InnerRadius + 4f);
            shield[1] = new Vector2(9f, InnerRadius + 4f);
            shield[2] = new Vector2(9f, InnerRadius + 15f);
            shield[3] = new Vector2(0f, InnerRadius + 25f);
            shield[4] = new Vector2(-9f, InnerRadius + 15f);
            pen.Polyline(shield, true);
            pen.Home();
        }

        pen.Color = DisplayColors.Green;
        MfdPages.Jet(pen, 0f, CenterY, 21f, true);
        pen.Color = DisplayColors.White;
        pen.Text(pen.Write.Start().Degrees(heading).Add('°'), -51f, CenterY, 18f);
        pen.Text(pen.Write.Start().Add('G').Whole(data.GroundSpeedKnots), 51f, CenterY, 18f);
    }

    private static void Rings(DisplayPen pen, float heading, float range)
    {
        const float edge = DisplayData.RadarCoverage;
        pen.Use(DisplayColors.White, 3.4f);
        pen.Arc(0f, CenterY, Radius, edge, 360f - edge);
        pen.Circle(0f, CenterY, InnerRadius);
        for (int i = 0; i < 12; i++)
        {
            Vector2 direction = DisplayPen.Compass(i * 30f - heading);
            float inner = InnerRadius - (i % 3 == 0 ? 0f : 9f);
            pen.Line(direction.x * inner, CenterY + direction.y * inner, direction.x * InnerRadius, CenterY + direction.y * InnerRadius);
            if (i % 3 == 0)
                pen.Text(CompassWords[i / 3], direction.x * (InnerRadius - 17f), CenterY + direction.y * (InnerRadius - 17f), 20f);
        }

        pen.Use(DisplayColors.Green, 3.4f);
        pen.Arc(0f, CenterY, Radius, -edge, edge);
        Vector2 limit = DisplayPen.Compass(edge);
        pen.Line(limit.x * 24f, CenterY + limit.y * 24f, limit.x * Radius, CenterY + limit.y * Radius);
        pen.Line(-limit.x * 24f, CenterY + limit.y * 24f, -limit.x * Radius, CenterY + limit.y * Radius);

        pen.Color = DisplayColors.White;
        pen.Text(pen.Write.Start().Whole(range), 196f, CenterY + 176f, 23f);
    }

    private static void Route(DisplayPen pen, DisplayData data, float heading)
    {
        if (data.Waypoints == null)
            return;
        const float circle = 10f;
        pen.Use(DisplayColors.White, 3.4f);
        Vector2 previous = default;
        for (int i = 0; i < data.Waypoints.Length; i++)
        {
            NavigationWaypoint waypoint = data.Waypoints[i];
            Vector2 place = Place(data, waypoint.NorthNm, waypoint.EastNm, heading);
            Vector2 leg = place - previous;
            if (i > 0 && leg.magnitude > circle * 2f)
            {
                Vector2 gap = leg.normalized * (circle + 1.7f);
                pen.Line(previous.x + gap.x, previous.y + gap.y, place.x - gap.x, place.y - gap.y);
            }
            previous = place;
        }

        // The numbers come last, with a dark edge, so that they stay readable on top of lines.
        for (int i = 0; i < data.Waypoints.Length; i++)
        {
            Vector2 place = Place(data, data.Waypoints[i].NorthNm, data.Waypoints[i].EastNm, heading);
            bool active = i == data.ActiveWaypoint;
            float numberX = place.x + (i < 9 ? 23f : 30f);
            pen.Color = DisplayColors.Background;
            pen.Text(pen.Write.Start().Whole(i + 1), numberX, place.y, 20f, DisplayPen.Align.Center, 3.5f);
            pen.Color = active ? DisplayColors.Yellow : DisplayColors.White;
            pen.Circle(place.x, place.y, circle);
            if (active)
                pen.Dot(place.x, place.y, 4.5f);
            pen.Text(pen.Write.Start().Whole(i + 1), numberX, place.y, 20f);
        }
    }

    private static void Contacts(DisplayPen pen, DisplayData data, float heading)
    {
        if (data.Contacts == null)
            return;
        for (int i = 0; i < data.Contacts.Length; i++)
        {
            RadarContact contact = data.Contacts[i];
            if (!data.Sees(contact, out _, out _))
                continue;
            Vector2 place = Place(data, contact.NorthNm, contact.EastNm, heading);
            pen.Use(i == data.Target ? DisplayColors.Yellow : DisplayColors.Green, 3.4f);
            pen.Rect(place.x, place.y, 15f, 15f);
            Vector2 way = DisplayPen.Compass(contact.HeadingDegrees - heading);
            pen.Line(place.x + way.x * 10f, place.y + way.y * 10f, place.x + way.x * 24f, place.y + way.y * 24f);
            if (i == data.Target)
                pen.Circle(place.x, place.y, 17f);
        }
    }

    private static Vector2 Place(DisplayData data, float northNm, float eastNm, float heading)
    {
        data.Locate(northNm, eastNm, out float bearing, out float distance);
        return DisplayPen.Compass(bearing - heading) * (distance / data.MapRangeNm * Radius) + new Vector2(0f, CenterY);
    }
}
