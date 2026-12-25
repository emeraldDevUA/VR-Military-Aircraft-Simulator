using CesiumForUnity;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

[DisallowMultipleComponent]
[RequireComponent(typeof(Volume))]
public sealed class GeoreferencedCloudPlanetCenter : MonoBehaviour
{
    private const float MetersPerKilometer = 1000f;

    [SerializeField] private CesiumGeoreference georeference;

    private Volume volume;
    private VolumeProfile previousProfile;
    private VolumeProfile runtimeProfile;
    private VisualEnvironment runtimeEnvironment;
    private double3 fixedCenter;
    private bool hasFixedCenter;

    private void OnEnable()
    {
        if (georeference == null)
            return;

        volume = GetComponent<Volume>();
        previousProfile = volume.HasInstantiatedProfile() ? volume.profile : null;
        VolumeProfile sourceProfile = previousProfile != null ? previousProfile : volume.sharedProfile;
        if (sourceProfile == null ||
            !sourceProfile.TryGet(out VisualEnvironment sourceEnvironment) ||
            sourceEnvironment.renderingSpace.value != RenderingSpace.World)
            return;

        if (!hasFixedCenter)
        {
            Vector3 worldCenter = sourceEnvironment.centerMode.value == VisualEnvironment.PlanetMode.Automatic
                ? Vector3.down * (sourceEnvironment.planetRadius.value * MetersPerKilometer)
                : sourceEnvironment.planetCenter.value * MetersPerKilometer;
            Vector3 localCenter = georeference.transform.InverseTransformPoint(worldCenter);
            fixedCenter = georeference.TransformUnityPositionToEarthCenteredEarthFixed(
                new double3(localCenter.x, localCenter.y, localCenter.z));
            hasFixedCenter = true;
        }

        runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        runtimeProfile.hideFlags = HideFlags.DontSave;
        foreach (VolumeComponent component in sourceProfile.components)
        {
            VolumeComponent copy = Instantiate(component);
            copy.hideFlags = HideFlags.DontSave;
            runtimeProfile.components.Add(copy);
        }

        runtimeProfile.TryGet(out runtimeEnvironment);
        runtimeEnvironment.centerMode.Override(VisualEnvironment.PlanetMode.Manual);
        UpdatePlanetCenter();
        volume.profile = runtimeProfile;
        georeference.changed += UpdatePlanetCenter;
    }

    private void UpdatePlanetCenter()
    {
        double3 localCenter = georeference.TransformEarthCenteredEarthFixedPositionToUnity(fixedCenter);
        Vector3 worldCenter = georeference.transform.TransformPoint(
            new Vector3((float)localCenter.x, (float)localCenter.y, (float)localCenter.z));
        runtimeEnvironment.planetCenter.Override(worldCenter / MetersPerKilometer);
    }

    private void OnDisable()
    {
        if (runtimeProfile == null)
            return;

        if (georeference != null)
            georeference.changed -= UpdatePlanetCenter;
        if (volume != null && volume.HasInstantiatedProfile() && volume.profile == runtimeProfile)
            volume.profile = previousProfile;

        foreach (VolumeComponent component in runtimeProfile.components)
            Destroy(component);
        runtimeProfile.components.Clear();
        Destroy(runtimeProfile);
        runtimeProfile = null;
        runtimeEnvironment = null;
        previousProfile = null;
    }
}
