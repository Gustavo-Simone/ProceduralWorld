using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Owns a single streamed Unity Terrain tile, its world grid coordinates, bounds,
/// and the pooled props currently placed on it.
/// </summary>
[RequireComponent(typeof(Terrain))]
[RequireComponent(typeof(TerrainCollider))]
[RequireComponent(typeof(HeightGenerator))]
public class ChunkManager : MonoBehaviour
{
    public Vector2Int ChunkCord => chunkCord;

    public Vector3 ChunkMinLimit => new Vector3(chunkCord.x * currentChunkSize, 0f, chunkCord.y * currentChunkSize);
    public Vector3 ChunkMaxLimit => new Vector3((chunkCord.x + 1) * currentChunkSize, 0f, (chunkCord.y + 1) * currentChunkSize);

    public Terrain TerrainComponent
    {
        get
        {
            if (cachedTerrain == null) cachedTerrain = GetComponent<Terrain>();
            return cachedTerrain;
        }
    }

    public HeightGenerator HeightGen
    {
        get
        {
            if (cachedHeightGen == null) cachedHeightGen = GetComponent<HeightGenerator>();
            return cachedHeightGen;
        }
    }

    /// <summary>
    /// Spawned pooled props currently placed on this chunk, grouped by ObjectInfo index.
    /// </summary>
    public readonly Dictionary<int, List<GameObject>> spawnedObjectsByType = new Dictionary<int, List<GameObject>>();

    private Vector2Int chunkCord;
    private int currentChunkSize = 120;
    private Terrain cachedTerrain;
    private HeightGenerator cachedHeightGen;

    public void SetChunkCoordinate(Vector2Int cord, int chunkSize)
    {
        chunkCord = cord;
        currentChunkSize = Mathf.Max(1, chunkSize);
        transform.position = new Vector3(cord.x * currentChunkSize, 0f, cord.y * currentChunkSize);
        gameObject.name = $"TerrainChunk_{cord.x}_{cord.y}";
    }
}
