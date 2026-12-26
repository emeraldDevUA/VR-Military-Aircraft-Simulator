using System;
using System.Collections.Generic;
using CesiumForUnity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

// Moves the whole world back whenever the jet gets too far from the origin.
// Positions are 32-bit floats: 20 km out they snap to 2 mm steps, and the cockpit visibly shakes.
// Added by PlayerControllerScript. Only one jet may have it.
[DefaultExecutionOrder(-32000)] // first, so no script sees a half-moved world
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public sealed class FloatingOrigin : MonoBehaviour
{
    [Tooltip("Metres from the centre of the world at which everything is moved back.")]
    [Min(100f)] public float distance = 500f;

    /// <summary>Raised after every move. Subtract the vector from any world position you keep.</summary>
    public static event Action<Vector3> Moved;

    private static double movedX, movedY, movedZ;
    private static VisualEnvironment sky;
    private static Vector3 planetCentre;

    private readonly List<GameObject> roots = new List<GameObject>();
    private readonly List<SphereInteractionCaster> casters = new List<SphereInteractionCaster>();
    private readonly List<AudioSource> sounds = new List<AudioSource>();
    private Rigidbody body;

    /// <summary>Altitude as if the world had never been moved.</summary>
    public static float Height(float y) => (float)(y + movedY);

    /// <summary>Position as if the world had never been moved.</summary>
    public static Vector3 InScene(Vector3 position) =>
        new Vector3((float)(position.x + movedX), (float)(position.y + movedY), (float)(position.z + movedZ));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Prepare()
    {
        Moved = null;
        StartAgain();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single)
            StartAgain();
    }

    private static void StartAgain()
    {
        movedX = movedY = movedZ = 0d;
        sky = null;
    }

    private void Start()
    {
        body = GetComponent<Rigidbody>();
        // Cesium's own shift would reset the altitude to 0, and the air density with it.
        if (TryGetComponent(out CesiumOriginShift shift))
            shift.enabled = false;
        if (TryGetComponent(out CesiumGlobeAnchor anchor))
            anchor.enabled = false;
        // As a child of the terrain, the jet would keep its large local position.
        transform.SetParent(null, true);
    }

    private void FixedUpdate()
    {
        Vector3 place = body.position;
        if (place.sqrMagnitude > distance * distance)
            Move(new Vector3(Mathf.Round(place.x), Mathf.Round(place.y), Mathf.Round(place.z)));
        MoveSky();
    }

    private void Move(Vector3 by)
    {
        // Otherwise cockpit sounds can chirp when the world jumps.
        GetComponentsInChildren(true, sounds);
        foreach (AudioSource source in sounds)
            source.dopplerLevel = 0f;

        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded)
                continue;
            scene.GetRootGameObjects(roots);
            foreach (GameObject root in roots)
                // Screen canvases have no place in the world.
                if (!root.TryGetComponent(out Canvas canvas) || canvas.renderMode == RenderMode.WorldSpace)
                    root.transform.position -= by;
        }
        Physics.SyncTransforms();

        movedX += by.x;
        movedY += by.y;
        movedZ += by.z;

        // Restart the hand casters, or they sweep along the whole jump and touch other controls.
        GetComponentsInChildren(casters);
        foreach (SphereInteractionCaster caster in casters)
        {
            if (!caster.enabled)
                continue;
            caster.enabled = false;
            caster.enabled = true;
        }
        Moved?.Invoke(by);
    }

    // HDRP measures altitude for the sky from y = 0, so the planet has to move along.
    private void MoveSky()
    {
        if (sky == null)
        {
            Camera view = Camera.main;
            // HDRP is not ready before the first frame.
            if (view == null || !VolumeManager.instance.isInitialized || movedX == 0d && movedY == 0d && movedZ == 0d)
                return;
            VisualEnvironment scene = HDCamera.GetOrCreate(view).volumeStack.GetComponent<VisualEnvironment>();
            planetCentre = scene.centerMode.value == VisualEnvironment.PlanetMode.Manual
                ? scene.planetCenter.value
                : new Vector3(0f, -scene.planetRadius.value, 0f);
            var volume = new GameObject("Floating Origin Sky").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1000f;
            sky = volume.profile.Add<VisualEnvironment>();
            sky.planetRadius.Override(scene.planetRadius.value);
            sky.centerMode.Override(VisualEnvironment.PlanetMode.Manual);
            // Otherwise the sky light changes a little at every move. If you change the sun during play,
            // call HDRenderPipeline.RequestSkyEnvironmentUpdate().
            volume.profile.Add<PhysicallyBasedSky>().updateMode.Override(EnvironmentUpdateMode.OnDemand);
            // HDRP takes the planet for the sun colour only from here. One per scene.
            if (FindFirstObjectByType<StaticLightingSky>() == null)
                volume.gameObject.AddComponent<StaticLightingSky>().profile = volume.profile;
        }
        sky.planetCenter.Override(planetCentre - new Vector3((float)movedX, (float)movedY, (float)movedZ) / 1000f);
    }
}
