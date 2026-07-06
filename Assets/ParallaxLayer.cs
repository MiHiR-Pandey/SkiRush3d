using UnityEngine;

public class ParallaxManager : MonoBehaviour
{
    [Header("References")]
    public Transform player;
    public Transform farMountains;
    public Transform midMountains;
    public Transform nearMountains;

    [Header("Settings")]
    [Tooltip("How far behind the player the layers stay.")]
    public float distanceFromPlayer = 1000f;

    [Tooltip("Downhill slope factor (match SnowChunk downhillFactor).")]
    public float downhillFactor = 0.08f;

    [Tooltip("Subtle horizontal sway speed for juicy motion.")]
    public float swaySpeed = 0.2f;
    [Tooltip("Amplitude of horizontal sway.")]
    public float swayAmount = 5f;

    [Tooltip("Vertical bobbing speed for subtle breathing motion.")]
    public float bobSpeed = 0.1f;
    [Tooltip("Amplitude of vertical bobbing.")]
    public float bobAmount = 2f;

    private Vector3 farBasePos;
    private Vector3 midBasePos;
    private Vector3 nearBasePos;

    void Start()
    {
        if (farMountains) farBasePos = farMountains.position;
        if (midMountains) midBasePos = midMountains.position;
        if (nearMountains) nearBasePos = nearMountains.position;
    }

    void LateUpdate()
    {
        if (!player) return;

        // Always stay behind player at fixed distance
        float baseZ = player.position.z - distanceFromPlayer;

        // Apply downhill slope (same as terrain)
        float slopeY = -player.position.z * downhillFactor;

        // Subtle juicy motion
        float sway = Mathf.Sin(Time.time * swaySpeed) * swayAmount;
        float bob = Mathf.Sin(Time.time * bobSpeed) * bobAmount;

        if (farMountains)
            farMountains.position = new Vector3(farBasePos.x + sway * 0.3f,
                                                farBasePos.y + bob * 0.2f + slopeY,
                                                baseZ);

        if (midMountains)
            midMountains.position = new Vector3(midBasePos.x + sway * 0.6f,
                                                midBasePos.y + bob * 0.4f + slopeY,
                                                baseZ);

        if (nearMountains)
            nearMountains.position = new Vector3(nearBasePos.x + sway,
                                                nearBasePos.y + bob + slopeY,
                                                baseZ);
    }
}
