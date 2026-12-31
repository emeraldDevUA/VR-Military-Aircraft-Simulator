using System.Collections.Generic;
using UnityEngine;

public class Radar : MonoBehaviour
{
    [SerializeField] private RadarSettings m_settings;
    [SerializeField, Min(0.05f)] private float m_scanInterval = 1f; // seconds

    private readonly Dictionary<RadarOrb, Vector3> m_readings = new Dictionary<RadarOrb, Vector3>();
    private float m_timer;

    // Latest noisy position of each target
    public IReadOnlyDictionary<RadarOrb, Vector3> Readings => m_readings;

    private void Update()
    {
        m_timer -= Time.deltaTime;
        if (m_timer > 0f) return;

        m_timer = m_scanInterval;
        Scan();
    }

    private void Scan()
    {
        if (m_settings == null) return;

        m_readings.Clear();
        foreach (RadarOrb target in RadarOrb.Active)
        {
            m_readings[target] = target.GetNoisyData(transform.position, m_settings);
            Debug.Log("Item processed");
        }

    }

    // Red spheres show where the radar thinks the targets are
    private void OnDrawGizmos()
    {
        Gizmos.color = Color.red;
        foreach (KeyValuePair<RadarOrb, Vector3> reading in m_readings)
        {
            Gizmos.DrawWireSphere(reading.Value, 0.5f);
            if (reading.Key != null)
                Gizmos.DrawLine(reading.Key.Position, reading.Value);
        }
    }
}