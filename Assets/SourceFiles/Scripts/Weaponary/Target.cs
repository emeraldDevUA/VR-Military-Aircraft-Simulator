using System.Collections.Generic;
using UnityEngine;

public class Target : MonoBehaviour
{
    // Every enabled Target in the loaded scenes
    private static readonly List<Target> s_active = new List<Target>();
    public static IReadOnlyList<Target> Active => s_active;

    [SerializeField] private Rigidbody m_rigidBody;
    [SerializeField] private HeatOrb m_heatSignature;
    [SerializeField] private RadarOrb m_radarSignature;

    public Rigidbody RigidBody => m_rigidBody;
    public HeatOrb HeatSignature => m_heatSignature;
    public RadarOrb RadarSignature => m_radarSignature;

    private void OnEnable() => s_active.Add(this);
    private void OnDisable() => s_active.Remove(this);

    // Auto-fills the fields when you add the component or use "Reset" in the Inspector
    private void Reset()
    {
        m_rigidBody = GetComponent<Rigidbody>();
        m_heatSignature = GetComponentInChildren<HeatOrb>();
        m_radarSignature = GetComponentInChildren<RadarOrb>();
    }
}