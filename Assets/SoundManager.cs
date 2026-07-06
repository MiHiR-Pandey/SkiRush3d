using UnityEngine;

public class SoundManager : MonoBehaviour
{
    public static SoundManager instance;

    [Header("Audio Sources")]
    public AudioSource sfxSource;        // for 2D sounds (coin, UI, etc.)
    public AudioSource snowboardSource;  // dedicated source for snowboarding loop
    public AudioSource sfx3DTemplate;    // prefab for 3D sounds (tree hits, etc.)

    [Header("Clips")]
    public AudioClip snowboardClip;
    public AudioClip coinClip;
    public AudioClip treeClip;
    public AudioClip snowmanClip;
    public AudioClip stumpClip;
    public AudioClip bushClip;
    public AudioClip fenceClip;

    void Awake()
    {
        if (instance == null) instance = this;
        else Destroy(gameObject);
    }

    // --- Snowboard sound handling ---
    public void StartSnowboard()
    {
        if (snowboardSource != null && !snowboardSource.isPlaying)
        {
            snowboardSource.clip = snowboardClip;
            snowboardSource.loop = true;
            snowboardSource.Play();
        }
    }

    public void StopSnowboard()
    {
        if (snowboardSource != null && snowboardSource.isPlaying)
        {
            snowboardSource.Stop();
        }
    }

    // --- Other sounds ---
    public void Play2D(AudioClip clip)
    {
        if (clip != null) sfxSource.PlayOneShot(clip);
    }

    public void Play3D(AudioClip clip, Vector3 pos)
    {
        if (clip == null || sfx3DTemplate == null) return;
        AudioSource src = Instantiate(sfx3DTemplate, pos, Quaternion.identity);
        src.clip = clip;
        src.Play();
        Destroy(src.gameObject, clip.length);
    }

    public void PlayCoinPickup() => Play2D(coinClip);
    public void PlayTreeHit(Vector3 pos) => Play3D(treeClip, pos);
    public void PlaySnowmanHit(Vector3 pos) => Play3D(snowmanClip, pos);
    public void PlayStumpHit(Vector3 pos) => Play3D(stumpClip, pos);
    public void PlayBushHit(Vector3 pos) => Play3D(bushClip, pos);
    public void PlayFenceHit(Vector3 pos) => Play3D(fenceClip, pos);
}
