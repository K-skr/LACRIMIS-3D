using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// Coordinates the arena around the existing Animator-driven boss. Combat remains in BossAI.
[DisallowMultipleComponent]
public sealed class BossArenaEncounter : MonoBehaviour
{
    public enum EncounterState { Waiting, Fighting, Completed, Failed }

    [SerializeField] private BossAI boss;
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private GameObject entranceSeal;
    [SerializeField] private FoodSpawner foodSpawner;
    [SerializeField] private Text announcement;
    [SerializeField] private Light altarLight;
    [SerializeField] private UnityEvent completed = new UnityEvent();

    public EncounterState State { get; private set; }
    public UnityEvent Completed => completed;

    void Start()
    {
        if (boss == null || playerHealth == null || entranceSeal == null)
        {
            Debug.LogError("BossArenaEncounter: encounter references are incomplete.", this);
            enabled = false;
            return;
        }
        State = EncounterState.Waiting;
        entranceSeal.SetActive(false);
        if (foodSpawner != null) foodSpawner.gameObject.SetActive(false);
        SetAnnouncement("THE HUNGERING COURT\nCross the inner threshold");
    }

    void LateUpdate()
    {
        if (State == EncounterState.Completed || State == EncounterState.Failed) return;
        // BossAI performs its normal death transition before this coordinator completes the fight.
        if (boss.IsDefeated)
        {
            State = EncounterState.Completed;
            entranceSeal.SetActive(false);
            if (foodSpawner != null) foodSpawner.gameObject.SetActive(false);
            if (altarLight != null) altarLight.color = new Color(0.35f, 0.8f, 1f);
            SetAnnouncement("GLUTTONY VANQUISHED\nThe threshold is open");
            completed.Invoke();
        }
        else if (playerHealth.IsDead)
        {
            State = EncounterState.Failed;
            if (foodSpawner != null) foodSpawner.gameObject.SetActive(false);
            SetAnnouncement(""); // Existing PlayerHUD owns death and R-to-retry.
        }
        else if (State == EncounterState.Waiting && boss.IsAwake)
        {
            State = EncounterState.Fighting;
            entranceSeal.SetActive(true);
            if (foodSpawner != null) foodSpawner.gameObject.SetActive(true);
            SetAnnouncement(""); // Existing BossHealthBar owns combat presentation.
        }
    }

    void SetAnnouncement(string message)
    {
        if (announcement != null) announcement.text = message;
    }
}
