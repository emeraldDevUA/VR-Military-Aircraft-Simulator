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
    public IEnumerator AdapterDrivesFlightInput()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            Assert.Ignore("Open scenes have unsaved changes");
        EditorSceneManager.OpenScene(ScenePath);

        yield return new EnterPlayMode();
        yield return null;

        Run(AddAdapter);
        yield return null;
        yield return null;
        if (failure == null)
            Run(AdapterIsDriving);
        yield return null;
        if (failure == null)
            Run(AdapterLetsGo);

        yield return new ExitPlayMode();
        if (failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    InputSource source;
    CockpitFlightInput adapter;

    void AddAdapter()
    {
        var jet = new GameObject("Test Jet");
        source = jet.AddComponent<InputSource>();
        source.input.throttle = 0.2f;
        source.input.trim = 0.1f;
        adapter = jet.AddComponent<CockpitFlightInput>();
    }

    void AdapterIsDriving()
    {
        CockpitControls c = CockpitControls.Current;
        Assert.IsTrue(adapter.IsDriving, "adapter driving");
        Assert.IsFalse(source.enabled, "InputSource off");
        Assert.AreEqual(0.2f, source.input.throttle, 1e-4f, "starting throttle kept");
        Assert.AreEqual(0.2f, c.Throttle, 1e-4f, "cockpit throttle moved to match");
        Assert.AreEqual(0.1f, source.input.trim, 1e-4f, "trim kept");

        CallPrivate(c.stick, "SetValue", new Vector2(0.5f, 0.25f));
        c.throttle.SetValue(0.9f);
    }

    void AdapterLetsGo()
    {
        CockpitControls c = CockpitControls.Current;
        Assert.AreEqual(0.5f, source.input.aileron, 1e-4f, "aileron");
        Assert.AreEqual(0.25f, source.input.elevator, 1e-4f, "elevator");
        Assert.AreEqual(0.9f, source.input.throttle, 1e-4f, "throttle");

        c.enabled = false;
        CallPrivate(adapter, "Update");
        Assert.IsFalse(adapter.IsDriving, "adapter released");
        Assert.IsTrue(source.enabled, "InputSource back on");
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
