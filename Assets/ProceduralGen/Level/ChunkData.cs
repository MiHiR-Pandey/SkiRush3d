using UnityEngine;

[CreateAssetMenu(menuName = "Procedural/ChunkData")]
public class ChunkData : ScriptableObject
{
    public GameObject prefab;          // chunk prefab (exported voxel mesh)
    public Transform entry;            // local entry transform (set in prefab)
    public Transform exit;             // local exit transform (set in prefab)
    public float length = 30f;         // nominal forward length for placement
    public int difficulty = 0;         // optional difficulty tag
}
