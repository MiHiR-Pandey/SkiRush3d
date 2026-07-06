using UnityEngine;

public class JumpPad : MonoBehaviour
{
    [Header("Trampoline Settings")]
    public float bounceMultiplier = 1.5f;   // scales player’s current velocity
    public float minBounceForce = 10f;      // minimum upward force
    public float maxBounceForce = 30f;      // clamp maximum force
    public bool resetYVelocity = true;      // reset downward velocity before bounce

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            Rigidbody rb = other.GetComponent<Rigidbody>();
            if (rb != null)
            {
                // Reset Y velocity so bounce is consistent
                if (resetYVelocity)
                    rb.velocity = new Vector3(rb.velocity.x, 0f, rb.velocity.z);

                // Calculate bounce based on player’s momentum
                float bounceForce = Mathf.Clamp(rb.velocity.magnitude * bounceMultiplier, minBounceForce, maxBounceForce);

                // Apply upward impulse
                rb.AddForce(Vector3.up * bounceForce, ForceMode.Impulse);

                // Optional feedback
                Debug.Log("Trampoline bounce! Force: " + bounceForce);
            }
        }
    }
}
