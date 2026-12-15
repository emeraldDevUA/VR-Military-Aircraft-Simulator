using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Management;

public class XRSimulatorFallback : MonoBehaviour
{
    public GameObject simulatorPrefab;

#if UNITY_EDITOR
    private XRDeviceSimulator simulator;
    private float rotateX;
    private float rotateY;

    void Start()
    {
        if (HeadsetLoaded())
            return;

        if (simulatorPrefab == null)
            return;

        simulator = Instantiate(simulatorPrefab).GetComponentInChildren<XRDeviceSimulator>();
        if (simulator == null)
            return;

        rotateX = simulator.mouseXRotateSensitivity;
        rotateY = simulator.mouseYRotateSensitivity;

        foreach (InputSource source in FindObjectsByType<InputSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            source.enabled = false;
    }

    // The display can start a few frames after Start, so trust the loader instead.
    private static bool HeadsetLoaded()
    {
        XRManagerSettings manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
        if (manager != null && manager.activeLoader != null)
            return true;

        var displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(displays);
        foreach (XRDisplaySubsystem display in displays)
            if (display.running)
                return true;
        return false;
    }

    void Update()
    {
        if (simulator == null || Mouse.current == null)
            return;

        bool look = Mouse.current.rightButton.isPressed;
        simulator.mouseXRotateSensitivity = look ? rotateX : 0f;
        simulator.mouseYRotateSensitivity = look ? rotateY : 0f;
    }
#endif
}
