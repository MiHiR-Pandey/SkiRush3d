using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Simple skidmark manager that spawns pooled quad decals on terrain chunks.
/// Designed to work with generated chunks (parents decals to hit collider.transform).
/// Use an Unlit Transparent material with a soft circular/oval PNG (alpha falloff).
/// </summary>
[DisallowMultipleComponent]
public class SkidmarkManagerSimple : MonoBehaviour
{
    [Header("References")]
    public Transform player;

    [Header("Raycast / Layers")]
    public LayerMask terrainLayer;
    public float raycastHeight = 0.6f;
    public float raycastDistance = 1.2f;
    public bool debugRay = false;

    [Header("Skid spawn")]
    [Tooltip("Seconds between spawn attempts")]
    public float spawnInterval = 0.06f;
    [Tooltip("World diameter of each skid decal")]
    public float skidSize = 0.5f;
    [Tooltip("How long a decal stays visible (seconds)")]
    public float skidLifetime = 5f;
    [Tooltip("Number of pooled decal objects")]
    public int poolSize = 120;

    [Header("Material / Texture")]
    [Tooltip("Material used for skid decals. Use Unlit Transparent or URP Unlit Graph material.")]
    public Material skidMaterial; // assign Unlit Transparent material
    [Tooltip("Optional texture override (will be assigned to material at runtime)")]
    public Texture2D skidTexture;

    // internal pool
    class Decal
    {
        public GameObject go;
        public float spawnTime;
        public Transform parentChunk;
    }

    Queue<Decal> pool = new Queue<Decal>();
    List<Decal> active = new List<Decal>();
    Material instanceMaterial;
    MaterialPropertyBlock mpb;
    float timer;

    void Awake()
    {
        mpb = new MaterialPropertyBlock();
    }

    void Start()
    {
        // create instance material so we can change texture/color without modifying asset
        if (skidMaterial != null)
            instanceMaterial = new Material(skidMaterial);
        else
            instanceMaterial = null;

        if (instanceMaterial != null && skidTexture != null)
            instanceMaterial.mainTexture = skidTexture;

        // prewarm pool
        for (int i = 0; i < poolSize; i++)
        {
            var go = CreateDecalObject();
            go.SetActive(false);
            pool.Enqueue(new Decal { go = go });
        }
    }

    void Update()
    {
        timer += Time.deltaTime;
        if (timer >= spawnInterval)
        {
            timer = 0f;
            TrySpawnSkid();
        }

        // fade and recycle
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var d = active[i];
            float t = (Time.time - d.spawnTime) / Mathf.Max(0.0001f, skidLifetime);
            float alpha = Mathf.Clamp01(1f - t);

            var mr = d.go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mpb.Clear();
                Color baseColor = Color.white;
                if (mr.sharedMaterial != null && mr.sharedMaterial.HasProperty("_Color"))
                    baseColor = mr.sharedMaterial.GetColor("_Color");
                baseColor.a = alpha;
                mpb.SetColor("_Color", baseColor);
                mr.SetPropertyBlock(mpb);
            }

            if (t >= 1f)
            {
                d.go.SetActive(false);
                // detach so it won't be destroyed with chunk
                d.go.transform.SetParent(transform, true);
                d.parentChunk = null;
                pool.Enqueue(d);
                active.RemoveAt(i);
            }
        }
    }

    void TrySpawnSkid()
    {
        if (player == null) return;

        Vector3 origin = player.position + Vector3.up * raycastHeight;
        if (debugRay) Debug.DrawRay(origin, Vector3.down * raycastDistance, Color.cyan, 0.05f);

        RaycastHit hit;
        if (Physics.Raycast(origin, Vector3.down, out hit, raycastDistance, terrainLayer))
        {
            SpawnDecalAt(hit);
        }
    }

    void SpawnDecalAt(RaycastHit hit)
    {
        if (pool.Count == 0) return;

        var d = pool.Dequeue();
        var go = d.go;
        go.SetActive(true);
        d.spawnTime = Time.time;

        // position slightly above surface to avoid z-fighting
        go.transform.position = hit.point + hit.normal * 0.01f;

        // orient decal to surface tangent (forward along player's forward projected on plane)
        Vector3 forwardTangent = Vector3.ProjectOnPlane(player.forward, hit.normal).normalized;
        if (forwardTangent.sqrMagnitude < 0.001f)
            forwardTangent = Vector3.ProjectOnPlane(player.right, hit.normal).normalized;
        go.transform.rotation = Quaternion.LookRotation(forwardTangent, hit.normal);

        // scale (use skidSize as diameter)
        go.transform.localScale = new Vector3(skidSize, 1f, skidSize);

        // parent to chunk so it moves with terrain
        Transform chunkParent = hit.collider.transform;
        d.parentChunk = chunkParent;
        go.transform.SetParent(chunkParent, true);

        // set initial alpha via property block
        var mr = go.GetComponent<MeshRenderer>();
        mpb.Clear();
        Color c = Color.white;
        if (mr.sharedMaterial != null && mr.sharedMaterial.HasProperty("_Color"))
            c = mr.sharedMaterial.GetColor("_Color");
        c.a = 1f;
        mpb.SetColor("_Color", c);
        mr.SetPropertyBlock(mpb);

        active.Add(d);
    }

    GameObject CreateDecalObject()
    {
        GameObject go = new GameObject("SkidDecal");
        MeshFilter mf = go.AddComponent<MeshFilter>();
        MeshRenderer mr = go.AddComponent<MeshRenderer>();

        // create a simple quad mesh (XZ plane)
        Mesh m = new Mesh();
        m.vertices = new Vector3[] {
            new Vector3(-0.5f, 0f, -0.5f),
            new Vector3(0.5f, 0f, -0.5f),
            new Vector3(-0.5f, 0f, 0.5f),
            new Vector3(0.5f, 0f, 0.5f)
        };
        m.uv = new Vector2[] {
            new Vector2(0,0),
            new Vector2(1,0),
            new Vector2(0,1),
            new Vector2(1,1)
        };
        m.triangles = new int[] { 0,2,1, 1,2,3 };
        m.RecalculateNormals();
        mf.mesh = m;

        // assign material instance (if available)
        if (instanceMaterial != null)
            mr.sharedMaterial = instanceMaterial;
        else if (skidMaterial != null)
            mr.sharedMaterial = skidMaterial;

        // set layer to manager's layer so it doesn't block other raycasts if desired
        go.layer = gameObject.layer;

        return go;
    }

    /// <summary>
    /// Set skid material at runtime (creates instance internally).
    /// </summary>
    public void SetSkidMaterial(Material mat)
    {
        if (mat == null) return;
        skidMaterial = mat;
        instanceMaterial = new Material(mat);
        if (skidTexture != null)
            instanceMaterial.mainTexture = skidTexture;

        // update pooled and active objects
        foreach (var d in pool)
        {
            var mr = d.go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = instanceMaterial;
        }
        foreach (var d in active)
        {
            var mr = d.go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = instanceMaterial;
        }
    }

    /// <summary>
    /// Optionally set the skid texture (assigns to instance material).
    /// </summary>
    public void SetSkidTexture(Texture2D tex)
    {
        if (tex == null) return;
        skidTexture = tex;
        if (instanceMaterial == null && skidMaterial != null)
            instanceMaterial = new Material(skidMaterial);
        if (instanceMaterial != null)
            instanceMaterial.mainTexture = tex;
    }

    /// <summary>
    /// Detach decals that are parented to the given chunk transform so they won't be destroyed with the chunk.
    /// Call this from your chunk manager before destroying a chunk.
    /// </summary>
    public void DetachDecalsFromChunk(Transform chunk)
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var d = active[i];
            if (d.parentChunk == chunk)
            {
                d.go.transform.SetParent(transform, true);
                d.parentChunk = null;
            }
        }
    }
}
