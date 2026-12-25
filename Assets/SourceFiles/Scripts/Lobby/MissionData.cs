using UnityEngine;

[CreateAssetMenu(menuName = "Lobby/Mission")]
public class MissionData : ScriptableObject
{
    public string missionName;
    public string location;
    public int durationMinutes;
    public string difficulty;
    [TextArea(3, 8)] public string description;
    public string sceneName;
}