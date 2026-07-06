using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SkidTrail : MonoBehaviour
{
    Mesh mesh;
    List<Vector3> verts = new List<Vector3>();
    List<Vector3> normals = new List<Vector3>();
    List<int> tris = new List<int>();
    List<Vector2> uvs = new List<Vector2>();
    List<float> spawnTimes = new List<float>();

    public Transform ParentChunk { get; set; }
    public bool IsSealed { get; private set; } = false;

    // New property required by manager
    public bool IsExpired => centers.Count == 0;

    public bool IsEmpty => spawnTimes.Count == 0;
    public int UsedSegmentCount => Mathf.Max(0, spawnTimes.Count);

    MaterialPropertyBlock mpbRef;
    Material matRef;
    float width = 0.6f;
    float lifetime = 6f;
    int maxSegments = 200;

    List<Vector3> centers = new List<Vector3>();
    List<Vector3> centerNormals = new List<Vector3>();

    public void SetupMesh(int maxSegmentsPerTrail)
    {
        mesh = new Mesh();
        mesh.name = "SkidTrailMesh";
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        GetComponent<MeshFilter>().mesh = mesh;
        maxSegments = maxSegmentsPerTrail;
    }

    // Keep Initialize signature compatible with manager (manager passes 'this' as owner)
    public void Initialize(object ownerRef, Material mat, MaterialPropertyBlock mpb, Transform parentChunk)
    {
        matRef = mat;
        mpbRef = mpb;
        ParentChunk = parentChunk;
        transform.SetParent(parentChunk, true);
        var mr = GetComponent<MeshRenderer>();
        if (mr != null && matRef != null) mr.sharedMaterial = matRef;
        IsSealed = false;
        centers.Clear();
        centerNormals.Clear();
        verts.Clear();
        normals.Clear();
        tris.Clear();
        uvs.Clear();
        spawnTimes.Clear();
        if (mesh != null) mesh.Clear();
    }

    public void SetMaterial(Material m)
    {
        matRef = m;
        var mr = GetComponent<MeshRenderer>();
        if (mr != null) mr.sharedMaterial = matRef;
    }

    public void AddInitialSample(Vector3 pos, Vector3 normal, float w, float life, int maxSeg)
    {
        width = w;
        lifetime = life;
        maxSegments = maxSeg;
        centers.Add(pos);
        centerNormals.Add(normal);
        spawnTimes.Add(Time.time);
        RebuildMesh();
    }

    public bool AddSample(Vector3 pos, Vector3 normal)
    {
        if (centers.Count >= maxSegments) return false;
        centers.Add(pos);
        centerNormals.Add(normal);
        spawnTimes.Add(Time.time);
        RebuildMesh();
        return true;
    }

    public void Seal() => IsSealed = true;

    public void UpdateTrail(float dt)
    {
        float now = Time.time;
        // remove oldest segments that exceeded lifetime
        while (spawnTimes.Count > 0 && now - spawnTimes[0] > lifetime)
        {
            centers.RemoveAt(0);
            centerNormals.RemoveAt(0);
            spawnTimes.RemoveAt(0);
            RebuildMesh();
        }

        // fade whole trail by property block alpha (simple, cheap)
        if (matRef != null && mpbRef != null)
        {
            float alpha = 1f;
            if (spawnTimes.Count > 0)
            {
                float age = now - spawnTimes[0];
                alpha = Mathf.Clamp01(1f - (age / lifetime));
            }
            mpbRef.Clear();
            Color c = Color.white;
            if (matRef.HasProperty("_Color"))
                c = matRef.GetColor("_Color");
            c.a = alpha;
            mpbRef.SetColor("_Color", c);
            GetComponent<MeshRenderer>().SetPropertyBlock(mpbRef);
        }
    }

    public bool TrimOneSegment()
    {
        if (centers.Count == 0) return false;
        centers.RemoveAt(0);
        centerNormals.RemoveAt(0);
        spawnTimes.RemoveAt(0);
        RebuildMesh();
        return true;
    }

    public void ClearSegmentsCount()
    {
        centers.Clear();
        centerNormals.Clear();
        spawnTimes.Clear();
        if (mesh != null) mesh.Clear();
    }

    void RebuildMesh()
    {
        verts.Clear();
        tris.Clear();
        uvs.Clear();
        normals.Clear();

        if (centers.Count < 2)
        {
            if (mesh != null) mesh.Clear();
            return;
        }

        for (int i = 0; i < centers.Count; i++)
        {
            Vector3 center = centers[i];
            Vector3 normal = centerNormals[i];
            Vector3 forward;
            if (i < centers.Count - 1)
                forward = (centers[i + 1] - center).normalized;
            else
                forward = (center - centers[i - 1]).normalized;

            Vector3 right = Vector3.Cross(normal, forward).normalized;
            Vector3 leftPos = center - right * (width * 0.5f);
            Vector3 rightPos = center + right * (width * 0.5f);

            verts.Add(leftPos);
            verts.Add(rightPos);

            float v = i / (float)Mathf.Max(1, centers.Count - 1);
            uvs.Add(new Vector2(0f, v));
            uvs.Add(new Vector2(1f, v));

            normals.Add(normal);
            normals.Add(normal);
        }

        for (int i = 0; i < centers.Count - 1; i++)
        {
            int baseIdx = i * 2;
            tris.Add(baseIdx + 0);
            tris.Add(baseIdx + 2);
            tris.Add(baseIdx + 1);

            tris.Add(baseIdx + 1);
            tris.Add(baseIdx + 2);
            tris.Add(baseIdx + 3);
        }

        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateNormals();
    }

    public void DetachFromChunk(Transform newParent)
    {
        transform.SetParent(newParent, true);
    }
}
