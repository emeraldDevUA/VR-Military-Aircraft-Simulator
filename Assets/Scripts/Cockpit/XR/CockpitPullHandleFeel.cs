using UnityEngine;

[CreateAssetMenu(menuName = "Flight Sim/Cockpit Pull Handle Feel", fileName = "CockpitPullHandleFeel")]
public class CockpitPullHandleFeel : ScriptableObject
{
    [Header("Travel")]
    [Range(0.01f, 0.1f)] public float travel = 0.05f;
    [Range(0.1f, 1f)] public float followRatio = 0.5f;
    [Min(0.01f)] public float returnSpeed = 0.25f;

    [Header("Grab")]
    [Range(0.01f, 0.1f)] public float grabReach = 0.1f;

    [Header("Haptics")]
    [Range(0f, 1f)] public float minStrain = 0.1f;
    [Range(0f, 1f)] public float maxStrain = 0.7f;
    [Min(0.02f)] public float strainInterval = 0.05f;
    [Range(0f, 1f)] public float fireAmplitude = 1f;
    [Min(0f)] public float fireDuration = 0.15f;
}
