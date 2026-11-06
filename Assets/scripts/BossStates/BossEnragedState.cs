// Mood layer: faster and fully focused on the player, for a few seconds.
public class BossEnragedState : BossStateBehaviour
{
    protected override string StateName => "Enraged";

    protected override void Begin() { }

    protected override void Enter()
    {
        boss.BeginEnrage();
    }

    protected override void Tick()
    {
        boss.TickEnrage();
    }

    protected override void Exit()
    {
        boss.EndEnrage();
    }
}
