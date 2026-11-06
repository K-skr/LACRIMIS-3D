using UnityEngine;

// Runs one sword swing. Used by all three attack states, each with its own type.
public class BossAttackState : BossStateBehaviour
{
    [SerializeField] private BossAI.AttackType attackType;

    protected override string StateName => "Attack " + attackType;

    protected override void Tick()
    {
        boss.TickAttack(boss.GetAttack(attackType));
    }
}
