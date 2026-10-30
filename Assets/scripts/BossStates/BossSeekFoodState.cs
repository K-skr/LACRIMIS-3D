// Walks to the chosen food, reconsidering in case the player becomes the better meal.
public class BossSeekFoodState : BossStateBehaviour
{
    protected override string StateName => "Seek Food";

    protected override void Tick()
    {
        boss.UpdateFoodChoice();
        boss.SeekFood();
    }
}
