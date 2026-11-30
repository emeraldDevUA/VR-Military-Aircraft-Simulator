using UnityEngine;

[CreateAssetMenu(menuName = "Flight Sim/Cockpit Lever Feel", fileName = "CockpitLeverFeel")]
public class CockpitLeverFeel : ScriptableObject
{
    [Header("Movement")]
    [Min(1f)] public float snapSpeed = 240f;
    [Range(0.1f, 5f)] public float endTolerance = 1f;
    [Range(0.1f, 10f)] public float endRelease = 3f;

    [Header("Grab")]
    [Range(0.01f, 0.1f)] public float grabReach = 0.08f;

    [Header("Haptics")]
    [Range(0f, 1f)] public float endAmplitude = 0.6f;
    [Min(0f)] public float endDuration = 0.03f;

    [Header("Sound")]
    public AudioClip upClip;
    public AudioClip downClip;
    [Range(0f, 1f)] public float volume = 0.8f;
}
