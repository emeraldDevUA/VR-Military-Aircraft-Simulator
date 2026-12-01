using UnityEngine;


public class Target{

    public HeatOrb m_heatSignature { get; set; }
    public RadarOrb m_radarSignature { get; set; }

    private Rigidbody m_rigidBody;

    public Target(Rigidbody rigidBody, HeatOrb heatSignature, RadarOrb radarSignature){
        m_rigidBody = rigidBody;
        m_heatSignature = heatSignature;
        m_radarSignature = radarSignature;
    }


}
