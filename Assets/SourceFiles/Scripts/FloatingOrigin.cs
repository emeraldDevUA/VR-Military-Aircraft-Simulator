using System;
using System.Collections.Generic;
using CesiumForUnity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

// Keeps the pilot's seat in the centre of the world: after every physics step the world moves back instead.
// Positions are 32-bit floats: 20 km out they snap to 2 mm steps, and the cockpit visibly shakes.
// The pixels of the sun's shadow stand still in the world: in a seat that flies through them, shadows flicker.
// Added by PlayerControllerScript. Only one jet may have it.
[DefaultExecutionOrder(-32000)] // first, so no script sees a half-moved world
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public sealed class FloatingOrigin : MonoBehaviour
{
    /// <summary>Raised after every move. Subtract the vector from any world position you keep.</summary>
    public static event Action<Vector3> Moved;

    private static double movedX, movedY, movedZ;
    private static VisualEnvironment sky;
    private static PhysicallyBasedSky air;
    private static Vector3 planetCentre;

    private readonly List<GameObject> roots = new List<GameObject>();
    // What the last move lost to rounding. Without it, the ground drifts away in a long flight.
    private readonly Dictionary<GameObject, Vector3> rests = new Dictionary<GameObject, Vector3>();
    private Rigidbody body;
    private Vector3 seat;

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
        Camera view = Camera.main;
        if (view != null && view.transform.IsChildOf(transform))
            seat = transform.InverseTransformPoint(view.transform.position);
        // Otherwise cockpit sounds can chirp when the world moves.
        foreach (AudioSource source in GetComponentsInChildren<AudioSource>(true))
            source.dopplerLevel = 0f;
    }

    // Update comes after the physics step and before the hands and the picture.
    private void Update()
    {
        Vector3 place = transform.TransformPoint(seat);
        if (body.interpolation == RigidbodyInterpolation.None && place.sqrMagnitude > 1e-8f) // 0.1 mm
            Move(place);
        MoveSky();
    }

    // With interpolation the jet is drawn between two physics steps and can't be held still: it only stays near.
    private void FixedUpdate()
    {
        if (body.interpolation == RigidbodyInterpolation.None || body.position.sqrMagnitude < 500f * 500f)
            return;
        Move(body.position);
        // Restart the hand casters, or they sweep along the whole jump and touch other controls.
        foreach (SphereInteractionCaster caster in GetComponentsInChildren<SphereInteractionCaster>())
        {
            if (!caster.enabled)
                continue;
            caster.enabled = false;
            caster.enabled = true;
        }
    }

    private void Move(Vector3 by)
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded)
                continue;
            scene.GetRootGameObjects(roots);
            foreach (GameObject root in roots)
                // Screen canvases have no place in the world.
                if (!root.TryGetComponent(out Canvas canvas) || canvas.renderMode == RenderMode.WorldSpace)
                    MoveBack(root, by);
        }
        Physics.SyncTransforms();

        movedX += by.x;
        movedY += by.y;
        movedZ += by.z;
        Moved?.Invoke(by);
    }

    private void MoveBack(GameObject root, Vector3 by)
    {
        rests.TryGetValue(root, out Vector3 rest);
        Vector3 before = root.transform.position, wanted = by + rest, after = before - wanted;
        root.transform.position = after;
        rests[root] = wanted - (before - after);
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
            air = volume.profile.Add<PhysicallyBasedSky>();
            // HDRP takes the planet for the sun colour only from here. One per scene.
            if (FindFirstObjectByType<StaticLightingSky>() == null)
                volume.gameObject.AddComponent<StaticLightingSky>().profile = volume.profile;
        }
        else
            // One picture later, when the sky light is right. Otherwise it changes a little at every move.
            // If you change the sun during play, call HDRenderPipeline.RequestSkyEnvironmentUpdate().
            air.updateMode.Override(EnvironmentUpdateMode.OnDemand);
        sky.planetCenter.Override(planetCentre - new Vector3((float)movedX, (float)movedY, (float)movedZ) / 1000f);
    }
}
