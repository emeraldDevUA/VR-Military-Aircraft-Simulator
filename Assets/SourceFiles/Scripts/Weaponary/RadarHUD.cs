using UnityEngine;

[RequireComponent(typeof(Radar))]
public class RadarHud : MonoBehaviour
{
    [SerializeField] private Camera m_camera;          // empty = main camera
    [SerializeField] private Color m_color = Color.red;
    [SerializeField, Min(8f)] private float m_diameter = 40f; // pixels

    [SerializeField] private Color m_selectedColor = Color.yellow;

    [SerializeField] private InputSource m_input;

    // Null when nothing is selected
    public RadarOrb Selected { get; private set; }

    private Radar m_radar;
    private Texture2D m_ring;
    private int m_lastSlot = -1;

    private void Awake()
    {
        m_radar = GetComponent<Radar>();
        if (m_input == null) m_input = GetComponentInParent<InputSource>();
        if (m_input == null) m_input = FindFirstObjectByType<InputSource>();
        m_ring = CreateRing(64, 4f);
    }

    private void OnDestroy() => Destroy(m_ring);

    private void Update()
    {
        if (Selected == null || !Selected.isActiveAndEnabled) Selected = null;
        if (m_input == null || m_input.TargetSlot < 0) return;

        // Reselect only when the selector moves or the selection is lost,
        // so a lock doesn't jump when other orbs appear or disappear
        int slot = m_input.TargetSlot;
        if (slot == m_lastSlot && Selected != null) return;

        m_lastSlot = slot;
        Selected = OrbInSlot(slot);
    }

    // Slots follow the order in which the detected orbs registered
    private RadarOrb OrbInSlot(int slot)
    {
        int index = 0;
        foreach (RadarOrb orb in RadarOrb.Active)
        {
            if (!m_radar.Readings.ContainsKey(orb)) continue;
            if (index == slot) return orb;
            index++;
        }
        return null;
    }

    private void OnGUI()
    {
        Camera cam = m_camera != null ? m_camera : Camera.main;
        if (cam == null) return;

        if (Event.current.type != EventType.Repaint) return;

        Color previous = GUI.color;
        foreach (var reading in m_radar.Readings)
        {
            bool selected = reading.Key == Selected;
            float size = selected ? m_diameter * 1.5f : m_diameter;
            Vector2 p = ToGuiPoint(cam, reading.Value);

            GUI.color = selected ? m_selectedColor : m_color;
            GUI.DrawTexture(new Rect(p.x - size / 2f, p.y - size / 2f, size, size), m_ring);
            GUI.Label(new Rect(p.x + size / 2f, p.y - 10f, 30f, 20f), SlotLabel(reading.Key));
        }

        GUI.color = previous;
    }

    // Selector position (1-8) for an orb, or empty if it is beyond the eighth
    private string SlotLabel(RadarOrb orb)
    {
        for (int slot = 0; slot < InputSource.TargetSlotCount; slot++)
            if (OrbInSlot(slot) == orb) return (slot + 1).ToString();
        return "";
    }

    private Vector2 ToGuiPoint(Camera cam, Vector3 world)
    {
        Vector3 screen = cam.WorldToScreenPoint(world);
        float margin = m_diameter / 2f;

        bool visible = screen.z > 0f
                       && screen.x >= margin && screen.x <= Screen.width - margin
                       && screen.y >= margin && screen.y <= Screen.height - margin;

        if (!visible)
        {
            // Point from the screen center toward the target, then stop at the edge
            Vector3 local = cam.transform.InverseTransformPoint(world);
            Vector2 dir = new Vector2(local.x, local.y);
            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.down; // directly behind
            dir.Normalize();

            Vector2 center = new Vector2(Screen.width, Screen.height) / 2f;
            float scale = Mathf.Min(
                (center.x - margin) / Mathf.Max(Mathf.Abs(dir.x), 0.0001f),
                (center.y - margin) / Mathf.Max(Mathf.Abs(dir.y), 0.0001f));
            screen = center + dir * scale;
        }

        // GUI coordinates start at the top left, screen coordinates at the bottom left
        return new Vector2(screen.x, Screen.height - screen.y);
    }

    private static Texture2D CreateRing(int size, float thickness)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float radius = size / 2f;

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius));
            bool onRing = d <= radius && d >= radius - thickness;
            texture.SetPixel(x, y, onRing ? Color.white : Color.clear);
        }

        texture.Apply();
        return texture;
    }
}