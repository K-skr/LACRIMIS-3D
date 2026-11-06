// Eats the food, unless the player interrupts by coming close.
public class BossEatFoodState : BossStateBehaviour
{
    protected override string StateName => "Eat Food";

    protected override void Tick()
    {
        boss.TickEating();
    }

    protected override void Exit()
    {
        boss.StopEating();
    }
}
