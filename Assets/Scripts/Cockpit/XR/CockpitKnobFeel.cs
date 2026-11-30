using UnityEngine;

[CreateAssetMenu(menuName = "Flight Sim/Cockpit Knob Feel", fileName = "CockpitKnobFeel")]
public class CockpitKnobFeel : ScriptableObject
{
    [Range(5f, 45f)] public float stepAngle = 15f;
    [Range(0.005f, 0.1f)] public float grabReach = 0.03f;

    [Header("Click")]
    [Range(0f, 1f)] public float stepAmplitude = 0.3f;
    [Min(0f)] public float stepDuration = 0.015f;
    public AudioClip stepClip;
    [Range(0f, 1f)] public float volume = 0.6f;
}
