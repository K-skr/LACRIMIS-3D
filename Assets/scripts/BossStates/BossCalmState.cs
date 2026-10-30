// Mood layer: tracks the boss's anger and decides when it's worth enraging.
public class BossCalmState : BossStateBehaviour
{
    protected override string StateName => "Calm";

    protected override void Begin() { }

    protected override void Tick()
    {
        boss.ConsiderEnrage();
    }
}
