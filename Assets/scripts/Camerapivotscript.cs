using UnityEngine;

public class FollowHeadRotation : MonoBehaviour
{
    public Transform head;

    void LateUpdate()
    {
        transform.rotation = head.rotation;
    }
}