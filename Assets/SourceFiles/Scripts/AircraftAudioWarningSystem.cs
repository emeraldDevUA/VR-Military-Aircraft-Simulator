using System;
using System.Collections.Generic;
using UnityEngine;

public class AircraftAudioWarningSystem
{
    public enum Command
    {
        MasterCaution,
        Altitude,
        PullUp,
        Caution,
        Warning,
        Bingo,
        Lock,
        ChaffFlareOut,
        ChaffFlareLow,
        Jammer,
        TwsSearch,
        TwsLock,
        TwsLaunch1,
        RwrLock,
        TwsLaunch2
    }

    private readonly AudioSource audioSource;
    private readonly Dictionary<Command, AudioClip> clips = new Dictionary<Command, AudioClip>();

    public AircraftAudioWarningSystem(AudioSource targetAudioSource = null, string resourcesFolder = "AudioWarnings")
    {
        if (targetAudioSource != null)
        {
            audioSource = targetAudioSource;
        }
        else
        {
            GameObject host = new GameObject("AircraftAudioWarningSystem");
            UnityEngine.Object.DontDestroyOnLoad(host);
            audioSource = host.AddComponent<AudioSource>();
            audioSource.spatialBlend = 0f;
            audioSource.playOnAwake = false;
        }

        foreach (Command cmd in Enum.GetValues(typeof(Command)))
        {
            AudioClip clip = Resources.Load<AudioClip>($"{resourcesFolder}/{cmd}");
            if (clip != null)
            {
                clips[cmd] = clip;
            }
            else
            {
                Debug.LogWarning($"[AircraftAudioWarningSystem] Missing clip at Resources/{resourcesFolder}/{cmd}");
            }
        }
    }

    public void TriggerWarning(Command command)
    {
        if (audioSource == null) return;

        if (clips.TryGetValue(command, out AudioClip clip) && clip != null)
        {
            audioSource.PlayOneShot(clip);
        }
    }
}
