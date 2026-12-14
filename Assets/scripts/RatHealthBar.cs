using UnityEngine;
using UnityEngine.UI;

// A small health bar that floats over a rat once it has noticed the player or
// been hurt. Builds itself, so the rat prefab needs nothing else.
public class RatHealthBar : MonoBehaviour
{
    [Tooltip("Height above the rat's origin.")]
    public float height = 0.75f;
    [Tooltip("Width and height in metres.")]
    public Vector2 size = new Vector2(0.5f, 0.06f);
    public Color fillColor = new Color(0.85f, 0.15f, 0.15f);
    public Color backColor = new Color(0f, 0f, 0f, 0.6f);

    private BossHealth health;
    private RatAI rat;
    private Transform bar;
    private RectTransform fill;
    private Camera viewCamera;

    void Awake()
    {
        health = GetComponent<BossHealth>();
        rat = GetComponent<RatAI>();
        Build();
    }

    void Build()
    {
        // 100 canvas units per metre.
        var root = new GameObject("Health Bar", typeof(RectTransform), typeof(Canvas));
        bar = root.transform;
        bar.SetParent(transform, false);
        bar.localPosition = Vector3.up * height;
        bar.localScale = Vector3.one * 0.01f;
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rootRect = (RectTransform)bar;
        rootRect.sizeDelta = size * 100f;

        var back = new GameObject("Back", typeof(RectTransform), typeof(Image));
        back.transform.SetParent(bar, false);
        Stretch((RectTransform)back.transform);
        back.GetComponent<Image>().color = backColor;

        var front = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        front.transform.SetParent(bar, false);
        fill = (RectTransform)front.transform;
        Stretch(fill);
        front.GetComponent<Image>().color = fillColor;

        root.SetActive(false);
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    void LateUpdate()
    {
        if (health == null || bar == null)
            return;
        bool show = !health.IsDead && (health.Fraction < 1f || (rat != null && rat.IsAlerted));
        if (bar.gameObject.activeSelf != show)
            bar.gameObject.SetActive(show);
        if (!show)
            return;

        Vector2 max = fill.anchorMax;
        max.x = Mathf.Clamp01(health.Fraction);
        fill.anchorMax = max;

        if (viewCamera == null)
            viewCamera = Camera.main;
        if (viewCamera != null)
            bar.rotation = Quaternion.LookRotation(bar.position - viewCamera.transform.position);
    }
}
