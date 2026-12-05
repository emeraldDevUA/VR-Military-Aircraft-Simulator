using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

[DisallowMultipleComponent]
public class CockpitControls : MonoBehaviour
{
    public const string GearLeverName = "Landing_Gear_Handle";
    public const string SafetyLeverName = "Ejection_Safety_Lever";
    public const string CentreToggleName = "VR_Lower_Control_Switch_C_Lever.002";
    public const string GuardCoverName = "VR_Left_Panel_Guarded_01_Guard";
    public const string GuardedSwitchName = "VR_Left_Panel_Guarded_01_Actuator";

    public static CockpitControls Current { get; private set; }
    private static readonly List<CockpitControls> active = new List<CockpitControls>();

    public CockpitStick stick;
    public CockpitThrottle throttle;
    public CockpitLever gearLever;
    public CockpitLever safetyLever;
    public CockpitPullHandle ejectHandle;
    public CockpitPokeSwitch centreToggle;
    public CockpitPokeSwitch guardCover;
    public CockpitPokeSwitch guardedSwitch;
    public List<CockpitKnob> knobs = new List<CockpitKnob>();
    public List<CockpitMfdButton> buttons = new List<CockpitMfdButton>();

    public event Action<Vector2> StickMoved;
    public event Action<float> ThrottleChanged;
    public event Action<bool> TriggerChanged;
    public event Action<bool> PaddleChanged;
    public event Action<bool> GearChanged;
    public event Action<bool> SafetyChanged;
    public event Action<float> EjectPullChanged;
    public event Action Ejected;
    public event Action<CockpitSwitch, bool> SwitchChanged;
    public event Action<CockpitKnob, int> KnobTurned;
    public event Action<CockpitMfdButton, bool> ButtonChanged;

    public Vector2 Stick => stick != null ? stick.Value : Vector2.zero;
    public float Throttle => throttle != null ? throttle.Value : 0f;
    public bool Trigger => stick != null && stick.TriggerPressed;
    public bool Paddle => stick != null && stick.PaddlePressed;
    public bool GearDown => gearLever == null || gearLever.IsDown;
    public bool SafetyArmed => safetyLever != null && safetyLever.AtDownEnd;
    public float EjectPull => ejectHandle != null ? ejectHandle.Pull : 0f;
    public bool HasEjected => ejectHandle != null && ejectHandle.HasFired;

    public CockpitControlState State => new CockpitControlState
    {
        stick = Stick,
        throttle = Throttle,
        trigger = Trigger,
        paddle = Paddle,
        gearDown = GearDown,
        safetyArmed = SafetyArmed,
        ejectPull = EjectPull,
        ejected = HasEjected,
        centreToggle = IsOn(CockpitSwitch.CentreToggle),
        guardOpen = IsOn(CockpitSwitch.GuardCover),
        guardedSwitch = IsOn(CockpitSwitch.GuardedSwitch)
    };

    private readonly List<Action> unsubscribe = new List<Action>();
    private bool lastSafetyArmed;

    public bool IsOn(CockpitSwitch id)
    {
        CockpitPokeSwitch control = Switch(id);
        return control != null && control.IsOn;
    }

    public CockpitPokeSwitch Switch(CockpitSwitch id) => id switch
    {
        CockpitSwitch.CentreToggle => centreToggle,
        CockpitSwitch.GuardCover => guardCover,
        CockpitSwitch.GuardedSwitch => guardedSwitch,
        _ => null
    };

    public void FindControls()
    {
        if (stick == null)
            stick = GetComponentInChildren<CockpitStick>(true);
        if (throttle == null)
            throttle = GetComponentInChildren<CockpitThrottle>(true);
        if (ejectHandle == null)
            ejectHandle = GetComponentInChildren<CockpitPullHandle>(true);

        foreach (CockpitLever lever in GetComponentsInChildren<CockpitLever>(true))
        {
            if (gearLever == null && lever.name == GearLeverName)
                gearLever = lever;
            else if (safetyLever == null && lever.name == SafetyLeverName)
                safetyLever = lever;
        }

        foreach (CockpitPokeSwitch control in GetComponentsInChildren<CockpitPokeSwitch>(true))
        {
            if (centreToggle == null && control.name == CentreToggleName)
                centreToggle = control;
            else if (guardCover == null && control.name == GuardCoverName)
                guardCover = control;
            else if (guardedSwitch == null && control.name == GuardedSwitchName)
                guardedSwitch = control;
        }

        if (knobs.Count == 0)
            knobs.AddRange(GetComponentsInChildren<CockpitKnob>(true));
        if (buttons.Count == 0)
            buttons.AddRange(GetComponentsInChildren<CockpitMfdButton>(true));
    }

    private void Awake() => FindControls();

    private void OnEnable()
    {
        active.Add(this);
        Current = this;
        Subscribe();
    }

    private void Start() => lastSafetyArmed = SafetyArmed;

    public void Rebind()
    {
        Unsubscribe();
        if (isActiveAndEnabled)
            Subscribe();
    }

    private void Subscribe()
    {
        if (stick != null)
        {
            Listen(stick.onMoved, value => StickMoved?.Invoke(value));
            Listen(stick.onTriggerPressed, () => TriggerChanged?.Invoke(true));
            Listen(stick.onTriggerReleased, () => TriggerChanged?.Invoke(false));
            Listen(stick.onPaddlePressed, () => PaddleChanged?.Invoke(true));
            Listen(stick.onPaddleReleased, () => PaddleChanged?.Invoke(false));
        }
        if (throttle != null)
            Listen(throttle.onChanged, value => ThrottleChanged?.Invoke(value));
        if (gearLever != null)
        {
            Listen(gearLever.onDown, () => GearChanged?.Invoke(true));
            Listen(gearLever.onUp, () => GearChanged?.Invoke(false));
        }
        if (ejectHandle != null)
        {
            Listen(ejectHandle.onPullChanged, value => EjectPullChanged?.Invoke(value));
            Listen(ejectHandle.onEject, () => Ejected?.Invoke());
        }
        foreach (CockpitSwitch id in (CockpitSwitch[])Enum.GetValues(typeof(CockpitSwitch)))
        {
            CockpitPokeSwitch control = Switch(id);
            if (control == null)
                continue;
            Listen(control.onTurnedOn, () => SwitchChanged?.Invoke(id, true));
            Listen(control.onTurnedOff, () => SwitchChanged?.Invoke(id, false));
        }
        foreach (CockpitKnob knob in knobs)
        {
            if (knob != null)
                Listen(knob.onStep, direction => KnobTurned?.Invoke(knob, direction));
        }
        foreach (CockpitMfdButton button in buttons)
        {
            if (button == null)
                continue;
            Listen(button.onPressed, () => ButtonChanged?.Invoke(button, true));
            Listen(button.onReleased, () => ButtonChanged?.Invoke(button, false));
            Listen(button.onCancelled, () => ButtonChanged?.Invoke(button, false));
        }

        lastSafetyArmed = SafetyArmed;
    }

    private void Unsubscribe()
    {
        foreach (Action remove in unsubscribe)
            remove();
        unsubscribe.Clear();
    }

    private void OnDisable()
    {
        Unsubscribe();
        active.Remove(this);
        if (Current == this)
            Current = active.Count > 0 ? active[active.Count - 1] : null;
    }

    private void Update()
    {
        bool armed = SafetyArmed;
        if (armed == lastSafetyArmed)
            return;
        lastSafetyArmed = armed;
        SafetyChanged?.Invoke(armed);
    }

    private void Listen(UnityEvent source, UnityAction handler)
    {
        source.AddListener(handler);
        unsubscribe.Add(() => source.RemoveListener(handler));
    }

    private void Listen<T>(UnityEvent<T> source, UnityAction<T> handler)
    {
        source.AddListener(handler);
        unsubscribe.Add(() => source.RemoveListener(handler));
    }
}
