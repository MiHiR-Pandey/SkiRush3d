// ProceduralSkiTerrainManager_Fixed.cs
// Paste into Assets/Scripts/ and attach to an empty GameObject.
// Procedural straight-line chunk generator with two-way stitching and optional edge blending.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public class ProceduralSkiTerrainManager_Fixed : MonoBehaviour
{
    [Header("References")]
    public Transform player;
    public Material snowMaterial;
    public Material wallMaterial;
    public LayerMask terrainLayer;

    [Header("Chunking")]
    public int chunkSizeVerts = 65; // recommended odd (e.g., 65)
    public float vertexSpacing = 1f;
    public int viewDistanceChunks = 6; // how many chunks ahead to generate in the strip
    public int maxConcurrentTasks = 2;
    public bool GenerateFromPlayerStart = true; // start strip at player's chunk if true, else at world origin (0,0)

    [Header("Noise")]
    public int seed = 1337;
    public float baseScale = 300f;
    public int octaves = 5;
    public float persistence = 0.45f;
    public float lacunarity = 2f;
    public float maxHeight = 160f;
    public float ridgeAmplitude = 22f;

    [Header("Walls / Collider")]
    public bool createSideWalls = true;
    public float wallHeight = 6f;
    public float wallThickness = 0.5f;
    [Range(1, 8)] public int colliderDecimation = 2;

    [Header("LOD")]
    public float[] lodDistances = new float[] { 50f, 120f, 300f };
    public int[] lodMultipliers = new int[] { 1, 2, 4 };

    [Header("Stitching / Blending")]
    [Range(0, 4)] public int blendRows = 1; // number of rows to blend across edges (0 = no blend)
    [Range(0f, 1f)] public float blendWeight = 0.5f; // how strongly to blend (0 = keep new, 1 = keep neighbor)

    [Header("Debug/Test")]
    public bool singleChunkTest = false;
    public Vector2Int testChunkCoord = Vector2Int.zero;
    public bool drawGizmos = true;

    // internals
    Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
    Queue<Func<Task>> taskQueue = new Queue<Func<Task>>();
    int runningTasks = 0;

    // procedural strip state
    Vector2Int stripStartCoord = Vector2Int.zero;

    // computed once
    float chunkWorldSize => (chunkSizeVerts - 1) * vertexSpacing;

    void Awake()
    {
        chunkSizeVerts = Mathf.Max(3, chunkSizeVerts);
        vertexSpacing = Mathf.Max(0.0001f, vertexSpacing);
    }

    void Start()
    {
        if (player == null && !singleChunkTest) Debug.LogWarning("[PSM-FIX] Player not assigned; enable singleChunkTest to test.");
        if (snowMaterial == null) Debug.LogWarning("[PSM-FIX] snowMaterial not assigned; meshes may be invisible.");
        UnityMainThreadDispatcher.Instance(); // ensure dispatcher exists

        // initialize strip start
        if (GenerateFromPlayerStart && player != null)
        {
            int cx = Mathf.FloorToInt(player.position.x / chunkWorldSize);
            int cz = Mathf.FloorToInt(player.position.z / chunkWorldSize);
            stripStartCoord = new Vector2Int(cx, cz);
        }
        else
        {
            stripStartCoord = Vector2Int.zero;
        }

        StartCoroutine(MainLoop());
    }

    IEnumerator MainLoop()
    {
        while (true)
        {
            if (singleChunkTest)
            {
                if (!chunks.ContainsKey(testChunkCoord)) EnqueueChunkGeneration(testChunkCoord);
                yield break;
            }

            // compute base chunk index along Z based on player position so strip always follows forward direction
            int baseChunkZ;
            int baseChunkX;
            if (player != null)
            {
                baseChunkX = Mathf.FloorToInt(player.position.x / chunkWorldSize);
                baseChunkZ = Mathf.FloorToInt(player.position.z / chunkWorldSize);
            }
            else
            {
                baseChunkX = stripStartCoord.x;
                baseChunkZ = stripStartCoord.y;
            }

            // keep X fixed to stripStartCoord.x if GenerateFromPlayerStart is false
            if (!GenerateFromPlayerStart)
                baseChunkX = stripStartCoord.x;

            // Enqueue a contiguous window of chunks along +Z starting at baseChunkZ
            for (int i = 0; i < viewDistanceChunks; i++)
            {
                Vector2Int coord = new Vector2Int(baseChunkX, baseChunkZ + i);
                if (!chunks.ContainsKey(coord) && !IsChunkEnqueued(coord))
                {
                    EnqueueChunkGeneration(coord);
                }
            }

            // Process queued tasks up to concurrency limit
            while (runningTasks < maxConcurrentTasks && taskQueue.Count > 0)
            {
                var job = taskQueue.Dequeue();
                _ = RunTask(job);
            }

            // cleanup distant chunks (keep only a window around the strip)
            CleanupFarChunks(baseChunkX, baseChunkZ);

            yield return new WaitForSeconds(0.18f);
        }
    }

    // helper to check if a coord is already queued (avoid duplicates)
    bool IsChunkEnqueued(Vector2Int coord)
    {
        foreach (var q in taskQueue)
        {
            // we can't inspect the inner closure easily; keep a simple guard by checking existing dictionary only
        }
        // fallback: rely on chunks dictionary only
        return false;
    }

    void CleanupFarChunks(int baseX, int baseZ)
    {
        // keep a window from baseZ - 2 to baseZ + viewDistanceChunks + 2
        int minZ = baseZ - 2;
        int maxZ = baseZ + viewDistanceChunks + 2;
        List<Vector2Int> remove = new List<Vector2Int>();
        foreach (var kv in chunks)
        {
            int cz = kv.Key.y;
            if (kv.Key.x != baseX || cz < minZ || cz > maxZ)
            {
                if (kv.Value.container != null) Destroy(kv.Value.container);
                if (kv.Value.wall != null) Destroy(kv.Value.wall);
                remove.Add(kv.Key);
            }
        }
        foreach (var r in remove) chunks.Remove(r);
    }

    void EnqueueChunkGeneration(Vector2Int coord)
    {
        // simple duplicate guard
        if (chunks.ContainsKey(coord)) return;
        taskQueue.Enqueue(() => GenerateChunkAsync(coord));
    }

    async Task RunTask(Func<Task> job)
    {
        runningTasks++;
        try { await job(); }
        catch (Exception ex) { Debug.LogError("[PSM-FIX] Task error: " + ex); }
        runningTasks--;
    }

    async Task GenerateChunkAsync(Vector2Int coord)
    {
        // compute origin and LOD on main thread values
        // IMPORTANT: use chunkWorldSize so physical chunk size is constant regardless of LOD step
        Vector3 origin = new Vector3(coord.x * chunkWorldSize, 0f, coord.y * chunkWorldSize);

        float dist = 0f;
        if (player != null)
        {
            Vector3 center = origin + new Vector3(chunkWorldSize * 0.5f, 0f, chunkWorldSize * 0.5f);
            dist = Vector3.Distance(new Vector3(player.position.x, 0, player.position.z), center);
        }

        int lodMult = 1;
        for (int i = 0; i < lodDistances.Length; i++)
            if (dist > lodDistances[i]) lodMult = lodMultipliers[Mathf.Min(i + 1, lodMultipliers.Length - 1)];
        lodMult = Mathf.Max(1, lodMult);

        // Adjust step so it divides (chunkSizeVerts - 1) to guarantee aligned borders between chunks
        int step = AdjustStepToGrid(lodMult, chunkSizeVerts - 1);

        int vertsPerSide = Mathf.Max(2, (chunkSizeVerts - 1) / step + 1);

        // defensive: ensure vertsPerSide not degenerate
        if (vertsPerSide < 2)
        {
            Debug.LogWarning($"[PSM-FIX] vertsPerSide degenerate for chunk {coord}. Forcing to 2.");
            vertsPerSide = 2;
            step = Mathf.Max(1, (chunkSizeVerts - 1) / (vertsPerSide - 1));
        }

        // background sampling (no Unity API)
        float[,] heights = await Task.Run(() => SampleHeights(coord, vertsPerSide, step, origin));

        // build mesh on main thread
        await UnityMainThreadDispatcher.Instance().EnqueueAsync(() =>
        {
            BuildChunkMesh_Safe(coord, origin, heights, vertsPerSide, step);
        });
    }

    int AdjustStepToGrid(int desiredStep, int gridSize)
    {
        desiredStep = Mathf.Max(1, desiredStep);
        if (gridSize <= 0) return desiredStep;
        for (int s = desiredStep; s >= 1; s--)
        {
            if (gridSize % s == 0) return s;
        }
        return 1;
    }

    float[,] SampleHeights(Vector2Int coord, int vertsPerSide, int step, Vector3 origin)
    {
        float[,] heights = new float[vertsPerSide, vertsPerSide];
        int chunkSeed = seed ^ (coord.x * 73856093) ^ (coord.y * 19349663);
        for (int z = 0; z < vertsPerSide; z++)
        {
            for (int x = 0; x < vertsPerSide; x++)
            {
                // world positions sampled using origin + index * vertexSpacing * step
                float worldX = origin.x + x * vertexSpacing * step;
                float worldZ = origin.z + z * vertexSpacing * step;
                float baseH = FractalPerlin(worldX / baseScale, worldZ / baseScale, octaves, persistence, lacunarity, chunkSeed) * maxHeight;
                float ridged = RidgedNoise(worldX / (baseScale * 0.5f), worldZ / (baseScale * 0.5f), chunkSeed) * ridgeAmplitude;
                heights[x, z] = baseH + ridged;
            }
        }
        return heights;
    }

    // Build mesh with defensive checks and two-way stitching + optional blending
    void BuildChunkMesh_Safe(Vector2Int coord, Vector3 origin, float[,] heights, int vertsPerSide, int step)
    {
        // Create container and ensure identity transform/scale
        GameObject go = new GameObject($"Chunk_{coord.x}_{coord.y}");
        go.transform.parent = transform;
        go.transform.position = origin;
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;

        int layerIndex = LayerMaskToLayerIndex(terrainLayer);
        if (layerIndex >= 0) go.layer = layerIndex;

        // Stitch edges with existing neighbors (read neighbor heights and blend)
        StitchEdgesWithNeighbors(coord, origin, heights, vertsPerSide, step);

        MeshFilter mf = go.AddComponent<MeshFilter>();
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        if (snowMaterial != null) mr.sharedMaterial = snowMaterial;
        MeshCollider mc = go.AddComponent<MeshCollider>();

        // Build vertices (local coordinates)
        int vertCount = vertsPerSide * vertsPerSide;
        Vector3[] verts = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int vi = 0;
        for (int z = 0; z < vertsPerSide; z++)
        {
            for (int x = 0; x < vertsPerSide; x++)
            {
                float localX = x * vertexSpacing * step;
                float localZ = z * vertexSpacing * step;
                float h = heights[x, z];
                verts[vi] = new Vector3(localX, h, localZ); // local to chunk GameObject
                uvs[vi] = new Vector2((float)x / (vertsPerSide - 1), (float)z / (vertsPerSide - 1));
                vi++;
            }
        }

        // Build triangles with consistent winding
        List<int> tris = new List<int>((vertsPerSide - 1) * (vertsPerSide - 1) * 6);
        for (int z = 0; z < vertsPerSide - 1; z++)
        {
            for (int x = 0; x < vertsPerSide - 1; x++)
            {
                int a = z * vertsPerSide + x;
                int b = a + 1;
                int c = a + vertsPerSide;
                int d = c + 1;
                tris.Add(a); tris.Add(d); tris.Add(c);
                tris.Add(a); tris.Add(b); tris.Add(d);
            }
        }

        Mesh mesh = new Mesh();
        mesh.indexFormat = vertCount > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.vertices = verts;
        mesh.triangles = tris.ToArray();
        mesh.uv = uvs;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.MarkDynamic();
        mesh.UploadMeshData(false);

        // Defensive normal check: if normals point downward, flip triangle winding
        Vector3 avgNormal = Vector3.zero;
        var normals = mesh.normals;
        if (normals != null && normals.Length > 0)
        {
            for (int i = 0; i < Mathf.Min(10, normals.Length); i++) avgNormal += normals[i];
            avgNormal /= Mathf.Min(10, normals.Length);
            if (avgNormal.y < 0f)
            {
                Debug.LogWarning("[PSM-FIX] Mesh normals point downward; flipping triangle winding to correct orientation.");
                int[] t = mesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    int tmp = t[i + 0];
                    t[i + 0] = t[i + 1];
                    t[i + 1] = tmp;
                }
                mesh.triangles = t;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                mesh.UploadMeshData(false);
            }
        }

        mf.sharedMesh = mesh;

        // Build and assign collider mesh after mesh is finalized
        Mesh colliderMesh = BuildDecimatedCollider(heights, vertsPerSide, step, colliderDecimation);
        try
        {
            mc.sharedMesh = null;
            mc.sharedMesh = colliderMesh;
            mc.convex = false;
            mc.isTrigger = false;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[PSM-FIX] Collider assign failed: " + ex.Message);
        }

        // Create side walls (local to chunk)
        GameObject wallObj = null;
        if (createSideWalls)
        {
            wallObj = CreateSideWalls(heights, vertsPerSide, step);
            if (wallObj != null)
            {
                wallObj.transform.parent = go.transform;
                wallObj.transform.localPosition = Vector3.zero;
                wallObj.transform.localRotation = Quaternion.identity;
                wallObj.transform.localScale = Vector3.one;
                var wr = wallObj.GetComponent<MeshRenderer>();
                if (wr != null) wr.sharedMaterial = wallMaterial != null ? wallMaterial : snowMaterial;
            }
        }

        // store chunk
        Chunk newChunk = new Chunk
        {
            coord = coord,
            container = go,
            mesh = mesh,
            collider = colliderMesh,
            wall = wallObj,
            heights = heights,
            vertsPerSide = vertsPerSide,
            step = step,
            origin = origin,
            vertexSpacing = vertexSpacing
        };
        chunks[coord] = newChunk;

        // Push this chunk's edges into neighbors and rebuild them so both sides match
        StitchThisIntoNeighborsAndRebuild(coord, newChunk);
    }

    // Stitch edges with neighbors (read neighbor heights and optionally blend)
    void StitchEdgesWithNeighbors(Vector2Int coord, Vector3 origin, float[,] heights, int vertsPerSide, int step)
    {
        // left neighbor (x - 1) -> this chunk's x = 0
        Vector2Int leftCoord = new Vector2Int(coord.x - 1, coord.y);
        if (chunks.TryGetValue(leftCoord, out Chunk left))
        {
            for (int z = 0; z < vertsPerSide; z++)
            {
                float worldX = origin.x + 0 * vertexSpacing * step;
                float worldZ = origin.z + z * vertexSpacing * step;
                float neighborH = SampleNeighborHeightAtWorld(left, worldX, worldZ);
                heights[0, z] = BlendEdge(heights[0, z], neighborH, z, vertsPerSide);
            }
            if (blendRows > 0) BlendRowsFromNeighbor(left, heights, vertsPerSide, step, true);
        }

        // right neighbor (x + 1) -> this chunk's x = vertsPerSide - 1
        Vector2Int rightCoord = new Vector2Int(coord.x + 1, coord.y);
        if (chunks.TryGetValue(rightCoord, out Chunk right))
        {
            for (int z = 0; z < vertsPerSide; z++)
            {
                float worldX = origin.x + (vertsPerSide - 1) * vertexSpacing * step;
                float worldZ = origin.z + z * vertexSpacing * step;
                float neighborH = SampleNeighborHeightAtWorld(right, worldX, worldZ);
                heights[vertsPerSide - 1, z] = BlendEdge(heights[vertsPerSide - 1, z], neighborH, z, vertsPerSide);
            }
            if (blendRows > 0) BlendRowsFromNeighbor(right, heights, vertsPerSide, step, true);
        }

        // down neighbor (y - 1) -> this chunk's z = 0
        Vector2Int downCoord = new Vector2Int(coord.x, coord.y - 1);
        if (chunks.TryGetValue(downCoord, out Chunk down))
        {
            for (int x = 0; x < vertsPerSide; x++)
            {
                float worldX = origin.x + x * vertexSpacing * step;
                float worldZ = origin.z + 0 * vertexSpacing * step;
                float neighborH = SampleNeighborHeightAtWorld(down, worldX, worldZ);
                heights[x, 0] = BlendEdge(heights[x, 0], neighborH, x, vertsPerSide);
            }
            if (blendRows > 0) BlendRowsFromNeighbor(down, heights, vertsPerSide, step, false);
        }

        // up neighbor (y + 1) -> this chunk's z = vertsPerSide - 1
        Vector2Int upCoord = new Vector2Int(coord.x, coord.y + 1);
        if (chunks.TryGetValue(upCoord, out Chunk up))
        {
            for (int x = 0; x < vertsPerSide; x++)
            {
                float worldX = origin.x + x * vertexSpacing * step;
                float worldZ = origin.z + (vertsPerSide - 1) * vertexSpacing * step;
                float neighborH = SampleNeighborHeightAtWorld(up, worldX, worldZ);
                heights[x, vertsPerSide - 1] = BlendEdge(heights[x, vertsPerSide - 1], neighborH, x, vertsPerSide);
            }
            if (blendRows > 0) BlendRowsFromNeighbor(up, heights, vertsPerSide, step, false);
        }
    }

    float BlendEdge(float ownH, float neighborH, int idxAlongEdge, int vertsPerSide)
    {
        if (blendRows <= 0) return neighborH; // prefer neighbor to eliminate seam
        float t = (vertsPerSide <= 1) ? 0f : (float)idxAlongEdge / (vertsPerSide - 1);
        float taper = 1f - Mathf.Abs(0.5f - t) * 2f;
        float w = Mathf.Lerp(1f - blendWeight, blendWeight, taper);
        return Mathf.Lerp(ownH, neighborH, w);
    }

    void BlendRowsFromNeighbor(Chunk neighbor, float[,] heights, int vertsPerSide, int step, bool verticalEdgesAreX)
    {
        int rows = Mathf.Clamp(blendRows, 1, vertsPerSide / 2);
        for (int r = 1; r <= rows; r++)
        {
            float blendFactor = (float)r / (rows + 1);
            if (verticalEdgesAreX)
            {
                for (int z = 0; z < vertsPerSide; z++)
                {
                    // left side
                    float worldX_left = neighbor.origin.x + (neighbor.vertsPerSide - 1) * neighbor.vertexSpacing * neighbor.step;
                    worldX_left += -r * vertexSpacing * step;
                    float worldZ = neighbor.origin.z + z * neighbor.vertexSpacing * neighbor.step;
                    float sampleLeft = SampleNeighborHeightAtWorld(neighbor, worldX_left, worldZ);
                    int xIdx = r - 1;
                    heights[xIdx, z] = Mathf.Lerp(heights[xIdx, z], sampleLeft, blendFactor);

                    // right side
                    float worldX_right = neighbor.origin.x + 0 * neighbor.vertexSpacing * neighbor.step;
                    worldX_right += r * vertexSpacing * step;
                    float sampleRight = SampleNeighborHeightAtWorld(neighbor, worldX_right, worldZ);
                    int xIdxR = vertsPerSide - r;
                    heights[xIdxR, z] = Mathf.Lerp(heights[xIdxR, z], sampleRight, blendFactor);
                }
            }
            else
            {
                for (int x = 0; x < vertsPerSide; x++)
                {
                    float worldZ_down = neighbor.origin.z + (neighbor.vertsPerSide - 1) * neighbor.vertexSpacing * neighbor.step;
                    worldZ_down += -r * vertexSpacing * step;
                    float worldX = neighbor.origin.x + x * neighbor.vertexSpacing * neighbor.step;
                    float sampleDown = SampleNeighborHeightAtWorld(neighbor, worldX, worldZ_down);
                    int zIdx = r - 1;
                    heights[x, zIdx] = Mathf.Lerp(heights[x, zIdx], sampleDown, blendFactor);

                    float worldZ_up = neighbor.origin.z + 0 * neighbor.vertexSpacing * neighbor.step;
                    worldZ_up += r * vertexSpacing * step;
                    float sampleUp = SampleNeighborHeightAtWorld(neighbor, worldX, worldZ_up);
                    int zIdxU = vertsPerSide - r;
                    heights[x, zIdxU] = Mathf.Lerp(heights[x, zIdxU], sampleUp, blendFactor);
                }
            }
        }
    }

    void StitchThisIntoNeighborsAndRebuild(Vector2Int coord, Chunk thisChunk)
    {
        if (thisChunk == null) return;

        int vps = thisChunk.vertsPerSide;
        int step = thisChunk.step;

        // left neighbor (x - 1)
        Vector2Int leftCoord = new Vector2Int(coord.x - 1, coord.y);
        if (chunks.TryGetValue(leftCoord, out Chunk left))
        {
            for (int z = 0; z < vps; z++)
            {
                float worldX = thisChunk.origin.x + 0 * thisChunk.vertexSpacing * step;
                float worldZ = thisChunk.origin.z + z * thisChunk.vertexSpacing * step;
                float sample = SampleNeighborHeightAtWorld(thisChunk, worldX, worldZ);
                MapHeightIntoNeighbor(left, worldX, worldZ, sample);
            }
            RebuildChunkMesh(left);
        }

        // right neighbor (x + 1)
        Vector2Int rightCoord = new Vector2Int(coord.x + 1, coord.y);
        if (chunks.TryGetValue(rightCoord, out Chunk right))
        {
            for (int z = 0; z < vps; z++)
            {
                float worldX = thisChunk.origin.x + (vps - 1) * thisChunk.vertexSpacing * step;
                float worldZ = thisChunk.origin.z + z * thisChunk.vertexSpacing * step;
                float sample = SampleNeighborHeightAtWorld(thisChunk, worldX, worldZ);
                MapHeightIntoNeighbor(right, worldX, worldZ, sample);
            }
            RebuildChunkMesh(right);
        }

        // down neighbor (y - 1)
        Vector2Int downCoord = new Vector2Int(coord.x, coord.y - 1);
        if (chunks.TryGetValue(downCoord, out Chunk down))
        {
            for (int x = 0; x < vps; x++)
            {
                float worldX = thisChunk.origin.x + x * thisChunk.vertexSpacing * step;
                float worldZ = thisChunk.origin.z + 0 * thisChunk.vertexSpacing * step;
                float sample = SampleNeighborHeightAtWorld(thisChunk, worldX, worldZ);
                MapHeightIntoNeighbor(down, worldX, worldZ, sample);
            }
            RebuildChunkMesh(down);
        }

        // up neighbor (y + 1)
        Vector2Int upCoord = new Vector2Int(coord.x, coord.y + 1);
        if (chunks.TryGetValue(upCoord, out Chunk up))
        {
            for (int x = 0; x < vps; x++)
            {
                float worldX = thisChunk.origin.x + x * thisChunk.vertexSpacing * step;
                float worldZ = thisChunk.origin.z + (vps - 1) * thisChunk.vertexSpacing * step;
                float sample = SampleNeighborHeightAtWorld(thisChunk, worldX, worldZ);
                MapHeightIntoNeighbor(up, worldX, worldZ, sample);
            }
            RebuildChunkMesh(up);
        }
    }

    void MapHeightIntoNeighbor(Chunk neighbor, float worldX, float worldZ, float sampleHeight)
    {
        if (neighbor == null || neighbor.heights == null) return;
        float localX = (worldX - neighbor.origin.x) / (neighbor.vertexSpacing * neighbor.step);
        float localZ = (worldZ - neighbor.origin.z) / (neighbor.vertexSpacing * neighbor.step);
        int n = neighbor.vertsPerSide;
        int ix = Mathf.RoundToInt(Mathf.Clamp(localX, 0f, n - 1f));
        int iz = Mathf.RoundToInt(Mathf.Clamp(localZ, 0f, n - 1f));
        neighbor.heights[ix, iz] = sampleHeight;
    }

    float SampleNeighborHeightAtWorld(Chunk neighbor, float worldX, float worldZ)
    {
        if (neighbor == null || neighbor.heights == null) return 0f;
        float localX = (worldX - neighbor.origin.x) / (neighbor.vertexSpacing * neighbor.step);
        float localZ = (worldZ - neighbor.origin.z) / (neighbor.vertexSpacing * neighbor.step);
        int n = neighbor.vertsPerSide;
        float fx = Mathf.Clamp(localX, 0f, n - 1f);
        float fz = Mathf.Clamp(localZ, 0f, n - 1f);
        int x0 = Mathf.FloorToInt(fx);
        int z0 = Mathf.FloorToInt(fz);
        int x1 = Mathf.Min(x0 + 1, n - 1);
        int z1 = Mathf.Min(z0 + 1, n - 1);
        float tx = fx - x0;
        float tz = fz - z0;
        float h00 = neighbor.heights[x0, z0];
        float h10 = neighbor.heights[x1, z0];
        float h01 = neighbor.heights[x0, z1];
        float h11 = neighbor.heights[x1, z1];
        float hx0 = Mathf.Lerp(h00, h10, tx);
        float hx1 = Mathf.Lerp(h01, h11, tx);
        return Mathf.Lerp(hx0, hx1, tz);
    }

    void RebuildChunkMesh(Chunk c)
    {
        if (c == null || c.container == null || c.heights == null) return;

        int vertsPerSide = c.vertsPerSide;
        int step = c.step;
        float[,] heights = c.heights;

        MeshFilter mf = c.container.GetComponent<MeshFilter>();
        MeshCollider mc = c.container.GetComponent<MeshCollider>();

        if (mf == null || mf.sharedMesh == null)
        {
            Debug.LogWarning("[PSM-FIX] RebuildChunkMesh: missing mesh filter or mesh.");
            return;
        }

        Mesh mesh = mf.sharedMesh;
        Vector3[] verts = mesh.vertices;
        if (verts == null || verts.Length != vertsPerSide * vertsPerSide)
        {
            Debug.LogWarning("[PSM-FIX] RebuildChunkMesh: vertex count mismatch; skipping incremental rebuild.");
            return;
        }

        int vi = 0;
        for (int z = 0; z < vertsPerSide; z++)
        {
            for (int x = 0; x < vertsPerSide; x++)
            {
                float localX = x * c.vertexSpacing * step;
                float localZ = z * c.vertexSpacing * step;
                float h = heights[x, z];
                verts[vi] = new Vector3(localX, h, localZ);
                vi++;
            }
        }

        mesh.vertices = verts;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.UploadMeshData(false);

        try
        {
            Mesh newCollider = BuildDecimatedCollider(heights, vertsPerSide, step, colliderDecimation);
            if (mc != null)
            {
                mc.sharedMesh = null;
                mc.sharedMesh = newCollider;
                c.collider = newCollider;
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[PSM-FIX] RebuildChunkMesh collider update failed: " + ex.Message);
        }

        if (c.wall != null) Destroy(c.wall);
        if (createSideWalls)
        {
            GameObject wallObj = CreateSideWalls(heights, vertsPerSide, step);
            if (wallObj != null)
            {
                wallObj.transform.parent = c.container.transform;
                wallObj.transform.localPosition = Vector3.zero;
                wallObj.transform.localRotation = Quaternion.identity;
                wallObj.transform.localScale = Vector3.one;
                var wr = wallObj.GetComponent<MeshRenderer>();
                if (wr != null) wr.sharedMaterial = wallMaterial != null ? wallMaterial : snowMaterial;
                c.wall = wallObj;
            }
        }
    }

    Mesh BuildDecimatedCollider(float[,] heights, int vertsPerSide, int step, int decimation)
    {
        int stepDec = Mathf.Max(1, decimation);
        int vps = (vertsPerSide - 1) / stepDec + 1;
        Vector3[] verts = new Vector3[vps * vps];
        Vector2[] uvs = new Vector2[verts.Length];
        int vi = 0;
        for (int z = 0; z < vertsPerSide; z += stepDec)
        {
            for (int x = 0; x < vertsPerSide; x += stepDec)
            {
                float localX = x * vertexSpacing * step;
                float localZ = z * vertexSpacing * step;
                float h = heights[x, z];
                verts[vi] = new Vector3(localX, h, localZ);
                uvs[vi] = new Vector2((float)x / (vertsPerSide - 1), (float)z / (vertsPerSide - 1));
                vi++;
            }
        }

        List<int> tris = new List<int>();
        int row = (vertsPerSide - 1) / stepDec + 1;
        for (int z = 0; z < row - 1; z++)
        {
            for (int x = 0; x < row - 1; x++)
            {
                int a = z * row + x;
                int b = a + 1;
                int c = a + row;
                int d = c + 1;
                tris.Add(a); tris.Add(d); tris.Add(c);
                tris.Add(a); tris.Add(b); tris.Add(d);
            }
        }

        Mesh m = new Mesh();
        m.indexFormat = verts.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        m.vertices = verts;
        m.triangles = tris.ToArray();
        m.uv = uvs;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // Create simple extruded side walls from the chunk edges (low-poly)
    GameObject CreateSideWalls(float[,] heights, int vertsPerSide, int step)
    {
        // Build a simple mesh that extrudes the left and right edges downward to form walls
        List<Vector3> verts = new List<Vector3>();
        List<int> tris = new List<int>();
        List<Vector2> uvs = new List<Vector2>();

        // left edge
        for (int z = 0; z < vertsPerSide; z++)
        {
            float x = 0f * vertexSpacing * step;
            float zpos = z * vertexSpacing * step;
            float h = heights[0, z];
            verts.Add(new Vector3(x, h, zpos));
            verts.Add(new Vector3(x, h - wallHeight, zpos));
            uvs.Add(new Vector2(0f, (float)z / (vertsPerSide - 1)));
            uvs.Add(new Vector2(1f, (float)z / (vertsPerSide - 1)));
        }
        int baseIndex = 0;
        for (int z = 0; z < vertsPerSide - 1; z++)
        {
            int i0 = baseIndex + z * 2;
            int i1 = i0 + 1;
            int i2 = i0 + 2;
            int i3 = i0 + 3;
            tris.Add(i0); tris.Add(i2); tris.Add(i1);
            tris.Add(i2); tris.Add(i3); tris.Add(i1);
        }

        // right edge
        int rightStart = verts.Count;
        for (int z = 0; z < vertsPerSide; z++)
        {
            float x = (vertsPerSide - 1) * vertexSpacing * step;
            float zpos = z * vertexSpacing * step;
            float h = heights[vertsPerSide - 1, z];
            verts.Add(new Vector3(x, h, zpos));
            verts.Add(new Vector3(x, h - wallHeight, zpos));
            uvs.Add(new Vector2(0f, (float)z / (vertsPerSide - 1)));
            uvs.Add(new Vector2(1f, (float)z / (vertsPerSide - 1)));
        }
        for (int z = 0; z < vertsPerSide - 1; z++)
        {
            int i0 = rightStart + z * 2;
            int i1 = i0 + 1;
            int i2 = i0 + 2;
            int i3 = i0 + 3;
            tris.Add(i0); tris.Add(i2); tris.Add(i1);
            tris.Add(i2); tris.Add(i3); tris.Add(i1);
        }

        Mesh m = new Mesh();
        m.vertices = verts.ToArray();
        m.triangles = tris.ToArray();
        m.uv = uvs.ToArray();
        m.RecalculateNormals();
        m.RecalculateBounds();

        GameObject go = new GameObject("SideWalls");
        var mf = go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mf.sharedMesh = m;
        return go;
    }

    // Simple fractal perlin
    float FractalPerlin(float x, float y, int oct, float pers, float lac, int seedLocal)
    {
        float amp = 1f;
        float freq = 1f;
        float sum = 0f;
        System.Random rng = new System.Random(seedLocal);
        float offsetX = rng.Next(-10000, 10000);
        float offsetY = rng.Next(-10000, 10000);
        for (int i = 0; i < oct; i++)
        {
            sum += amp * Mathf.PerlinNoise((x + offsetX) * freq, (y + offsetY) * freq);
            amp *= pers;
            freq *= lac;
        }
        return sum;
    }

    float RidgedNoise(float x, float y, int seedLocal)
    {
        float n = Mathf.Abs(Mathf.PerlinNoise(x + seedLocal * 0.0001f, y + seedLocal * 0.0001f) * 2f - 1f);
        return 1f - n;
    }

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

    void OnDrawGizmosSelected()
    {
        if (!drawGizmos) return;
        Gizmos.color = Color.cyan;
        foreach (var kv in chunks)
        {
            var c = kv.Value;
            if (c == null || c.container == null) continue;
            Gizmos.DrawWireCube(c.container.transform.position + new Vector3(chunkWorldSize * 0.5f, 0f, chunkWorldSize * 0.5f),
                                new Vector3(chunkWorldSize, 1f, chunkWorldSize));
        }
    }

    // Chunk container
    class Chunk
    {
        public Vector2Int coord;
        public GameObject container;
        public Mesh mesh;
        public Mesh collider;
        public GameObject wall;
        public float[,] heights;
        public int vertsPerSide;
        public int step;
        public Vector3 origin;
        public float vertexSpacing;
    }
}
