// Turns to face a player on its flank, and sweeps if they stay there.
public class BossRepositionState : BossStateBehaviour
{
    protected override string StateName => "Reposition";

    protected override void Tick()
    {
        boss.TickReposition();
    }
}
