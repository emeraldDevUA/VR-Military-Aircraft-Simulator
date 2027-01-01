using System;
using System.Collections.Generic;
using UnityEngine;
using ActionKind = CockpitMfdButtonAction.ActionKind;

public enum MfdPlace
{
    Left,
    Right,
    Lower
}

/// <summary>One of the three big screens. It shows a page and answers the keys around it.</summary>
public abstract class MfdDisplay : MonoBehaviour
{
    // What a key does if the scene has not given it another function.
    private static readonly Dictionary<int, ActionKind> Keys = new Dictionary<int, ActionKind>
    {
        { 9, ActionKind.DecreaseMapRange },
        { 10, ActionKind.IncreaseMapRange },
        { 11, ActionKind.PreviousWaypoint },
        { 12, ActionKind.NextWaypoint },
        { 20, ActionKind.SwapScreens },
        { 21, ActionKind.ShowAttitude },
        { 22, ActionKind.ShowSituation },
        { 23, ActionKind.ShowWarfare },
        { 24, ActionKind.ShowRadar }
    };

    [Header("Screen placement")]
    [SerializeField, Min(0.0005f)] private float surfaceOffsetMeters = 0.0018f;
    [SerializeField, Range(10f, 90f)] private float picturesPerSecond = 30f;

    private DisplaySurface surface;
    private CockpitDisplayLink link;
    private float pageHeight;
    private int lastTurn = -1;

    public MfdPage Page { get; private set; }
    public abstract MfdPlace Place { get; }
    protected abstract MfdPage FirstPage { get; }

    /// <summary>Starts the display. Each screen passes on the sources that it knows.</summary>
    protected void Open(MonoBehaviour flightSource, MonoBehaviour navigationSource = null,
        MonoBehaviour radarSource = null, NavigationSelectionState selection = null)
    {
        if (!(flightSource is IFlightDataSource))
        {
            Debug.LogError(name + " needs a component with flight data.", this);
            enabled = false;
            return;
        }
        surface = DisplaySurface.OnScreen(this, surfaceOffsetMeters, out pageHeight);
        if (surface == null)
        {
            enabled = false;
            return;
        }
        link = CockpitDisplayLink.Connect(flightSource, navigationSource, radarSource, selection);
        link.Add(this);
        Page = FirstPage;
        ConnectKeys();
    }

    /// <summary>Shows another page.</summary>
    public void Show(MfdPage page)
    {
        Page = page;
        Redraw();
    }

    /// <summary>Exchanges the page with the neighbouring screen.</summary>
    public void Swap()
    {
        if (link != null)
            link.Swap(this);
    }

    public void Redraw() => lastTurn = -1;

    /// <summary>Changes the range of the page. The compass has none, there the key opens the map.</summary>
    public void StepRange(int direction)
    {
        if (link == null)
            return;
        switch (Page)
        {
            case MfdPage.Radar: link.StepRadarRange(direction); break;
            case MfdPage.Warfare: link.StepMapRange(direction); break;
            case MfdPage.Situation: Show(MfdPage.Warfare); break;
        }
    }

    /// <summary>Chooses the next (1) or previous (-1) target on the radar page, or waypoint on the others.</summary>
    public void StepChoice(int direction)
    {
        if (link == null)
            return;
        if (Page == MfdPage.Radar)
            link.StepTarget(direction);
        else if (Page != MfdPage.Attitude)
            link.StepWaypoint(direction);
    }

    private void LateUpdate()
    {
        // The three screens take turns, so that no frame has to draw them all.
        int turn = (int)(Time.unscaledTimeAsDouble * picturesPerSecond + (int)Place / 3.0);
        if (surface == null || turn == lastTurn)
            return;
        lastTurn = turn;
        MfdPages.Draw(surface.Pen, link.Collect(), Page, Place == MfdPlace.Lower ? MfdKeys.Lower : MfdKeys.Side, pageHeight);
        surface.Show();
    }

    private void OnDestroy()
    {
        if (surface != null)
            surface.Destroy();
        if (link != null)
            link.Remove(this);
    }

    // The keys of VR_MFD_L_Screen are called VR_MFD_L_Button_01 to 24.
    private void ConnectKeys()
    {
        Transform screen = transform.parent;
        int end = screen.name.IndexOf("Screen", StringComparison.Ordinal);
        if (end < 0 || screen.parent == null)
            return;
        string prefix = screen.name.Substring(0, end) + "Button_";
        foreach (CockpitMfdButton button in screen.parent.GetComponentsInChildren<CockpitMfdButton>(true))
        {
            if (button.name.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(button.name.Substring(prefix.Length, 2), out int number)
                && Keys.TryGetValue(number, out ActionKind action))
                button.Assign(action, this);
        }
    }
}
