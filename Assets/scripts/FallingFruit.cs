using UnityEngine;

// Drops a piece of fruit from a tree to the ground, with one small bounce.
// Added by FruitTreeDropper. Moves the fruit itself rather than using physics,
// so it never pushes the player or rolls away.
public class FallingFruit : MonoBehaviour
{
    public float gravity = -20f;
    [Tooltip("Height above the ground it rests at.")]
    public float restHeight = 0.25f;
    [Tooltip("Layers it lands on.")]
    public LayerMask groundLayers = 1 << 6;

    private float velocity;
    private float groundY;
    private bool bounced;

    void Start()
    {
        groundY = transform.position.y - 50f;
        if (Physics.Raycast(transform.position, Vector3.down, out RaycastHit hit, 100f, groundLayers, QueryTriggerInteraction.Ignore))
            groundY = hit.point.y;
    }

    void Update()
    {
        velocity += gravity * Time.deltaTime;
        Vector3 position = transform.position;
        position.y += velocity * Time.deltaTime;
        float rest = groundY + restHeight;
        if (position.y <= rest)
        {
            position.y = rest;
            if (!bounced && velocity < -3f)
            {
                bounced = true;
                velocity = -velocity * 0.25f;
            }
            else
            {
                transform.position = position;
                enabled = false;
                return;
            }
        }
        transform.position = position;
    }
}
