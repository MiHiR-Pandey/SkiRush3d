using UnityEngine;
using TMPro;

public class FPSCounter : MonoBehaviour
{
    [Header("UI")]
    public TMP_Text fpsText;   // Assign a TMP Text object in the Inspector

    [Header("Settings")]
    public float updateInterval = 0.5f; // How often to update FPS (seconds)

    private float timer;
    private int frames;
    private float fps;

    void Update()
    {
        frames++;
        timer += Time.unscaledDeltaTime;

        if (timer >= updateInterval)
        {
            fps = frames / timer;
            fpsText.text = $"FPS: {Mathf.RoundToInt(fps)}";

            frames = 0;
            timer = 0f;
        }
    }
} 