using UnityEngine;

public class HeatOrb : MonoBehaviour
{
    [SerializeField, Min(0f)] private float m_intensity = 1f;
    [SerializeField] private OrbType m_type = OrbType.UniDirectional;

    public float Intensity => m_intensity;
    public OrbType Type => m_type;

    public Vector3 Position => transform.position;
    // Emission direction is the orb's forward (blue) axis; rotate the child object to aim it
    public Vector3 Direction => transform.forward;

    public float GetHeatValue(InfraredHomingSystem homingSystem)
    {
        Vector3 offset = homingSystem.m_position - Position; // orb -> seeker

        float distanceFactor = 1.0f / Mathf.Max(offset.sqrMagnitude, 0.01f);
        float directionalFactor = 1.0f;

        if (m_type == OrbType.UniDirectional)
        {
            float dot = Vector3.Dot(Direction, offset.normalized);
            directionalFactor = Mathf.Max(0.0f, dot);
        }

        return m_intensity * directionalFactor * distanceFactor;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.4f, 0f);
        Gizmos.DrawWireSphere(Position, Mathf.Sqrt(m_intensity) * 0.25f);

        if (m_type == OrbType.UniDirectional)
            Gizmos.DrawRay(Position, Direction * 1.5f);
    }
}