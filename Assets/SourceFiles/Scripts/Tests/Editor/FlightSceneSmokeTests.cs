using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public class FlightSceneSmokeTests
{
    const string ScenePath = "Assets/Scenes/Flight_Scene.unity";

    Exception failure;

    [UnityTest]
    public IEnumerator CockpitFliesTheJetAndFeedsDisplays() => RunScene(ScenePath);

    [UnityTest]
    public IEnumerator VrFlightTestSceneIsWired() => RunScene("Assets/Scenes/VR_Flight_Test.unity");

    IEnumerator RunScene(string scenePath)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            Assert.Ignore("Open scenes have unsaved changes");
        EditorSceneManager.OpenScene(scenePath);

        yield return new EnterPlayMode();
        for (int i = 0; i < 30; i++)
            yield return null;

        Run(SceneIsWired);

        yield return new ExitPlayMode();
        if (failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    void SceneIsWired()
    {
        var jet = UnityEngine.Object.FindObjectsByType<PlayerControllerScript>(FindObjectsSortMode.None).Single();
        var router = jet.GetComponent<FlightInputRouter>();
        var provider = jet.GetComponent<CockpitInputProvider>();
        var data = jet.GetComponent<JetFlightDataProvider>();

        Assert.IsNotNull(router, "router");
        Assert.IsNotNull(data, "data provider");
        Assert.IsNotNull(CockpitControls.Current, "cockpit active");
        Assert.AreEqual(CockpitControls.Current, provider.Active, "cockpit bound");
        Assert.AreEqual(0.2f, router.Output.throttle, 1e-3f, "initial throttle");
        Assert.AreEqual(0.2f, CockpitControls.Current.Throttle, 1e-3f, "lever synced");
        Assert.IsFalse(jet.GetComponent<InputSource>().enabled, "keyboard released to simulator");

        FlightDataSnapshot snap = data.CurrentSnapshot;
        Assert.Greater(snap.IndicatedAirspeedKnots, 100f, "airspeed");
        Assert.Greater(snap.MachNumber, 0.3f, "mach");
        Assert.IsTrue(snap.HeadingDegrees >= 0f && snap.HeadingDegrees < 360f, "heading");
        Assert.AreEqual(EngineState.Running, snap.Engine, "engine state");

        Assert.IsNotNull(GameObject.Find("FighterHUD_RuntimeSymbology"), "HUD symbology built");

        var mfd = UnityEngine.Object.FindObjectsByType<LeftMfdDisplayController>(FindObjectsSortMode.None).Single();
        Assert.IsTrue(mfd.isActiveAndEnabled, "left MFD alive");
        var mocks = UnityEngine.Object.FindObjectsByType<MockFlightDataProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Assert.IsTrue(mocks.All(m => !m.enabled), "mock flight data off");

        Camera main = Camera.main;
        Assert.IsNotNull(main, "main camera");
        Assert.IsNotNull(main.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>(), "XR camera is main");
    }

    void Run(Action step)
    {
        try { step(); }
        catch (Exception e) { failure = e; }
    }
}
