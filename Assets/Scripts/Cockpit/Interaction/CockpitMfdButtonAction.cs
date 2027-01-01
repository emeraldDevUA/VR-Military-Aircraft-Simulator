using UnityEngine;

/// <summary>Device-independent mapping from a physical key to a display controller method.</summary>
[DisallowMultipleComponent]
public sealed class CockpitMfdButtonAction : MonoBehaviour
{
    public enum ActionKind
    {
        None,
        NextWaypoint,
        PreviousWaypoint,
        IncreaseMapRange,
        DecreaseMapRange,
        NextTarget,
        PreviousTarget,
        IncreaseRadarRange,
        DecreaseRadarRange,
        CentralDigit0,
        CentralDigit1,
        CentralDigit2,
        CentralDigit3,
        CentralDigit4,
        CentralDigit5,
        CentralDigit6,
        CentralDigit7,
        CentralDigit8,
        CentralDigit9,
        CentralEnter,
        CentralClear,
        SwapScreens,
        ShowAttitude,
        ShowSituation,
        ShowWarfare,
        ShowRadar
    }

    [SerializeField] private ActionKind actionKind;
    [SerializeField] private MonoBehaviour displayController;

    public ActionKind Kind => actionKind;

    public void Assign(ActionKind kind, MonoBehaviour display)
    {
        actionKind = kind;
        displayController = display;
    }

    /// <summary>Execute this mapping. Called by the button after a completed press.</summary>
    public void InvokeAction()
    {
        switch (actionKind)
        {
            // Each screen can show each page, so the page decides what its side keys change.
            case ActionKind.NextWaypoint:
            case ActionKind.NextTarget: Screen()?.StepChoice(1); break;
            case ActionKind.PreviousWaypoint:
            case ActionKind.PreviousTarget: Screen()?.StepChoice(-1); break;
            case ActionKind.IncreaseMapRange:
            case ActionKind.IncreaseRadarRange: Screen()?.StepRange(1); break;
            case ActionKind.DecreaseMapRange:
            case ActionKind.DecreaseRadarRange: Screen()?.StepRange(-1); break;
            case ActionKind.CentralDigit0: CentralController()?.AppendDigit(0); break;
            case ActionKind.CentralDigit1: CentralController()?.AppendDigit(1); break;
            case ActionKind.CentralDigit2: CentralController()?.AppendDigit(2); break;
            case ActionKind.CentralDigit3: CentralController()?.AppendDigit(3); break;
            case ActionKind.CentralDigit4: CentralController()?.AppendDigit(4); break;
            case ActionKind.CentralDigit5: CentralController()?.AppendDigit(5); break;
            case ActionKind.CentralDigit6: CentralController()?.AppendDigit(6); break;
            case ActionKind.CentralDigit7: CentralController()?.AppendDigit(7); break;
            case ActionKind.CentralDigit8: CentralController()?.AppendDigit(8); break;
            case ActionKind.CentralDigit9: CentralController()?.AppendDigit(9); break;
            case ActionKind.CentralEnter: CentralController()?.ConfirmInput(); break;
            case ActionKind.CentralClear: CentralController()?.ClearInput(); break;
            case ActionKind.SwapScreens: Screen()?.Swap(); break;
            case ActionKind.ShowAttitude: Screen()?.Show(MfdPage.Attitude); break;
            case ActionKind.ShowSituation: Screen()?.Show(MfdPage.Situation); break;
            case ActionKind.ShowWarfare: Screen()?.Show(MfdPage.Warfare); break;
            case ActionKind.ShowRadar: Screen()?.Show(MfdPage.Radar); break;
        }
    }

    private MfdDisplay Screen()
    {
        MfdDisplay screen = displayController as MfdDisplay;
        if (screen == null)
            Debug.LogWarning("MFD button action requires a reference to its screen.", this);
        return screen;
    }

    private CentralAvionicsControlPanelController CentralController()
    {
        CentralAvionicsControlPanelController controller = displayController as CentralAvionicsControlPanelController;
        if (controller == null)
            controller = FindFirstObjectByType<CentralAvionicsControlPanelController>();
        if (controller == null && actionKind != ActionKind.None)
            Debug.LogWarning("Central keypad action requires a CentralAvionicsControlPanelController.", this);
        return controller;
    }
}
