
using UnityEngine;

public static class CoordinateConverter
{
    // ---------- 2D ----------

    /// <summary>Polar (radius, angle in radians) to Cartesian.</summary>
    public static Vector2 PolarToCartesian(float radius, float angleRad)
    {
        return new Vector2(
            radius * Mathf.Cos(angleRad),
            radius * Mathf.Sin(angleRad));
    }

    /// <summary>Cartesian to polar. Angle in (-PI, PI], counter-clockwise from +X.</summary>
    public static (float radius, float angleRad) CartesianToPolar(Vector2 p)
    {
        return (p.magnitude, Mathf.Atan2(p.y, p.x));
    }

    // ---------- 3D ----------

    /// <summary>
    /// Spherical to Cartesian. Azimuth: clockwise from +Z (north).
    /// Elevation: angle above the XZ plane, positive toward +Y.
    /// </summary>
    public static Vector3 SphericalToCartesian(float radius, float azimuthRad, float elevationRad)
    {
        float cosEl = Mathf.Cos(elevationRad);
        return new Vector3(
            radius * cosEl * Mathf.Sin(azimuthRad),
            radius * Mathf.Sin(elevationRad),
            radius * cosEl * Mathf.Cos(azimuthRad));
    }

    /// <summary>Cartesian to spherical. Azimuth in [0, 2PI), elevation in [-PI/2, PI/2].</summary>
    public static (float radius, float azimuthRad, float elevationRad) CartesianToSpherical(Vector3 p)
    {
        float radius = p.magnitude;
        if (radius < 1e-6f)
            return (0f, 0f, 0f);

        float azimuth = Mathf.Atan2(p.x, p.z);
        if (azimuth < 0f) azimuth += 2f * Mathf.PI;

        float elevation = Mathf.Asin(Mathf.Clamp(p.y / radius, -1f, 1f));

        return (radius, azimuth, elevation);
    }
}