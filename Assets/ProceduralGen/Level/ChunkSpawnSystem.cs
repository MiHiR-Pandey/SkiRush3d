using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns obstacles and collectibles directly on SnowChunk mesh faces.
/// - Samples random triangles on the chunk mesh and picks a random point on the face (uniform barycentric sampling).
/// - Uses the triangle normal to place and align objects so they sit on the surface (no floating or sinking).
/// - Rejects faces that are too steep (configurable) to avoid ramps and steep edges.
/// - Performs overlap checks and retries to find valid placement.
/// - Keeps track of which chunks have already been populated and exposes a Reset method for editor tweaking.
/// </summary>
[ExecuteAlways]
public class ChunkSpawnSystem : MonoBehaviour
{
    [Header("References")]
    public SnowChunkManager chunkManager;

    [Header("Prefabs")]
    public GameObject[] obstaclePrefabs;
    public GameObject collectiblePrefab;

    [Header("Spawn Counts")]
    public int minObstaclesPerChunk = 3;
    public int maxObstaclesPerChunk = 8;
    public int minCollectiblesPerChunk = 10;
    public int maxCollectiblesPerChunk = 20;

    [Header("Placement")]
    [Tooltip("Vertical offset along the surface normal to avoid z-fighting")]
    public float objectYOffset = 0.12f;

    [Tooltip("Maximum slope (degrees) allowed for spawning. Lower = avoid ramps/steep surfaces.")]
    public float maxSpawnSlopeDeg = 12f;

    [Tooltip("How many attempts to try finding a valid spawn per object")]
    public int maxSpawnAttempts = 20;

    [Tooltip("Radius used for overlap checks when placing objects")]
    public float overlapCheckRadius = 0.5f;

    [Tooltip("Layer mask used for overlap checks (include player/obstacles layers)")]
    public LayerMask overlapMask = ~0;

    [Tooltip("Minimum distance from chunk edges (in world units) to avoid edge artifacts")]
    public float edgeMargin = 0.5f;

    // internal
    HashSet<int> generatedChunks = new HashSet<int>();

    void Update()
    {
        if (chunkManager == null) return;

        // iterate children (chunks) under manager
        foreach (Transform chunkT in chunkManager.transform)
        {
            SnowChunk sc = chunkT.GetComponent<SnowChunk>();
            if (sc == null) continue;

            if (generatedChunks.Contains(sc.chunkIndex)) continue;

            GenerateForChunk(sc);
            generatedChunks.Add(sc.chunkIndex);
        }
    }

    void GenerateForChunk(SnowChunk chunk)
    {
        SpawnObstacles(chunk);
        SpawnCollectibles(chunk);
    }

    void SpawnObstacles(SnowChunk chunk)
    {
        if (obstaclePrefabs == null || obstaclePrefabs.Length == 0) return;

        int count = Random.Range(minObstaclesPerChunk, maxObstaclesPerChunk + 1);
        for (int i = 0; i < count; i++)
        {
            SpawnObstacle(chunk);
        }
    }

    void SpawnCollectibles(SnowChunk chunk)
    {
        if (collectiblePrefab == null) return;

        int count = Random.Range(minCollectiblesPerChunk, maxCollectiblesPerChunk + 1);
        for (int i = 0; i < count; i++)
        {
            SpawnCollectible(chunk);
        }
    }

    void SpawnObstacle(SnowChunk chunk)
    {
        GameObject prefab = obstaclePrefabs[Random.Range(0, obstaclePrefabs.Length)];
        if (prefab == null) return;

        if (TryFindPointOnMesh(chunk, prefab, out Vector3 worldPos, out Vector3 normal))
        {
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            GameObject go = Instantiate(prefab, worldPos + normal * objectYOffset, rot, chunk.transform);
        }
    }

    void SpawnCollectible(SnowChunk chunk)
    {
        if (collectiblePrefab == null) return;

        if (TryFindPointOnMesh(chunk, collectiblePrefab, out Vector3 worldPos, out Vector3 normal))
        {
            Instantiate(collectiblePrefab, worldPos + normal * objectYOffset, Quaternion.identity, chunk.transform);
        }
    }

    /// <summary>
    /// Attempts to find a valid spawn point on the chunk mesh.
    /// Chooses a random triangle, samples a random point on it (uniform), checks slope and overlaps.
    /// Returns world-space position and surface normal (both in world space).
    /// </summary>
    bool TryFindPointOnMesh(SnowChunk chunk, GameObject prefab, out Vector3 outWorldPos, out Vector3 outNormal)
    {
        outWorldPos = Vector3.zero;
        outNormal = Vector3.up;

        MeshFilter mf = chunk.GetComponent<MeshFilter>();
        MeshCollider mc = chunk.GetComponent<MeshCollider>();
        if (mf == null || mf.sharedMesh == null) return false;

        Mesh mesh = mf.sharedMesh;
        int[] tris = mesh.triangles;
        Vector3[] verts = mesh.vertices;
        Vector3[] normals = mesh.normals;

        if (tris == null || tris.Length < 3 || verts == null || verts.Length == 0) return false;

        // compute approximate check radius from prefab bounds
        float checkRadius = overlapCheckRadius;
        Collider prefabCol = prefab.GetComponent<Collider>();
        if (prefabCol != null) checkRadius = Mathf.Max(checkRadius, prefabCol.bounds.extents.magnitude);
        else
        {
            Renderer r = prefab.GetComponentInChildren<Renderer>();
            if (r != null) checkRadius = Mathf.Max(checkRadius, r.bounds.extents.magnitude);
        }

        int triCount = tris.Length / 3;
        if (triCount <= 0) return false;

        // Try multiple times to find a valid triangle/point
        for (int attempt = 0; attempt < maxSpawnAttempts; attempt++)
        {
            // pick a random triangle index
            int tIndex = Random.Range(0, triCount) * 3;
            int i0 = tris[tIndex];
            int i1 = tris[tIndex + 1];
            int i2 = tris[tIndex + 2];

            // local-space vertices
            Vector3 v0 = verts[i0];
            Vector3 v1 = verts[i1];
            Vector3 v2 = verts[i2];

            // compute world-space vertices
            Vector3 w0 = chunk.transform.TransformPoint(v0);
            Vector3 w1 = chunk.transform.TransformPoint(v1);
            Vector3 w2 = chunk.transform.TransformPoint(v2);

            // compute triangle normal (prefer mesh normals if available)
            Vector3 triNormal;
            if (normals != null && normals.Length == verts.Length)
            {
                // average vertex normals and transform
                Vector3 n0 = chunk.transform.TransformDirection(normals[i0]);
                Vector3 n1 = chunk.transform.TransformDirection(normals[i1]);
                Vector3 n2 = chunk.transform.TransformDirection(normals[i2]);
                triNormal = (n0 + n1 + n2).normalized;
                if (triNormal.sqrMagnitude < 0.0001f)
                    triNormal = Vector3.Cross(w1 - w0, w2 - w0).normalized;
            }
            else
            {
                triNormal = Vector3.Cross(w1 - w0, w2 - w0).normalized;
            }

            if (triNormal.sqrMagnitude < 0.000001f) continue;

            // slope check (avoid ramps/steep faces)
            float slopeDeg = Vector3.Angle(triNormal, Vector3.up);
            if (slopeDeg > maxSpawnSlopeDeg) continue;

            // sample a random point on triangle using barycentric coordinates (uniform)
            // method: generate u,v random, if u+v>1 then u=1-u, v=1-v
            float u = Random.value;
            float v = Random.value;
            if (u + v > 1f) { u = 1f - u; v = 1f - v; }
            Vector3 sampleWorld = w0 + (w1 - w0) * u + (w2 - w0) * v;

            // ensure sample is not too close to chunk edges (optional safety)
            Vector3 localSample = chunk.transform.InverseTransformPoint(sampleWorld);
            if (localSample.x < edgeMargin || localSample.x > chunk.width - edgeMargin ||
                localSample.z < edgeMargin || localSample.z > chunk.length - edgeMargin)
            {
                // skip if too close to edges
                continue;
            }

            // final overlap check (avoid placing inside other objects)
            Vector3 checkCenter = sampleWorld + triNormal * objectYOffset;
            Collider[] overlaps = Physics.OverlapSphere(checkCenter, checkRadius, overlapMask);
            bool blocked = false;
            foreach (var c in overlaps)
            {
                if (c == null) continue;
                // ignore chunk's own colliders/children
                if (c.transform.IsChildOf(chunk.transform)) continue;
                if (c.isTrigger) continue;
                blocked = true;
                break;
            }
            if (blocked) continue;

            // If MeshCollider exists and is enabled, do a short raycast from above the sample point to the mesh to ensure the sample is actually on the collider surface (fixes cases where mesh vertices are offset from collider)
            if (mc != null && mc.enabled)
            {
                Vector3 rayOrigin = sampleWorld + Vector3.up * 1.0f;
                if (mc.Raycast(new Ray(rayOrigin, Vector3.down), out RaycastHit hit, 2.0f))
                {
                    // use hit point and normal from collider for final placement
                    outWorldPos = hit.point;
                    outNormal = hit.normal;
                }
                else
                {
                    // fallback to triangle sample
                    outWorldPos = sampleWorld;
                    outNormal = triNormal;
                }
            }
            else
            {
                outWorldPos = sampleWorld;
                outNormal = triNormal;
            }

            return true;
        }

        // if we reach here, no valid spot found
        return false;
    }

    /// <summary>
    /// Clears the generated-chunk record so spawns can be regenerated (useful when tweaking parameters in editor).
    /// </summary>
    public void ResetGeneratedChunks()
    {
        generatedChunks.Clear();
    }

    // Editor gizmos to visualize spawnable area per chunk
    void OnDrawGizmosSelected()
    {
        if (chunkManager == null) return;
        Gizmos.color = Color.cyan;
        foreach (Transform chunkT in chunkManager.transform)
        {
            SnowChunk sc = chunkT.GetComponent<SnowChunk>();
            if (sc == null) continue;
            Vector3 min = chunkT.TransformPoint(new Vector3(edgeMargin, 0f, edgeMargin));
            Vector3 max = chunkT.TransformPoint(new Vector3(sc.width - edgeMargin, 0f, sc.length - edgeMargin));
            Vector3 center = (min + max) * 0.5f;
            Vector3 size = new Vector3(Mathf.Abs(max.x - min.x), 0.1f, Mathf.Abs(max.z - min.z));
            Gizmos.DrawWireCube(center, size);
        }
    }

    

}
