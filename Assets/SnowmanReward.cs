using UnityEngine;

public class SnowmanReward : MonoBehaviour
{
    public int coinValue = 10;
    [Header("Burst FX")]
    public GameObject cubeBurstPrefab; // assign prefab with voxel cubes + Rigidbody

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            // Add coins
            Counter.instance.AddCoins(coinValue);

            // Spawn cube burst effect
            if (cubeBurstPrefab != null)
            {
                GameObject burst = Instantiate(cubeBurstPrefab, transform.position, Quaternion.identity);

                // Apply random scatter force to each cube child
                foreach (Transform child in burst.transform)
                {
                    Rigidbody rb = child.GetComponent<Rigidbody>();
                    if (rb != null)
                    {
                        Vector3 randomDir = Random.insideUnitSphere.normalized;
                        rb.AddForce(randomDir * 0.5f, ForceMode.Impulse);
                    }
                }

                // Clean up burst after a few seconds
                Destroy(burst, 4f);
            }

            // Destroy snowman
            Destroy(gameObject);
        }
    }
}
