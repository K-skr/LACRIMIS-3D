// Mood layer: a break after enraging, so it stays a special moment.
public class BossEnrageCooldownState : BossStateBehaviour
{
    protected override string StateName => "Enrage Cooldown";

    protected override void Begin() { }

    protected override void Tick()
    {
        boss.TickEnrageCooldown();
    }
}
