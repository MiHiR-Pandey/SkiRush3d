using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public class RetryMenu : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject retryPanel;
    [SerializeField] private TMP_Text scoreText;
    [SerializeField] private TMP_Text highScoreText;
    [SerializeField] private TMP_Text coinText;
    [SerializeField] private Button retryButton;

    private bool gameOver;

    private readonly string[] deathTags =
    {
        "Tree",
        "Rock",
        "Snowman",
        "Stump",
        "Bush",
        "Fence",
        "TreeStump"
    };

    private void Awake()
    {
        Time.timeScale = 1f;

        if (retryPanel != null)
            retryPanel.SetActive(false);

        if (retryButton != null)
            retryButton.onClick.AddListener(RestartGame);
    }

    private void OnDestroy()
    {
        if (retryButton != null)
            retryButton.onClick.RemoveListener(RestartGame);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (gameOver)
            return;

        string tagName = other.tag;
        Debug.Log("Hit: " + other.name);

        for (int i = 0; i < deathTags.Length; i++)
        {
            if (tagName == deathTags[i])
            {
                GameOver();
                return;
            }
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (gameOver)
            return;

        string tagName = collision.gameObject.tag;
        Debug.Log("Collision: " + collision.gameObject.name);

        for (int i = 0; i < deathTags.Length; i++)
        {
            if (tagName == deathTags[i])
            {
                GameOver();
                return;
            }
        }
    }

    private void GameOver()
    {
        gameOver = true;

        int score = PlayerPrefs.GetInt("Distance", 0);

        int highScore = PlayerPrefs.GetInt("HighScore", 0);

        if (score > highScore)
        {
            highScore = score;
            PlayerPrefs.SetInt("HighScore", highScore);
            PlayerPrefs.Save();
        }

        if (scoreText != null)
            scoreText.text = score.ToString();

        if (highScoreText != null)
            highScoreText.text = highScore.ToString();

        if (coinText != null)
            coinText.text = PlayerPrefs.GetInt("Coins", 0).ToString();

        if (retryPanel != null)
            retryPanel.SetActive(true);

        Time.timeScale = 0f;
    }

    public void RestartGame()
    {
        Time.timeScale = 1f;

        SceneManager.LoadScene(
            SceneManager.GetActiveScene().buildIndex
        );
    }
}