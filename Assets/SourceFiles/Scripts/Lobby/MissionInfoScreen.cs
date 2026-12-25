using System.Collections;
using UnityEngine;
using TMPro;

[RequireComponent(typeof(CanvasGroup))]
public class MissionInfoScreen : MonoBehaviour
{
    [Header("Texts")]
    public TMP_Text title;
    public TMP_Text location;
    public TMP_Text duration;
    public TMP_Text difficulty;
    public TMP_Text description;

    [Header("Hint (shown before a mission is selected)")]
    public GameObject hint;

    [Header("Animation")]
    public float slideDistance = 80f;
    public float animTime = 0.3f;

    CanvasGroup group;
    RectTransform rect;
    Vector2 shownPos;
    Coroutine anim;

    void Awake()
    {
        group = GetComponent<CanvasGroup>();
        rect = GetComponent<RectTransform>();
        shownPos = rect.anchoredPosition;

        group.alpha = 0;
        group.interactable = false;
        group.blocksRaycasts = false;
        rect.anchoredPosition = shownPos + new Vector2(slideDistance, 0);
        if (hint != null) hint.SetActive(true);
    }

    public void Show(MissionData m)
    {
        title.text = m.missionName;
        location.text = m.location;
        duration.text = m.durationMinutes + " min";
        difficulty.text = m.difficulty;
        description.text = m.description;

        if (hint != null) hint.SetActive(false);
        if (anim != null) StopCoroutine(anim);
        anim = StartCoroutine(SlideIn());
    }

    IEnumerator SlideIn()
    {
        group.interactable = true;
        group.blocksRaycasts = true;
        Vector2 from = shownPos + new Vector2(slideDistance, 0);

        float t = 0;
        while (t < 1)
        {
            t += Time.deltaTime / animTime;
            float e = 1 - Mathf.Pow(1 - Mathf.Clamp01(t), 3);
            rect.anchoredPosition = Vector2.Lerp(from, shownPos, e);
            group.alpha = e;
            yield return null;
        }
        rect.anchoredPosition = shownPos;
        group.alpha = 1;
    }
}