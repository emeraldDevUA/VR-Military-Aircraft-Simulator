using UnityEngine;

/// <summary>The small standby screen below the left one. The scenes have no component for it, so the left screen starts it.</summary>
public sealed class StandbyDisplay : MonoBehaviour
{
    private const string ScreenName = "VR_Small_Display_Screen";
    private const float SurfaceOffsetMeters = 0.001f;
    private const float PicturesPerSecond = 15f;

    private DisplaySurface surface;
    private CockpitDisplayLink link;
    private float pageHeight;
    private int lastTurn = -1;

    /// <summary>Older cockpit models have no such screen. Then nothing happens.</summary>
    public static void OpenBeside(MfdDisplay neighbour, MonoBehaviour flightSource)
    {
        Transform cockpit = neighbour.transform.parent != null ? neighbour.transform.parent.parent : null;
        Transform screen = cockpit != null ? cockpit.Find(ScreenName) : null;
        if (screen == null || !(flightSource is IFlightDataSource))
            return;
        var holder = new GameObject("Standby_Display");
        holder.transform.SetParent(screen, false);
        var display = holder.AddComponent<StandbyDisplay>();
        display.link = CockpitDisplayLink.Connect(flightSource);
        display.surface = DisplaySurface.OnScreen(display, SurfaceOffsetMeters, out display.pageHeight);
    }

    private void LateUpdate()
    {
        int turn = (int)(Time.unscaledTimeAsDouble * PicturesPerSecond);
        if (surface == null || turn == lastTurn)
            return;
        lastTurn = turn;
        StandbyPage.Draw(surface.Pen, link.Collect().Flight, pageHeight);
        surface.Show();
    }

    private void OnDestroy()
    {
        if (surface != null)
            surface.Destroy();
    }
}
