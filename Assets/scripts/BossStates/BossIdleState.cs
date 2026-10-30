// Waits for the player to enter the arena.
public class BossIdleState : BossStateBehaviour
{
    protected override string StateName => "Idle";

    protected override void Tick()
    {
        boss.CheckForPlayerInArena();
    }
}
