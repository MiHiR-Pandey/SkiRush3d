using UnityEngine;

public class PerformanceManager : MonoBehaviour
{
    [Header("Target FPS")]
    public int targetFrameRate = 60;   // Aim for 40–60 FPS
    public int minFrameRate = 40;

    [Header("Quality Settings")]
    public int lowQualityLevel = 0;    // Lowest quality index
    public int highQualityLevel = 2;   // Medium/high quality index

    private float checkInterval = 2f;  // seconds between checks
    private float timer = 0f;

    void Start()
    {
        // Set initial target
        Application.targetFrameRate = targetFrameRate;
        QualitySettings.vSyncCount = 0; // disable vsync for manual control
    }

    void Update()
    {
        timer += Time.unscaledDeltaTime;
        if (timer >= checkInterval)
        {
            int currentFPS = (int)(1f / Time.unscaledDeltaTime);

            // If FPS drops below minimum, lower quality
            if (currentFPS < minFrameRate)
            {
                QualitySettings.SetQualityLevel(lowQualityLevel, true);
            }
            else
            {
                QualitySettings.SetQualityLevel(highQualityLevel, true);
            }

            timer = 0f;
        }
    }
} 