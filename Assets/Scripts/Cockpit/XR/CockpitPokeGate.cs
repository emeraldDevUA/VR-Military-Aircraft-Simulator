using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[DefaultExecutionOrder(-110)]
public class CockpitPokeGate : MonoBehaviour
{
    public XRPokeInteractor poke;
    public NearFarInteractor grab;
    public CockpitHand hand;

    private void Update()
    {
        bool allow = (!grab.isActiveAndEnabled || !grab.selectInput.ReadIsPerformed())
            && (hand == null || !hand.isActiveAndEnabled || hand.IsPointing);
        poke.allowHover = allow;
        poke.allowSelect = allow;
    }

    private void OnDisable()
    {
        poke.allowHover = true;
        poke.allowSelect = true;
    }
}
