using UnityEngine;

/// <summary>
/// The head-up display. Its picture seems to be infinitely far away, so the horizon line lies on the
/// horizon wherever the pilot's head is, and it is visible only through the glass.
/// </summary>
[DisallowMultipleComponent]
public sealed class FighterHudDisplayController : MonoBehaviour
{
    private const string GlassName = "F-2-hud";
    private const string PictureName = "FighterHUD_RuntimeSymbology";

    [Header("Shared cockpit state")]
    [SerializeField] private MonoBehaviour flightDataSourceComponent;
    [SerializeField] private MonoBehaviour navigationDataSourceComponent;
    [SerializeField] private NavigationSelectionState navigationSelectionState;

    [Header("Existing cockpit geometry")]
    [SerializeField] private Transform combiner;

    [Header("Optical overlay")]
    [SerializeField, Range(0f, 0.35f)] private float combinerTintAlpha = 0.12f;
    [SerializeField, Min(0.0005f)] private float overlayOffsetMeters = 0.004f;
    [SerializeField, Range(0.1f, 4f)] private float brightness = 1f;

    private static readonly Color GlassColor = new Color(0.45f, 0.2f, 0.33f);
    private static readonly int TintId = Shader.PropertyToID("_Tint");
    private static readonly int PlaneId = Shader.PropertyToID("_Plane");

    private DisplaySurface surface;
    private CockpitDisplayLink link;
    private MeshRenderer glass;
    private Material originalGlassMaterial;
    private Material glassMaterial;

    private void Awake()
    {
        if (flightDataSourceComponent == null)
            flightDataSourceComponent = FindFirstObjectByType<MockFlightDataProvider>();
        glass = FindGlass();
        if (glass == null || !(flightDataSourceComponent is IFlightDataSource))
        {
            Debug.LogError("The head-up display needs the glass " + GlassName + " and a component with flight data.", this);
            enabled = false;
            return;
        }
        link = CockpitDisplayLink.Connect(flightDataSourceComponent, navigationDataSourceComponent, null, navigationSelectionState);

        // The glass also marks the place where the picture may appear.
        originalGlassMaterial = glass.sharedMaterial;
        glassMaterial = new Material(DisplaySurface.LoadShader("CockpitHudGlass"));
        glassMaterial.SetColor(TintId, Color.Lerp(Color.white, GlassColor, combinerTintAlpha));
        glass.sharedMaterial = glassMaterial;

        surface = new DisplaySurface(PictureName, transform, "CockpitHud");
        surface.Brightness = brightness;
        PlacePicture();
    }

    private void LateUpdate()
    {
        if (surface == null)
            return;
        HudPage.Draw(surface.Pen, link.Collect());
        surface.Show();
    }

    private void OnDestroy()
    {
        if (surface != null)
            surface.Destroy();
        if (glass != null && glass.sharedMaterial == glassMaterial)
            glass.sharedMaterial = originalGlassMaterial;
        if (glassMaterial != null)
            Destroy(glassMaterial);
    }

    /// <summary>The nearest visible glass. The jet has a second one, which is hidden behind the cockpit model.</summary>
    private MeshRenderer FindGlass()
    {
        if (combiner != null)
            return combiner.GetComponent<MeshRenderer>();
        for (Transform level = transform; level != null; level = level.parent)
        {
            foreach (MeshRenderer candidate in level.GetComponentsInChildren<MeshRenderer>())
            {
                if (candidate.name == GlassName && candidate.enabled)
                    return candidate;
            }
        }
        GameObject other = GameObject.Find(GlassName);
        return other != null ? other.GetComponent<MeshRenderer>() : null;
    }

    /// <summary>In the glass model the nose is -X and up is +Z. The picture has the nose at +Z and up at +Y.</summary>
    private void PlacePicture()
    {
        Transform model = glass.transform;
        surface.Transform.SetPositionAndRotation(model.position,
            Quaternion.LookRotation(model.TransformDirection(Vector3.left), model.TransformDirection(Vector3.forward)));

        Bounds bounds = glass.GetComponent<MeshFilter>().sharedMesh.bounds;
        var place = new Bounds(ToPicture(model, bounds.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(i & 1, i >> 1 & 1, i >> 2 & 1);
            place.Encapsulate(ToPicture(model, bounds.min + Vector3.Scale(bounds.size, corner)));
        }
        surface.SetBounds(place);

        // The glass leans toward the pilot: its top edge is the nearest part.
        float slope = -place.size.z / place.size.y;
        float offset = overlayOffsetMeters / surface.Transform.lossyScale.z;
        surface.Material.SetVector(PlaneId, new Vector4(place.min.z - offset - slope * place.max.y, slope));
    }

    private Vector3 ToPicture(Transform model, Vector3 point) => surface.Transform.InverseTransformPoint(model.TransformPoint(point));
}
