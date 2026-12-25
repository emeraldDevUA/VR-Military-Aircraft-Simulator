using UnityEngine;
using UnityEngine.UI;
using TMPro;

[RequireComponent(typeof(Button))]
public class MissionMarker : MonoBehaviour
{
    public MissionData mission;
    public TMP_Text label;

    public Color normalColor = new Color32(0x1A, 0x23, 0x7E, 0xFF);
    public Color selectedColor = new Color32(0xE5, 0x39, 0x35, 0xFF);

    static MissionMarker current;
    MissionInfoScreen infoScreen;
    Image image;

    void Awake()
    {
        image = GetComponent<Image>();
        infoScreen = FindFirstObjectByType<MissionInfoScreen>(FindObjectsInactive.Include);
        GetComponent<Button>().onClick.AddListener(Select);
    }

    void Start()
    {
        UpdateLabel();
        SetHighlighted(false);
    }

    void Select()
    {
        if (mission == null) return;
        if (current != null) current.SetHighlighted(false);
        current = this;
        SetHighlighted(true);

        GameSession.SelectedMission = mission;
        if (infoScreen != null) infoScreen.Show(mission);
    }

    void SetHighlighted(bool on)
    {
        image.color = on ? selectedColor : normalColor;
        transform.localScale = on ? Vector3.one * 1.25f : Vector3.one;
    }

    void UpdateLabel()
    {
        if (label != null && mission != null) label.text = mission.missionName;
    }

    void OnValidate() => UpdateLabel();
}