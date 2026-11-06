using UnityEngine;
using UnityEngine.UI;

// Boss health bar. Stays hidden until the boss notices the player.
public class BossHealthBar : MonoBehaviour
{
    [Header("References")]
    public BossAI boss;
    public BossHealth health;
    [Tooltip("Shown once the boss wakes up. Keep this script on a parent of it.")]
    public GameObject panel;
    [Tooltip("Bar whose width is driven by anchorMax.x.")]
    public RectTransform fill;
    public Text label;

    [Header("Display")]
    public string bossName = "GLUTTONY";

    void Update()
    {
        if (boss == null || health == null)
            return;

        bool awake = boss.IsAwake;
        if (panel != null && panel.activeSelf != awake)
            panel.SetActive(awake);
        if (!awake)
            return;

        if (fill != null)
        {
            Vector2 max = fill.anchorMax;
            max.x = Mathf.Clamp01(health.Fraction);
            fill.anchorMax = max;
        }
        if (label != null)
            label.text = boss.IsDefeated ? bossName + " - DEFEATED" : boss.IsEnraged ? bossName + " - ENRAGED" : bossName;
    }
}
