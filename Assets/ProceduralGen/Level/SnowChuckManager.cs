using System.Collections.Generic;
using UnityEngine;

public class SnowChunkManager : MonoBehaviour
{
    [Header("References")]
    public Transform player;
    public Material snowMaterial;

    [Header("Chunk Settings")]
    public int chunkLength = 50;
    public int chunkWidth = 50;
    public int visibleChunks = 5;

    [Header("Terrain")]
    public float terrainHeight = 10f;
    public float noiseScale = 0.05f;

    [Header("Decals / Raycast")]
    [Tooltip("Layer mask used by terrain raycasts. Set this to the layer your skid/trail system uses.")]
    public LayerMask terrainLayer;

    private Dictionary<int, GameObject> chunks = new Dictionary<int, GameObject>();
    int lastPlayerChunk = -1;

    void Start()
    {
        UpdateChunks(true);
    }

    void Update()
    {
        int currentChunk = Mathf.FloorToInt(player.position.z / chunkLength);

        if (currentChunk != lastPlayerChunk)
        {
            lastPlayerChunk = currentChunk;
            UpdateChunks(false);
        }
    }

    void OnValidate()
    {
        // nothing skid-related to validate
    }

    void UpdateChunks(bool force)
    {
        int currentChunk = Mathf.FloorToInt(player.position.z / chunkLength);

        int startChunk = currentChunk - 1;
        int endChunk = currentChunk + visibleChunks;

        for (int i = startChunk; i <= endChunk; i++)
        {
            if (!chunks.ContainsKey(i))
            {
                CreateChunk(i);
            }
        }

        List<int> removeList = new List<int>();

        // iterate over a copy to avoid modifying collection while enumerating
        foreach (var kv in new Dictionary<int, GameObject>(chunks))
        {
            if (kv.Key < startChunk || kv.Key > endChunk)
            {
                Destroy(kv.Value);
                removeList.Add(kv.Key);
            }
        }

        foreach (int key in removeList)
        {
            chunks.Remove(key);
        }
    }

    void CreateChunk(int index)
    {
        GameObject chunk = new GameObject("Chunk_" + index);

        chunk.transform.parent = transform;
        chunk.transform.position = new Vector3(0, 0, index * chunkLength);

        // set chunk layer from terrainLayer mask (first layer found)
        int layerIndex = LayerMaskToLayerIndex(terrainLayer);
        if (layerIndex >= 0)
            chunk.layer = layerIndex;

        // Add MeshRenderer (SnowChunk has RequireComponent attributes so MeshFilter/MeshCollider will be added when SnowChunk is attached)
        MeshRenderer renderer = chunk.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = snowMaterial;

        // Add SnowChunk (this will create mesh, meshfilter, meshcollider)
        SnowChunk snowChunk = chunk.AddComponent<SnowChunk>();

        snowChunk.width = chunkWidth;
        snowChunk.length = chunkLength;
        snowChunk.height = terrainHeight;
        snowChunk.noiseScale = noiseScale;
        snowChunk.chunkIndex = index;

        // generate mesh and collider
        snowChunk.Generate();

        // ensure MeshCollider settings are correct for raycasts (non-convex, not trigger)
        MeshCollider mc = chunk.GetComponent<MeshCollider>();
        if (mc != null)
        {
            mc.convex = false;
            mc.isTrigger = false;
        }

        chunks.Add(index, chunk);
    }

    /// <summary>
    /// Cycle to the next skid material in the list at runtime.
    /// (Removed — trail materials should be handled on the player.)
    /// </summary>
    public void CycleSkidMaterial()
    {
        // no-op
    }

    /// <summary>
    /// Returns the first layer index contained in the LayerMask, or -1 if none.
    /// </summary>
    int LayerMaskToLayerIndex(LayerMask mask)
    {
        int m = mask.value;
        for (int i = 0; i < 32; i++)
        {
            if ((m & (1 << i)) != 0)
                return i;
        }
        return -1;
    }
}
