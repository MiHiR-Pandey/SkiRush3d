using UnityEngine;
using TMPro;

public class Counter : MonoBehaviour
{
    public static Counter instance;

    [Header("UI")]
    public TMP_Text coinText;
    public TMP_Text distanceText;

    private int coins = 0;
    private float startZ;
    private Transform player;

    // Pop animation settings
    public float popScale = 1.3f;
    public float popDuration = 0.2f;

    private float gameStartTime;
    private int lastPopDistance = 0;

    void Awake()
    {
        if (instance == null) instance = this;
    }

    void Start()
    {
        player = GameObject.FindGameObjectWithTag("Player").transform;
        startZ = player.position.z;
        gameStartTime = Time.time;

        // Load saved data
        coins = PlayerPrefs.GetInt("Coins", 0);
        coinText.text = coins.ToString();

        int savedDistance = PlayerPrefs.GetInt("Distance", 0);
        distanceText.text = savedDistance.ToString();
    }

    void Update()
    {
        int distance = Mathf.FloorToInt(player.position.z - startZ);
        distanceText.text = distance.ToString();

        // Save distance continuously
        PlayerPrefs.SetInt("Distance", distance);

        // --- Score pop logic ---
        float elapsed = Time.time - gameStartTime;
        int interval = (elapsed < 180f) ? 1000 : 5000; // 3 minutes = 180s

        if (distance >= lastPopDistance + interval)
        {
            lastPopDistance = distance;
            StartCoroutine(PopText(distanceText));
        }
    }

    public void AddCoins(int amount)
    {
        coins += amount;
        coinText.text = coins.ToString();

        // Save coins
        PlayerPrefs.SetInt("Coins", coins);

        // Pop coin text every time
        StartCoroutine(PopText(coinText));
    }

    // --- Pop animation coroutine ---
    private System.Collections.IEnumerator PopText(TMP_Text textElement)
    {
        Vector3 originalScale = textElement.transform.localScale;
        Vector3 targetScale = originalScale * popScale;

        float timer = 0f;
        while (timer < popDuration)
        {
            timer += Time.deltaTime;
            float t = timer / popDuration;
            textElement.transform.localScale = Vector3.Lerp(originalScale, targetScale, t);
            yield return null;
        }

        // shrink back
        timer = 0f;
        while (timer < popDuration)
        {
            timer += Time.deltaTime;
            float t = timer / popDuration;
            textElement.transform.localScale = Vector3.Lerp(targetScale, originalScale, t);
            yield return null;
        }

        textElement.transform.localScale = originalScale;
    }
}
