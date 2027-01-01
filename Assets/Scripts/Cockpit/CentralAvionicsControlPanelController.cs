using System;
using System.Globalization;
using UnityEngine;
using ActionKind = CockpitMfdButtonAction.ActionKind;

/// <summary>The up-front display above the number keys. The pilot chooses a waypoint here.</summary>
[DisallowMultipleComponent]
public sealed class CentralAvionicsControlPanelController : MonoBehaviour
{
    private const int MaxDigits = 2;
    private const float MessageSeconds = 3f;
    private const float PictureSeconds = 0.1f;

    [Header("Shared navigation")]
    [SerializeField] private MonoBehaviour navigationDataSourceComponent;
    [SerializeField] private NavigationSelectionState navigationSelectionState;
    [Header("Screen placement")]
    [SerializeField, Min(0.0005f)] private float surfaceOffsetMeters = 0.0018f;
    [SerializeField, Range(0.25f, 1f)] private float displayBrightness = 1f;

    private DisplaySurface surface;
    private CockpitDisplayLink link;
    private float pageHeight;
    private float nextPictureTime;
    private float messageEndTime;
    private string inputBuffer = string.Empty;
    private string message = string.Empty;

    public float DisplayBrightness => displayBrightness;
    public string InputBuffer => inputBuffer;

    private void Awake()
    {
        if (navigationDataSourceComponent == null)
            navigationDataSourceComponent = FindFirstObjectByType<MockFlightDataProvider>();
        if (navigationDataSourceComponent == null)
        {
            Debug.LogError("The up-front display needs a component with navigation data.", this);
            enabled = false;
            return;
        }
        surface = DisplaySurface.OnScreen(this, surfaceOffsetMeters, out pageHeight);
        if (surface == null)
        {
            enabled = false;
            return;
        }
        link = CockpitDisplayLink.Connect(navigationDataSourceComponent, navigationDataSourceComponent, null, navigationSelectionState);
        surface.Brightness = displayBrightness;
        ConnectKeys();
    }

    /// <summary>The last column of keys does what is printed on it: RCL, ENTR and 0. The scenes have another order.</summary>
    private void ConnectKeys()
    {
        Transform cockpit = transform.parent.parent;
        if (cockpit == null)
            return;
        foreach (CockpitMfdButton button in cockpit.GetComponentsInChildren<CockpitMfdButton>(true))
        {
            if (button.name.StartsWith("VR_Central_Key_R1_C4", StringComparison.Ordinal))
                button.Assign(ActionKind.CentralClear, this, true);
            else if (button.name.StartsWith("VR_Central_Key_R2_C4", StringComparison.Ordinal))
                button.Assign(ActionKind.CentralEnter, this, true);
            else if (button.name.StartsWith("VR_Central_Key_R3_C4", StringComparison.Ordinal))
                button.Assign(ActionKind.CentralDigit0, this, true);
        }
    }

    /// <summary>Add one digit of the number keys.</summary>
    public void AppendDigit(int digit)
    {
        if (digit < 0 || digit > 9)
            return;
        if (inputBuffer.Length >= MaxDigits)
        {
            Say("INPUT FULL - CLEAR");
            return;
        }
        inputBuffer += digit.ToString(CultureInfo.InvariantCulture);
        Say(WaypointCount == 0 ? "NO ROUTE" : "ENTER STPT 1-" + WaypointCount.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Forget the digits. The waypoint stays as it is.</summary>
    public void ClearInput()
    {
        inputBuffer = string.Empty;
        Say("INPUT CLEARED");
    }

    /// <summary>Fly to the waypoint with the number that was typed.</summary>
    public void ConfirmInput()
    {
        int count = WaypointCount;
        bool valid = int.TryParse(inputBuffer, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
            && number >= 1 && number <= count;
        inputBuffer = string.Empty;
        if (count == 0)
        {
            Say("NO ROUTE");
        }
        else if (!valid)
        {
            Say("REJECTED - USE 1-" + count.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            link.SelectWaypoint(number - 1);
            Say("STPT " + number.ToString(CultureInfo.InvariantCulture) + " ACCEPTED");
        }
    }

    /// <summary>Next or previous waypoint. The first knob does this.</summary>
    public void StepActiveWaypoint(int direction)
    {
        if (WaypointCount == 0)
        {
            Say("NO ROUTE");
            return;
        }
        link.StepWaypoint(direction < 0 ? -1 : 1);
        Say("STPT " + (link.Collect().ActiveWaypoint + 1).ToString(CultureInfo.InvariantCulture) + " ACTIVE");
    }

    /// <summary>Brighter or darker. The second knob does this.</summary>
    public void AdjustBrightness(int direction)
    {
        displayBrightness = Mathf.Clamp(displayBrightness + (direction < 0 ? -0.1f : 0.1f), 0.25f, 1f);
        if (surface != null)
            surface.Brightness = displayBrightness;
        Say("BRIGHTNESS " + Mathf.RoundToInt(displayBrightness * 100f).ToString(CultureInfo.InvariantCulture) + "%");
    }

    private int WaypointCount
    {
        get
        {
            NavigationWaypoint[] waypoints = link != null ? link.Collect().Waypoints : null;
            return waypoints != null ? waypoints.Length : 0;
        }
    }

    private void Say(string text)
    {
        message = text;
        messageEndTime = Time.unscaledTime + MessageSeconds;
        nextPictureTime = 0f;
    }

    private void LateUpdate()
    {
        if (surface == null || Time.unscaledTime < nextPictureTime)
            return;
        nextPictureTime = Time.unscaledTime + PictureSeconds;
        DisplayData data = link.Collect();
        data.Entry = inputBuffer;
        data.Message = inputBuffer.Length > 0 || Time.unscaledTime < messageEndTime ? message : string.Empty;
        UpFrontPage.Draw(surface.Pen, data, pageHeight);
        surface.Show();
    }

    private void OnDestroy()
    {
        if (surface != null)
            surface.Destroy();
    }
}
