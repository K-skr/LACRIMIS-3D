using UnityEngine;

// Base for the behaviours on the states in Boss.controller. The Animator's
// transitions choose the state; these only run what that state does.
public abstract class BossStateBehaviour : StateMachineBehaviour
{
    protected BossAI boss;
    protected abstract string StateName { get; }

    public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        if (boss == null)
            boss = animator.GetComponent<BossAI>();
        Begin();
        Enter();
    }

    public override void OnStateUpdate(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        if (boss.player != null)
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
