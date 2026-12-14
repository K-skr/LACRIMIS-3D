using UnityEngine;

// Goes on each state in Rat.controller, set to that state's type. The
// Animator's transitions choose the state; this only runs what it does.
public class RatState : StateMachineBehaviour
{
    [SerializeField] private RatAI.State state;
    private RatAI rat;

    public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        if (rat == null)
            rat = animator.GetComponent<RatAI>();
        rat.EnterState(state);
    }

    public override void OnStateUpdate(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        rat.TickState(state);
    }

    public override void OnStateExit(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        rat.ExitState(state);
    }
}
