// Over here I have implemented
public class BossAwareState : BossStateBehaviour
{
    protected override string StateName => "Aware";

    protected override void Enter()
    {
        boss.RestSword();
    }

    protected override void Tick()
    {
        boss.UpdateFoodChoice();
        if (!boss.HasFoodTarget)
            boss.HuntPlayer();
    }
}
