using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(BoxCollider))]
public class UICollider : MonoBehaviour
{
    public float depth = 10f;

    void Update()
    {
        var rect = (RectTransform)transform;
        var box = GetComponent<BoxCollider>();

        box.size = new Vector3(rect.rect.width, rect.rect.height, depth);
        box.center = new Vector3(
            (0.5f - rect.pivot.x) * rect.rect.width,
            (0.5f - rect.pivot.y) * rect.rect.height,
            0f);
    }
}