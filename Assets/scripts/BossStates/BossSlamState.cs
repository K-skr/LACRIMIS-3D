// Leaps at the player, or at food, and slams the ground on landing.
public class BossSlamState : BossStateBehaviour
{
    protected override string StateName => "Attack Ground Slam";

    protected override void Tick()
    {
        boss.TickSlam();
    }

    protected override void Exit()
    {
        boss.EndSlam();
    }
}
