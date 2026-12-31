using UnityEngine;

[RequireComponent(typeof(Radar))]
public class RadarHud : MonoBehaviour
{
    [SerializeField] private Camera m_camera;          // empty = main camera
    [SerializeField] private Color m_color = Color.red;
    [SerializeField, Min(8f)] private float m_diameter = 40f; // pixels

    private Radar m_radar;
    private Texture2D m_ring;

    private void Awake()
    {
        m_radar = GetComponent<Radar>();
        m_ring = CreateRing(64, 4f);
    }

    private void OnDestroy() => Destroy(m_ring);

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;

        Camera cam = m_camera != null ? m_camera : Camera.main;
        if (cam == null) return;

        Color previous = GUI.color;
        GUI.color = m_color;

        foreach (var reading in m_radar.Readings)
        {
            Vector2 p = ToGuiPoint(cam, reading.Value);
            GUI.DrawTexture(new Rect(p.x - m_diameter / 2f, p.y - m_diameter / 2f,
                                     m_diameter, m_diameter), m_ring);
        }

        GUI.color = previous;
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