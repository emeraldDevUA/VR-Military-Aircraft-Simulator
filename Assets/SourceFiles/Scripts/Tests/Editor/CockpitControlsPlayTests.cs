using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public class CockpitControlsPlayTests
{
    const string ScenePath = "Assets/Scenes/VR_Cockpit_Test.unity";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    List<string> log;
    Exception failure;

    static void CallPrivate(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, Private).Invoke(target, args);

    [UnityTest]
    public IEnumerator ControlsReportValuesAndEvents()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            Assert.Ignore("Open scenes have unsaved changes");
        EditorSceneManager.OpenScene(ScenePath);

        yield return new EnterPlayMode();
        yield return null;

        Run(ChangeControlsBeforeSafety);
        yield return null;
        if (failure == null)
            Run(ChangeControlsAfterSafety);

        yield return new ExitPlayMode();
        if (failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [UnityTest]
    public IEnumerator RouterDrivesFlightInput()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            Assert.Ignore("Open scenes have unsaved changes");
        EditorSceneManager.OpenScene(ScenePath);

        yield return new EnterPlayMode();
        yield return null;

        Run(AddJet);
        yield return null;
        yield return null;
        if (failure == null)
            Run(CockpitTakesOver);
        yield return null;
        if (failure == null)
            Run(StickAndLeverDrive);
        yield return null;
        if (failure == null)
            Run(LeverFollowsKeyboard);
        yield return null;
        if (failure == null)
            Run(ReleasesWhenCockpitGone);
        yield return null;
        if (failure == null)
            Run(HoldsThrottleWhenSourceDisabled);

        yield return new ExitPlayMode();
        if (failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    InputSource source;
    FlightInputRouter router;
    CockpitInputProvider cockpitProvider;

    void AddJet()
    {
        var jet = new GameObject("Test Jet");
        router = jet.AddComponent<FlightInputRouter>();
        source = jet.AddComponent<InputSource>();
        source.mode = InputSource.Mode.Keyboard;
        source.input.throttle = 0.2f;
        source.input.trim = 0.1f;
        jet.AddComponent<InputSourceProvider>();
        cockpitProvider = jet.AddComponent<CockpitInputProvider>();
    }

    void CockpitTakesOver()
    {
        CockpitControls c = CockpitControls.Current;
        Assert.AreEqual(c, cockpitProvider.Active, "cockpit bound");
        Assert.IsTrue(source.enabled, "InputSource stays on");
        Assert.AreEqual(0.2f, c.Throttle, 1e-4f, "lever synced to starting throttle");
        Assert.AreEqual(0.2f, router.Output.throttle, 1e-4f, "router throttle");
        Assert.AreEqual(0.1f, router.Output.trim, 1e-4f, "trim passes through");

        CallPrivate(c.stick, "SetValue", new Vector2(0.5f, 0.25f));
        c.throttle.SetValue(0.9f);
    }

    void StickAndLeverDrive()
    {
        Assert.AreEqual(0.5f, router.Output.aileron, 1e-4f, "aileron");
        Assert.AreEqual(0.25f, router.Output.elevator, 1e-4f, "elevator");
        Assert.AreEqual(0.9f, router.Output.throttle, 1e-4f, "throttle");
        Assert.AreEqual(0.9f, source.input.throttle, 1e-4f, "keyboard command follows lever");

        source.input.throttle = 0.4f;
    }

    void LeverFollowsKeyboard()
    {
        CockpitControls c = CockpitControls.Current;
        Assert.AreEqual(0.4f, c.Throttle, 1e-4f, "lever follows keyboard throttle");
        Assert.AreEqual(0.4f, router.Output.throttle, 1e-4f, "router throttle follows");

        c.enabled = false;
    }

    void ReleasesWhenCockpitGone()
    {
        Assert.IsNull(cockpitProvider.Active, "cockpit released");
        Assert.AreEqual(0f, router.Output.aileron, 1e-4f, "stick no longer drives");
        Assert.AreEqual(0.4f, router.Output.throttle, 1e-4f, "throttle keeps its value");
        Assert.AreEqual(0.1f, router.Output.trim, 1e-4f, "trim kept");

        source.enabled = false;
    }

    void HoldsThrottleWhenSourceDisabled()
    {
        Assert.AreEqual(0.4f, router.Output.throttle, 1e-4f, "throttle held with no provider");
        Assert.AreEqual(0.1f, router.Output.trim, 1e-4f, "trim held with no provider");
        Assert.AreEqual(0f, router.Output.aileron, 1e-4f, "axes reset");
    }

    void Run(Action step)
    {
        try { step(); }
        catch (Exception e) { failure = e; }
    }

    void ChangeControlsBeforeSafety()
    {
        CockpitControls c = CockpitControls.Current;
        Assert.IsNotNull(c, "No CockpitControls in the scene");
        Assert.IsNotNull(c.stick, "stick");
        Assert.IsNotNull(c.throttle, "throttle");
        Assert.IsNotNull(c.gearLever, "gear lever");
        Assert.IsNotNull(c.safetyLever, "safety lever");
        Assert.IsNotNull(c.ejectHandle, "eject handle");
        Assert.IsNotNull(c.centreToggle, "centre toggle");
        Assert.IsNotNull(c.guardCover, "guard cover");
        Assert.IsNotNull(c.guardedSwitch, "guarded switch");
        Assert.AreEqual(12, c.knobs.Count, "knobs");
        Assert.AreEqual(84, c.buttons.Count, "buttons");

        log = new List<string>();
        c.StickMoved += v => log.Add($"stick {v.x:F2} {v.y:F2}");
        c.ThrottleChanged += v => log.Add($"throttle {v:F2}");
        c.GearChanged += down => log.Add($"gear {down}");
        c.SafetyChanged += armed => log.Add($"safety {armed}");
        c.Ejected += () => log.Add("ejected");
        c.SwitchChanged += (id, on) => log.Add($"{id} {on}");
        c.KnobTurned += (knob, direction) => log.Add($"knob {direction}");
        c.ButtonChanged += (button, pressed) => log.Add($"button {pressed}");

        Assert.IsTrue(c.GearDown, "gear starts down");
        Assert.IsFalse(c.SafetyArmed, "safety starts safe");
        Assert.IsFalse(c.HasEjected);

        c.throttle.SetValue(0.7f);
        Assert.AreEqual(0.7f, c.Throttle, 1e-4f);
        Assert.AreEqual(0.7f, c.State.throttle, 1e-4f);

        CallPrivate(c.stick, "SetValue", new Vector2(0.3f, -0.4f));
        Assert.AreEqual(new Vector2(0.3f, -0.4f), c.Stick);

        CallPrivate(c.gearLever, "SetAngle", c.gearLever.upAngle);
        Assert.IsFalse(c.GearDown);
        Assert.IsFalse(c.State.gearDown);

        CallPrivate(c.safetyLever, "SetAngle", c.safetyLever.downAngle);
    }

    void ChangeControlsAfterSafety()
    {
        CockpitControls c = CockpitControls.Current;
        Assert.IsTrue(c.SafetyArmed);

        c.ejectHandle.BeginPull(0f);
        c.ejectHandle.PullTo(1f);
        Assert.IsTrue(c.HasEjected);
        Assert.IsTrue(c.State.ejected);

        c.guardCover.Set(true);
        c.guardedSwitch.Set(true);
        c.centreToggle.Set(true);
        Assert.IsTrue(c.State.Get(CockpitSwitch.GuardedSwitch));

        c.knobs[0].Step(1);
        c.buttons[0].Press();
        c.buttons[0].Release(false);

        CollectionAssert.AreEqual(new[]
        {
            "throttle 0.70",
            "stick 0.30 -0.40",
            "gear False",
            "safety True",
            "ejected",
            "GuardCover True",
            "GuardedSwitch True",
            "CentreToggle True",
            "knob 1",
            "button True",
            "button False"
        }, log, string.Join(" | ", log));

        c.enabled = false;
        c.throttle.SetValue(0.2f);
        Assert.AreEqual(11, log.Count, "events after disable");
    }
}
