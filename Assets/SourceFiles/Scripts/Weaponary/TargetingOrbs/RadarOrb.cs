using UnityEngine;

public class RadarOrb : MonoBehaviour
{
    [SerializeField, Min(0f)] private float m_area = 1f;

    public float Area => m_area;
    public Vector3 Position => transform.position;

    // random noise will depend in its magnitude on area and distance
    public Vector3 GetNoisyData()
    {
        return Position + Random.insideUnitSphere;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(Position, Mathf.Sqrt(m_area) * 0.25f);
    }
}