using UnityEngine;

public class RadarOrb : MonoBehaviour
{
    [SerializeField, Min(0.0001f)] private float m_area = 1f; // radar cross section, m^2
    [SerializeField, Min(0f)] private float m_size = 10f;     // physical size, m

    public float Area => m_area;
    public Vector3 Position => transform.position;

     private static readonly System.Collections.Generic.List<RadarOrb> s_active = new();
     public static System.Collections.Generic.IReadOnlyList<RadarOrb> Active => s_active;

     private void OnEnable() => s_active.Add(this);
     private void OnDisable() => s_active.Remove(this);

    // Call once per radar sweep, not every frame
    public Vector3 GetNoisyData(Vector3 radarPosition, RadarSettings s)
    {
        Vector3 offset = (Position - radarPosition) * s.metersPerUnit;
        float range = offset.magnitude;
        if (range < 0.001f) return Position;

        float azimuth = Mathf.Atan2(offset.x, offset.z);
        float elevation = Mathf.Asin(Mathf.Clamp(offset.y / range, -1f, 1f));

        float snr = s.Snr(m_area, range);
        float angleSigma = s.AngleSigma(snr) * s.errorMultiplier;

        range += Gaussian() * s.RangeSigma(snr) * s.errorMultiplier;
        azimuth += Gaussian() * angleSigma;
        elevation += Gaussian() * angleSigma;

        float flat = Mathf.Cos(elevation);
        Vector3 measured = range * new Vector3(
            flat * Mathf.Sin(azimuth),
            Mathf.Sin(elevation),
            flat * Mathf.Cos(azimuth));

        // Glint: the echo's apparent center wanders across the airframe
        Vector3 glint = new Vector3(Gaussian(), Gaussian(), Gaussian())
                        * (s.glintFactor * m_size * s.errorMultiplier);

        return radarPosition + (measured + glint) / s.metersPerUnit;
    }

    // Normal distribution, mean 0, standard deviation 1 (Box-Muller)
    private static float Gaussian()
    {
        float u = Mathf.Max(Random.value, 1e-6f);
        float v = Random.value;
        return Mathf.Sqrt(-2f * Mathf.Log(u)) * Mathf.Cos(2f * Mathf.PI * v);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(Position, Mathf.Sqrt(m_area) * 0.25f);
    }
}