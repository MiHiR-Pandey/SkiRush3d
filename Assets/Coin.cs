using UnityEngine;

public class Coin : MonoBehaviour
{
    public int coinValue = 1;

    [Header("Pickup FX")]
    public ParticleSystem pickupEffect; // assign prefab in inspector

    [Header("Animation")]
    public float spinSpeed = 180f; // degrees per second

    void Start()
    {
        // Ensure coin starts rotated -90° on X-axis
        transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
    }

    void Update()
    {
        // Spin animation around Y-axis
        transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.Self);
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            // Add coins
            Counter.instance.AddCoins(coinValue);
            SoundManager.instance.PlayCoinPickup();

            // Play particle effect
            if (pickupEffect != null)
            {
                ParticleSystem fx = Instantiate(pickupEffect, transform.position, Quaternion.identity);
                fx.Play();
                Destroy(fx.gameObject, fx.main.duration + fx.main.startLifetime.constantMax);
            }

            // Destroy coin
            Destroy(gameObject);
        }
    }
}
