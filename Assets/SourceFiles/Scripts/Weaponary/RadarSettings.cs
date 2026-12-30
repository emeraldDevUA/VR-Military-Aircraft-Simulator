using UnityEngine;

[CreateAssetMenu(menuName = "Radar/Radar Settings")]
public class RadarSettings : ScriptableObject
{
    [Header("Scale")]
    [Min(0.001f)] public float metersPerUnit = 1f;

    [Header("Reference point: signal quality for a known target")]
    [Min(1f)] public float referenceRange = 10000f;   // m
    [Min(0.0001f)] public float referenceArea = 1f;   // m^2
    [Min(0.01f)] public float referenceSnr = 100f;    // linear, 100 = 20 dB
    [Range(0f, 4f)] public float rangeExponent = 4f;  // 4 = physical, lower = more forgiving

    [Header("Radar quality")]
    [Min(0f)] public float rangeResolution = 50f;     // m
    [Range(0.1f, 10f)] public float beamwidth = 2f;   // degrees

    [Header("Error that never disappears")]
    [Min(0f)] public float minRangeError = 1f;        // m
    [Min(0f)] public float minAngleError = 0.02f;     // degrees
    [Min(0f)] public float glintFactor = 0.2f;        // fraction of target size

    [Header("Global tuning")]
    [Min(0f)] public float errorMultiplier = 1f;

    public float Snr(float area, float range)
    {
        float r = Mathf.Max(range, 1f);
        return referenceSnr * (area / referenceArea) * Mathf.Pow(referenceRange / r, rangeExponent);
    }

    // Standard deviation of range error, in meters
    public float RangeSigma(float snr)
    {
        float noise = rangeResolution / Mathf.Sqrt(2f * Mathf.Max(snr, 0.0001f));
        noise = Mathf.Min(noise, rangeResolution);
        return Mathf.Sqrt(noise * noise + minRangeError * minRangeError);
    }

    // Standard deviation of azimuth/elevation error, in radians
    public float AngleSigma(float snr)
    {
        float beam = beamwidth * Mathf.Deg2Rad;
        float noise = beam / (1.6f * Mathf.Sqrt(2f * Mathf.Max(snr, 0.0001f)));
        noise = Mathf.Min(noise, beam * 0.5f);
        float floor = minAngleError * Mathf.Deg2Rad;
        return Mathf.Sqrt(noise * noise + floor * floor);
    }
}
