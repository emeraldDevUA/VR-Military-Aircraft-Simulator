using UnityEngine;

/// <summary>The left screen. It starts with the attitude page.</summary>
[DisallowMultipleComponent]
public sealed class LeftMfdDisplayController : MfdDisplay
{
    [Header("Data source")]
    [SerializeField] private MonoBehaviour flightDataSourceComponent;

    public override MfdPlace Place => MfdPlace.Left;
    protected override MfdPage FirstPage => MfdPage.Attitude;

    private void Awake()
    {
        Open(flightDataSourceComponent);
        StandbyDisplay.OpenBeside(this, flightDataSourceComponent);
    }
}
