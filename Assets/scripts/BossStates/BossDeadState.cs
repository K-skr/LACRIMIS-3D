// The boss has been defeated. Nothing leads out of this state.
public class BossDeadState : BossStateBehaviour
{
    protected override string StateName => "Dead";

    protected override void Tick() { }
}
