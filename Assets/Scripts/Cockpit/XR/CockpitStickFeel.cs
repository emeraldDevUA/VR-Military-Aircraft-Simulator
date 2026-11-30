using UnityEngine;

[CreateAssetMenu(menuName = "Flight Sim/Cockpit Stick Feel", fileName = "CockpitStickFeel")]
public class CockpitStickFeel : ScriptableObject
{
    [Header("Wrist tilt for full input")]
    [Range(5f, 45f)] public float fullPitch = 15f;
    [Range(5f, 45f)] public float fullRoll = 20f;
    [Range(0f, 4f)] public float deadAngle = 1.5f;
    [Range(0f, 1f)] public float curve = 0.3f;

    [Header("What you see")]
    [Range(0f, 10f)] public float stickTilt = 10f;
    [Min(0.01f)] public float returnTime = 0.12f;
    [Range(0f, 10f)] public float triggerAngle = 10f;
    [Range(0f, 12f)] public float paddleAngle = 10f;

    [Header("Grab")]
    [Range(0.01f, 0.1f)] public float grabReach = 0.08f;

    [Header("Trigger and paddle")]
    [Range(0.1f, 1f)] public float pressAt = 0.55f;
    [Range(0f, 0.9f)] public float releaseAt = 0.45f;
    [Range(0f, 1f)] public float pressAmplitude = 0.4f;
    [Min(0f)] public float pressDuration = 0.02f;
}
