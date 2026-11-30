using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[DefaultExecutionOrder(-110)]
public class CockpitPokeGate : MonoBehaviour
{
    public XRPokeInteractor poke;
    public NearFarInteractor grab;

    private void Update()
    {
        bool allow = !grab.isActiveAndEnabled || !grab.selectInput.ReadIsPerformed();
        poke.allowHover = allow;
        poke.allowSelect = allow;
    }

    private void OnDisable()
    {
        poke.allowHover = true;
        poke.allowSelect = true;
    }
}
