using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class SettingsMenu : MonoBehaviour
{
    [Header("Volume")]
    public Slider volumeSlider;
    public TMP_Text volumeValue;

    [Header("Comfort & controls")]
    public Toggle vignetteToggle;
    public TMP_Dropdown turnDropdown;
    public Toggle invertPitchToggle;

    [Header("Graphics")]
    public TMP_Dropdown qualityDropdown;

    void Start()
    {
        qualityDropdown.ClearOptions();
        qualityDropdown.AddOptions(new List<string>(QualitySettings.names));

        volumeSlider.value = PlayerPrefs.GetFloat("volume", 0.8f);
        vignetteToggle.isOn = PlayerPrefs.GetInt("vignette", 1) == 1;
        turnDropdown.value = PlayerPrefs.GetInt("turnMode", 0);
        invertPitchToggle.isOn = PlayerPrefs.GetInt("invertPitch", 0) == 1;
        qualityDropdown.value = PlayerPrefs.GetInt("quality", QualitySettings.GetQualityLevel());

        ApplyVolume(volumeSlider.value);
        ApplyQuality(qualityDropdown.value);

        volumeSlider.onValueChanged.AddListener(ApplyVolume);
        vignetteToggle.onValueChanged.AddListener(v => PlayerPrefs.SetInt("vignette", v ? 1 : 0));
        turnDropdown.onValueChanged.AddListener(v => PlayerPrefs.SetInt("turnMode", v));
        invertPitchToggle.onValueChanged.AddListener(v => PlayerPrefs.SetInt("invertPitch", v ? 1 : 0));
        qualityDropdown.onValueChanged.AddListener(ApplyQuality);
    }

    void ApplyVolume(float v)
    {
        AudioListener.volume = v;
        volumeValue.text = Mathf.RoundToInt(v * 100) + "%";
        PlayerPrefs.SetFloat("volume", v);
    }

    void ApplyQuality(int level)
    {
        QualitySettings.SetQualityLevel(level, true);
        PlayerPrefs.SetInt("quality", level);
    }
}