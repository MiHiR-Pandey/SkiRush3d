using UnityEngine;
using System.Collections.Generic;

[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
[RequireComponent(typeof(MeshCollider))]
public class SnowChunk : MonoBehaviour
{
    [Header("Grid")]
    public int width = 50;
    public int length = 50;
    public int chunkIndex = 0;

    [Header("Base Terrain")]
    public float height = 10f;
    public float noiseScale = 0.05f;
    public float downhillFactor = 0.08f;

    [Header("Side Boundaries")]
    public float sideSlopeWidth = 8f;
    public float sideMaxExtraHeight = 30f;
    [Range(0.1f, 4f)] public float sideFalloffPower = 1.6f;
    [Range(0f, 1f)] public float sideNoiseBlend = 0.6f;

    [Header("Ramp Settings")]
    [Range(0f, 1f)] public float rampChance = 0.25f;
    public int maxRampsPerChunk = 2;
    public int rampMargin = 6;
    public float rampAmplitude = 22f;
    public int rampLength = 36;
    public int rampHalfWidth = 14;
    [Range(0.5f, 4f)] public float rampCurvePower = 1.8f;
    [Range(0f, 1f)] public float rampBlend = 0.98f;
    [Range(0f, 1f)] public float rampVariation = 0.25f;

    // mesh data
    private Mesh mesh;
    private Vector3[] vertices;
    private Vector2[] uvs;

    // components
    private MeshFilter mf;
    private MeshCollider mc;
    private MeshRenderer mr;

    void Awake()
    {
        mf = GetComponent<MeshFilter>();
        mc = GetComponent<MeshCollider>();
        mr = GetComponent<MeshRenderer>();
    }

    void OnDestroy()
    {
        if (mesh != null)
        {
            Destroy(mesh);
            mesh = null;
        }
    }

    // ---------- Terrain generation (unchanged logic) ----------
    public void Generate()
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = $"SnowChunk_{chunkIndex}" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        }
        else
        {
            mesh.Clear();
        }

        int vertsX = width + 1;
        int vertsZ = length + 1;
        int vertCount = vertsX * vertsZ;

        vertices = new Vector3[vertCount];
        uvs = new Vector2[vertCount];

        System.Random rng = new System.Random(chunkIndex * 73856093 ^ width * 19349663);

        int rampsToMake = 0;
        if (rng.NextDouble() < rampChance && maxRampsPerChunk > 0)
            rampsToMake = rng.Next(1, maxRampsPerChunk + 1);

        List<RampDesc> ramps = new List<RampDesc>(rampsToMake);
        for (int r = 0; r < rampsToMake; r++)
        {
            int safeZMin = Mathf.Clamp(rampMargin, 0, length - rampMargin - Mathf.Max(1, rampLength));
            int safeZMax = Mathf.Clamp(length - rampMargin - rampLength, safeZMin, length - rampMargin - rampLength);
            int startZ = (safeZMax >= safeZMin) ? rng.Next(safeZMin, safeZMax + 1) : Mathf.Clamp(length / 4, rampMargin, length - rampMargin - rampLength);

            int safeXMin = Mathf.Clamp(rampMargin + rampHalfWidth, 0, width - rampMargin - rampHalfWidth);
            int safeXMax = Mathf.Clamp(width - rampMargin - rampHalfWidth, safeXMin, width - rampMargin - rampHalfWidth);
            int centerX = (safeXMax >= safeXMin) ? rng.Next(safeXMin, safeXMax + 1) : Mathf.Clamp(width / 2, rampMargin + rampHalfWidth, width - rampMargin - rampHalfWidth);

            float amp = rampAmplitude * (1f + ((float)rng.NextDouble() * 2f - 1f) * rampVariation);
            int len = Mathf.Clamp(Mathf.RoundToInt(rampLength * (0.9f + (float)rng.NextDouble() * 0.4f)), 4, length - rampMargin);
            int halfW = Mathf.Clamp(Mathf.RoundToInt(rampHalfWidth * (0.8f + (float)rng.NextDouble() * 0.6f)), 2, width / 2 - rampMargin);

            ramps.Add(new RampDesc { startZ = startZ, length = len, centerX = centerX, halfWidth = halfW, amplitude = amp });
        }

        int vi = 0;
        for (int z = 0; z <= length; z++)
        {
            for (int x = 0; x <= width; x++)
            {
                float worldX = x;
                float worldZ = z + (chunkIndex * length);

                float baseY = Mathf.PerlinNoise(worldX * noiseScale, worldZ * noiseScale) * height;
                baseY -= worldZ * downhillFactor;

                float distLeft = Mathf.Min(x, width - x);
                float sideBoost = 0f;
                if (distLeft <= sideSlopeWidth)
                {
                    float t = Mathf.Clamp01(distLeft / Mathf.Max(0.0001f, sideSlopeWidth));
                    float fall = Mathf.Pow(t, sideFalloffPower);
                    float boost = Mathf.Lerp(sideMaxExtraHeight, 0f, fall);
                    float noiseMod = Mathf.PerlinNoise((worldX + 1000f) * noiseScale * 0.5f, (worldZ + 1000f) * noiseScale * 0.5f);
                    sideBoost = Mathf.Lerp(boost, boost * noiseMod, sideNoiseBlend);
                }

                float y = baseY + sideBoost;

                for (int ri = 0; ri < ramps.Count; ri++)
                {
                    var rd = ramps[ri];
                    int rampEndZ = rd.startZ + rd.length;
                    int rampLeftX = rd.centerX - rd.halfWidth;
                    int rampRightX = rd.centerX + rd.halfWidth;

                    if (z >= rd.startZ && z <= rampEndZ && x >= rampLeftX && x <= rampRightX)
                    {
                        float localZ = (z - rd.startZ) / (float)Mathf.Max(1, rd.length);
                        float smooth = Mathf.SmoothStep(0f, 1f, localZ);
                        float curve = Mathf.Pow(smooth, rampCurvePower);
                        float dx = x - rd.centerX;
                        float sigma = rd.halfWidth * 0.5f + 0.0001f;
                        float lateral = Mathf.Exp(-(dx * dx) / (2f * sigma * sigma));
                        float rampY = curve * rd.amplitude * lateral;
                        float blendIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(localZ / 0.12f));
                        float blendOut = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((localZ - 0.88f) / 0.12f));
                        float blend = Mathf.Clamp01(blendIn * blendOut * rampBlend);
                        y += rampY * blend;
                    }
                }

                vertices[vi] = new Vector3(x, y, z);
                uvs[vi] = new Vector2((float)x / width, (float)z / length);
                vi++;
            }
        }

        int[] triangles = new int[width * length * 6];
        int triIndex = 0;
        int vert = 0;
        for (int z = 0; z < length; z++)
        {
            for (int x = 0; x < width; x++)
            {
                triangles[triIndex++] = vert;
                triangles[triIndex++] = vert + vertsX;
                triangles[triIndex++] = vert + 1;

                triangles[triIndex++] = vert + 1;
                triangles[triIndex++] = vert + vertsX;
                triangles[triIndex++] = vert + vertsX + 1;

                vert++;
            }
            vert++;
        }

        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.uv = uvs;

        mesh.RecalculateNormals();
        mesh.MarkDynamic();

        mf.sharedMesh = mesh;

        mc.sharedMesh = null;
        mc.sharedMesh = mesh;
    }

    public System.Collections.IEnumerator GenerateAsync(int stepsPerFrame = 200)
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = $"SnowChunk_{chunkIndex}" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        }
        else
        {
            mesh.Clear();
        }

        int vertsX = width + 1;
        int vertsZ = length + 1;
        int vertCount = vertsX * vertsZ;

        vertices = new Vector3[vertCount];
        uvs = new Vector2[vertCount];

        System.Random rng = new System.Random(chunkIndex * 73856093 ^ width * 19349663);

        int rampsToMake = 0;
        if (rng.NextDouble() < rampChance && maxRampsPerChunk > 0)
            rampsToMake = rng.Next(1, maxRampsPerChunk + 1);

        List<RampDesc> ramps = new List<RampDesc>(rampsToMake);
        for (int r = 0; r < rampsToMake; r++)
        {
            int safeZMin = Mathf.Clamp(rampMargin, 0, length - rampMargin - Mathf.Max(1, rampLength));
            int safeZMax = Mathf.Clamp(length - rampMargin - rampLength, safeZMin, length - rampMargin - rampLength);
            int startZ = (safeZMax >= safeZMin) ? rng.Next(safeZMin, safeZMax + 1) : Mathf.Clamp(length / 4, rampMargin, length - rampMargin - rampLength);

            int safeXMin = Mathf.Clamp(rampMargin + rampHalfWidth, 0, width - rampMargin - rampHalfWidth);
            int safeXMax = Mathf.Clamp(width - rampMargin - rampHalfWidth, safeXMin, width - rampMargin - rampHalfWidth);
            int centerX = (safeXMax >= safeXMin) ? rng.Next(safeXMin, safeXMax + 1) : Mathf.Clamp(width / 2, rampMargin + rampHalfWidth, width - rampMargin - rampHalfWidth);

            float amp = rampAmplitude * (1f + ((float)rng.NextDouble() * 2f - 1f) * rampVariation);
            int len = Mathf.Clamp(Mathf.RoundToInt(rampLength * (0.9f + (float)rng.NextDouble() * 0.4f)), 4, length - rampMargin);
            int halfW = Mathf.Clamp(Mathf.RoundToInt(rampHalfWidth * (0.8f + (float)rng.NextDouble() * 0.6f)), 2, width / 2 - rampMargin);

            ramps.Add(new RampDesc { startZ = startZ, length = len, centerX = centerX, halfWidth = halfW, amplitude = amp });
        }

        int vi = 0;
        int counter = 0;
        for (int z = 0; z <= length; z++)
        {
            for (int x = 0; x <= width; x++)
            {
                float worldX = x;
                float worldZ = z + (chunkIndex * length);

                float baseY = Mathf.PerlinNoise(worldX * noiseScale, worldZ * noiseScale) * height;
                baseY -= worldZ * downhillFactor;

                float distLeft = Mathf.Min(x, width - x);
                float sideBoost = 0f;
                if (distLeft <= sideSlopeWidth)
                {
                    float t = Mathf.Clamp01(distLeft / Mathf.Max(0.0001f, sideSlopeWidth));
                    float fall = Mathf.Pow(t, sideFalloffPower);
                    float boost = Mathf.Lerp(sideMaxExtraHeight, 0f, fall);
                    float noiseMod = Mathf.PerlinNoise((worldX + 1000f) * noiseScale * 0.5f, (worldZ + 1000f) * noiseScale * 0.5f);
                    sideBoost = Mathf.Lerp(boost, boost * noiseMod, sideNoiseBlend);
                }

                float y = baseY + sideBoost;

                for (int ri = 0; ri < ramps.Count; ri++)
                {
                    var rd = ramps[ri];
                    int rampEndZ = rd.startZ + rd.length;
                    int rampLeftX = rd.centerX - rd.halfWidth;
                    int rampRightX = rd.centerX + rd.halfWidth;

                    if (z >= rd.startZ && z <= rampEndZ && x >= rampLeftX && x <= rampRightX)
                    {
                        float localZ = (z - rd.startZ) / (float)Mathf.Max(1, rd.length);
                        float smooth = Mathf.SmoothStep(0f, 1f, localZ);
                        float curve = Mathf.Pow(smooth, rampCurvePower);
                        float dx = x - rd.centerX;
                        float sigma = rd.halfWidth * 0.5f + 0.0001f;
                        float lateral = Mathf.Exp(-(dx * dx) / (2f * sigma * sigma));
                        float rampY = curve * rd.amplitude * lateral;
                        float blendIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(localZ / 0.12f));
                        float blendOut = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((localZ - 0.88f) / 0.12f));
                        float blend = Mathf.Clamp01(blendIn * blendOut * rampBlend);
                        y += rampY * blend;
                    }
                }

                vertices[vi] = new Vector3(x, y, z);
                uvs[vi] = new Vector2((float)x / width, (float)z / length);
                vi++;

                counter++;
                if (counter >= stepsPerFrame)
                {
                    counter = 0;
                    yield return null;
                }
            }
        }

        int[] triangles = new int[width * length * 6];
        int triIndex = 0;
        int vert = 0;
        counter = 0;
        for (int z = 0; z < length; z++)
        {
            for (int x = 0; x < width; x++)
            {
                triangles[triIndex++] = vert;
                triangles[triIndex++] = vert + vertsX;
                triangles[triIndex++] = vert + 1;

                triangles[triIndex++] = vert + 1;
                triangles[triIndex++] = vert + vertsX;
                triangles[triIndex++] = vert + vertsX + 1;

                vert++;
                counter++;
                if (counter >= stepsPerFrame)
                {
                    counter = 0;
                    yield return null;
                }
            }
            vert++;
        }

        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.uv = uvs;

        mesh.RecalculateNormals();
        mesh.MarkDynamic();

        mf.sharedMesh = mesh;

        mc.sharedMesh = null;
        mc.sharedMesh = mesh;

        yield break;
    }

    private struct RampDesc
    {
        public int startZ;
        public int length;
        public int centerX;
        public int halfWidth;
        public float amplitude;
    }
}
