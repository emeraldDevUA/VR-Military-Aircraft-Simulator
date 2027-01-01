using UnityEngine;

/// <summary>Everything the display pages show, collected once per picture.</summary>
public sealed class DisplayData
{
    private const float FeetPerNm = 6076.12f;

    public FlightDataSnapshot Flight;

    public float NorthNm;
    public float EastNm;
    public NavigationWaypoint[] Waypoints;
    public int ActiveWaypoint;
    /// <summary>Where the jet was when the active waypoint was chosen. The course runs from there.</summary>
    public float LegNorthNm;
    public float LegEastNm;

    public RadarContact[] Contacts;
    /// <summary>Index of the chosen contact, -1 without one.</summary>
    public int Target = -1;

    public float MapRangeNm = 20f;
    public float RadarRangeNm = 20f;

    /// <summary>Half of the angle that the radar searches, in degrees.</summary>
    public const float RadarCoverage = 60f;

    /// <summary>Running time in seconds.</summary>
    public float Time;
    /// <summary>Seconds since midnight.</summary>
    public int Clock;

    public string Entry = string.Empty;
    public string Message = string.Empty;

    public bool HasWaypoint => Waypoints != null && ActiveWaypoint >= 0 && ActiveWaypoint < Waypoints.Length;

    /// <summary>True airspeed along the ground, from the Mach number and the standard atmosphere.</summary>
    public float GroundSpeedKnots
    {
        get
        {
            float temperature = Mathf.Max(0.7519f, 1f - 6.8756e-6f * Flight.AltitudeFeet);
            float speed = Flight.MachNumber * 661.47f * Mathf.Sqrt(temperature);
            float climb = Flight.VerticalSpeedFeetPerMinute * 60f / FeetPerNm;
            return Mathf.Sqrt(Mathf.Max(0f, speed * speed - climb * climb));
        }
    }

    /// <summary>Direction and distance from the jet to a place on the map.</summary>
    public void Locate(float northNm, float eastNm, out float bearing, out float distanceNm)
    {
        float north = northNm - NorthNm;
        float east = eastNm - EastNm;
        distanceNm = Mathf.Sqrt(north * north + east * east);
        bearing = distanceNm < 0.001f ? Flight.HeadingDegrees : Mathf.Repeat(Mathf.Atan2(east, north) * Mathf.Rad2Deg, 360f);
    }

    public void LocateWaypoint(out float bearing, out float distanceNm)
    {
        NavigationWaypoint waypoint = Waypoints[ActiveWaypoint];
        Locate(waypoint.NorthNm, waypoint.EastNm, out bearing, out distanceNm);
    }

    /// <summary>Course of the leg to the active waypoint and how far the jet is to the right of it.</summary>
    public void Leg(out float course, out float rightNm)
    {
        NavigationWaypoint waypoint = Waypoints[ActiveWaypoint];
        float north = waypoint.NorthNm - LegNorthNm;
        float east = waypoint.EastNm - LegEastNm;
        float length = Mathf.Sqrt(north * north + east * east);
        if (length < 0.05f)
        {
            LocateWaypoint(out course, out _);
            rightNm = 0f;
            return;
        }
        course = Mathf.Repeat(Mathf.Atan2(east, north) * Mathf.Rad2Deg, 360f);
        rightNm = ((EastNm - LegEastNm) * north - (NorthNm - LegNorthNm) * east) / length;
    }

    /// <summary>Whether the radar sees a contact, and where.</summary>
    public bool Sees(in RadarContact contact, out float rangeNm, out float azimuth)
    {
        Locate(contact.NorthNm, contact.EastNm, out float bearing, out rangeNm);
        azimuth = Mathf.DeltaAngle(Flight.HeadingDegrees, bearing);
        return rangeNm <= RadarRangeNm && Mathf.Abs(azimuth) <= RadarCoverage;
    }

    public bool TryGetTarget(out RadarContact target)
    {
        bool found = Contacts != null && Target >= 0 && Target < Contacts.Length;
        target = found ? Contacts[Target] : default;
        return found;
    }

    /// <summary>How fast the jet and a contact come closer, in knots.</summary>
    public float ClosingSpeed(in RadarContact contact)
    {
        Locate(contact.NorthNm, contact.EastNm, out float bearing, out _);
        return GroundSpeedKnots * Mathf.Cos((Flight.HeadingDegrees - bearing) * Mathf.Deg2Rad)
            - contact.SpeedKnots * Mathf.Cos((contact.HeadingDegrees - bearing) * Mathf.Deg2Rad);
    }

    /// <summary>Direction to a contact in degrees from the nose, as seen through the head-up display.</summary>
    public bool TrySight(in RadarContact contact, out Vector2 place)
    {
        Locate(contact.NorthNm, contact.EastNm, out float bearing, out float distance);
        float azimuth = (bearing - Flight.HeadingDegrees) * Mathf.Deg2Rad;
        float pitch = Flight.PitchDegrees * Mathf.Deg2Rad;
        float roll = Flight.RollDegrees * Mathf.Deg2Rad;
        float ahead = Mathf.Cos(azimuth) * distance;
        float right = Mathf.Sin(azimuth) * distance;
        float up = (contact.AltitudeFeet - Flight.AltitudeFeet) / FeetPerNm;
        float forward = ahead * Mathf.Cos(pitch) + up * Mathf.Sin(pitch);
        float above = up * Mathf.Cos(pitch) - ahead * Mathf.Sin(pitch);
        place = new Vector2(right * Mathf.Cos(roll) - above * Mathf.Sin(roll),
            right * Mathf.Sin(roll) + above * Mathf.Cos(roll)) * (Mathf.Rad2Deg / Mathf.Max(forward, 0.001f));
        return forward > 0.05f;
    }
}
