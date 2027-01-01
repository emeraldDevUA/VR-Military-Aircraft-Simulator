using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Connects the displays of one jet: the data they show and what the pilot has chosen on them.
/// The displays add it to the object with the flight data.
/// </summary>
[DisallowMultipleComponent]
public sealed class CockpitDisplayLink : MonoBehaviour
{
    private static readonly float[] Ranges = { 10f, 20f, 40f, 80f };

    private readonly DisplayData data = new DisplayData();
    private readonly List<MfdDisplay> screens = new List<MfdDisplay>();
    private IFlightDataSource flight;
    private INavigationDataSource navigation;
    private IRadarContactDataSource radar;
    private NavigationSelectionState selection;
    private NavigationWaypoint goal;
    private string targetName;
    private int collectedFrame = -1;

    /// <summary>Finds the link of the jet that this source belongs to, and adds what the caller knows.</summary>
    public static CockpitDisplayLink Connect(MonoBehaviour flightSource, MonoBehaviour navigationSource = null,
        MonoBehaviour radarSource = null, NavigationSelectionState selection = null)
    {
        if (!flightSource.TryGetComponent(out CockpitDisplayLink link))
            link = flightSource.gameObject.AddComponent<CockpitDisplayLink>();
        link.flight ??= flightSource as IFlightDataSource;
        if (navigationSource != null)
            link.navigation = navigationSource as INavigationDataSource;
        else
            link.navigation ??= flightSource as INavigationDataSource;
        if (radarSource != null)
            link.radar = radarSource as IRadarContactDataSource;
        if (selection != null)
            link.selection = selection;
        else if (link.selection == null)
            link.selection = FindFirstObjectByType<NavigationSelectionState>();
        if (link.selection == null)
            link.selection = link.gameObject.AddComponent<NavigationSelectionState>();
        return link;
    }

    public void Add(MfdDisplay screen) => screens.Add(screen);

    public void Remove(MfdDisplay screen) => screens.Remove(screen);

    /// <summary>The data for this picture. The sources are read once per frame.</summary>
    public DisplayData Collect()
    {
        if (collectedFrame == Time.frameCount)
            return data;
        collectedFrame = Time.frameCount;

        data.Time = Time.time;
        data.Clock = (int)DateTime.Now.TimeOfDay.TotalSeconds;
        if (flight != null)
            data.Flight = flight.CurrentSnapshot;
        if (navigation != null)
        {
            NavigationDataSnapshot snapshot = navigation.CurrentNavigationSnapshot;
            data.NorthNm = snapshot.PositionNorthNm;
            data.EastNm = snapshot.PositionEastNm;
            data.Waypoints = snapshot.Waypoints;
        }
        FollowWaypoint();
        data.Contacts = radar?.CurrentRadarSnapshot.Contacts;
        KeepTarget();
        return data;
    }

    public void StepWaypoint(int direction)
    {
        Collect();
        if (data.HasWaypoint)
            SelectWaypoint(data.ActiveWaypoint + direction);
    }

    /// <summary>Chooses a waypoint by index. Past the end it starts again. The course begins anew at the jet.</summary>
    public void SelectWaypoint(int index)
    {
        if (data.Waypoints == null)
            return;
        selection.SetActiveWaypoint(index, data.Waypoints.Length);
        data.ActiveWaypoint = -1;
        FollowWaypoint();
        Redraw();
    }

    /// <summary>Chooses the next or previous contact that the radar sees.</summary>
    public void StepTarget(int direction)
    {
        Collect();
        int count = data.Contacts != null ? data.Contacts.Length : 0;
        for (int i = 1; i <= count; i++)
        {
            int index = ((data.Target + direction * i) % count + count) % count;
            if (!data.Sees(data.Contacts[index], out _, out _))
                continue;
            ChooseTarget(index);
            break;
        }
        Redraw();
    }

    public void StepMapRange(int direction)
    {
        data.MapRangeNm = StepRange(data.MapRangeNm, direction);
        Redraw();
    }

    public void StepRadarRange(int direction)
    {
        data.RadarRangeNm = StepRange(data.RadarRangeNm, direction);
        KeepTarget();
        Redraw();
    }

    /// <summary>Exchanges the pages of two screens: left and right, or lower and right.</summary>
    public void Swap(MfdDisplay screen)
    {
        MfdDisplay other = screens.Find(s => s != screen && s.Place == (screen.Place == MfdPlace.Right ? MfdPlace.Left : MfdPlace.Right));
        if (other == null)
            return;
        MfdPage page = screen.Page;
        screen.Show(other.Page);
        other.Show(page);
    }

    /// <summary>A choice shows at once on every screen.</summary>
    public void Redraw()
    {
        foreach (MfdDisplay screen in screens)
            screen.Redraw();
    }

    private void FollowWaypoint()
    {
        int count = data.Waypoints != null ? data.Waypoints.Length : 0;
        int active = count == 0 ? -1 : selection.GetValidIndex(count);
        NavigationWaypoint waypoint = active < 0 ? default : data.Waypoints[active];
        if (active == data.ActiveWaypoint && waypoint.NorthNm == goal.NorthNm && waypoint.EastNm == goal.EastNm)
            return;
        data.ActiveWaypoint = active;
        goal = waypoint;
        data.LegNorthNm = data.NorthNm;
        data.LegEastNm = data.EastNm;
    }

    private void ChooseTarget(int index)
    {
        data.Target = index;
        targetName = index < 0 ? null : data.Contacts[index].Identifier;
    }

    /// <summary>
    /// The target stays the same aircraft, also when its place in the list changes. If the radar no
    /// longer sees it, the first one that it sees takes over.
    /// </summary>
    private void KeepTarget()
    {
        if (data.TryGetTarget(out RadarContact target) && target.Identifier == targetName && data.Sees(target, out _, out _))
            return;
        int first = -1;
        int count = data.Contacts != null ? data.Contacts.Length : 0;
        for (int i = count - 1; i >= 0; i--)
        {
            if (!data.Sees(data.Contacts[i], out _, out _))
                continue;
            first = i;
            if (data.Contacts[i].Identifier == targetName)
                break;
        }
        ChooseTarget(first);
    }

    private static float StepRange(float range, int direction)
    {
        int index = Array.IndexOf(Ranges, range) + direction;
        return Ranges[(index + Ranges.Length) % Ranges.Length];
    }
}
