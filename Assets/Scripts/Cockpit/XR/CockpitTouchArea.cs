using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(BoxCollider))]
public class CockpitTouchArea : XRSimpleInteractable
{
    [Min(0f)] public float edgeMargin = 0.002f;

    private BoxCollider area;

    protected override void Awake()
    {
        base.Awake();
        area = GetComponent<BoxCollider>();
    }

    public override bool IsHoverableBy(IXRHoverInteractor interactor) => base.IsHoverableBy(interactor) && IsOver(interactor);

    private bool IsOver(IXRInteractor interactor)
    {
        Vector3 finger = transform.InverseTransformPoint(interactor.GetAttachTransform(this).position) - area.center;
        return Mathf.Abs(finger.x) <= area.size.x * 0.5f + edgeMargin && Mathf.Abs(finger.y) <= area.size.y * 0.5f + edgeMargin;
    }
}
