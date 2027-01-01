using UnityEngine;

/// <summary>The lower screen between the pilot's knees. It starts with the radar page.</summary>
[DisallowMultipleComponent]
public sealed class LowerRadarDisplayController : MfdDisplay
{
    [Header("Shared flight and sensor sources")]
    [SerializeField] private MonoBehaviour flightDataSourceComponent;
    [SerializeField] private MonoBehaviour navigationDataSourceComponent;
    [SerializeField] private MonoBehaviour radarDataSourceComponent;

    public override MfdPlace Place => MfdPlace.Lower;
    protected override MfdPage FirstPage => MfdPage.Radar;

    private void Awake() => Open(flightDataSourceComponent, navigationDataSourceComponent, radarDataSourceComponent);
}
