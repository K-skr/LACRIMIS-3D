using UnityEngine;

// Base for the behaviours on the states in Famine.controller (Assets/Famine). The Animator's
// transitions choose the state; these only run what that state does.
//
// The controller sits on the boss's model, a child of the object with BossAI.
// Its transitions blend briefly so the clips don't pop, and during a blend
// Unity updates both states. Only the state being blended into runs its Tick,
// so two states never act at once.
public abstract class BossStateBehaviour : StateMachineBehaviour
{
    protected BossAI boss;
    protected abstract string StateName { get; }

    public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        if (boss == null)
            boss = animator.GetComponentInParent<BossAI>();
        Begin();
        Enter();
    }

    public override void OnStateUpdate(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        if (boss == null || boss.player == null)
            return;
        // Being blended out of: the next state is in charge now.
        if (animator.IsInTransition(layerIndex) &&
            animator.GetNextAnimatorStateInfo(layerIndex).fullPathHash != stateInfo.fullPathHash)
            return;
        Tick();
    }

    public override void OnStateExit(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        Exit();
    }

    // Mood states override this, because they run alongside the combat states
    // and must not reset their timers.
    protected virtual void Begin()
    {
        boss.BeginState(StateName);
    }

    protected virtual void Enter() { }
    protected abstract void Tick();
    protected virtual void Exit() { }
}
