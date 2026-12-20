using UnityEngine;

public class Target : MonoBehaviour
{
    [SerializeField] private Rigidbody m_rigidBody;
    [SerializeField] private HeatOrb m_heatSignature;
    [SerializeField] private RadarOrb m_radarSignature;

    public Rigidbody RigidBody => m_rigidBody;
    public HeatOrb HeatSignature => m_heatSignature;
    public RadarOrb RadarSignature => m_radarSignature;

    // Auto-fills the fields when you add the component or use "Reset" in the Inspector
    private void Reset()
    {
        m_rigidBody = GetComponent<Rigidbody>();
        m_heatSignature = GetComponentInChildren<HeatOrb>();
        m_radarSignature = GetComponentInChildren<RadarOrb>();
    }
}