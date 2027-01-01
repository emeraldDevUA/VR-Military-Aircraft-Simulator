using UnityEngine;

/// <summary>The right screen. It starts with the compass page.</summary>
[DisallowMultipleComponent]
public sealed class RightMfdHsdController : MfdDisplay
{
    [Header("Shared data source")]
    [SerializeField] private MonoBehaviour navigationDataSourceComponent;
    [SerializeField] private MonoBehaviour flightDataSourceComponent;
    [SerializeField] private NavigationSelectionState navigationSelectionState;

    public override MfdPlace Place => MfdPlace.Right;
    protected override MfdPage FirstPage => MfdPage.Situation;

    private void Awake() => Open(flightDataSourceComponent, navigationDataSourceComponent, null, navigationSelectionState);
}
