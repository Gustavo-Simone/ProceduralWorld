using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages deterministic pooled prop spawning across streamed infinite terrain chunks
/// using analytical height/normal sampling, slope filtering, and clean SetActive pooling.
/// </summary>
public class ObjectsManager : MonoBehaviour
{
    [Header("Spawnable Prop Definitions")]
    public List<ObjectInfo> objects = new List<ObjectInfo>();

    [Header("Pool Container")]
    [SerializeField] private Transform objectsParent;

    private readonly List<Queue<GameObject>> objectPools = new List<Queue<GameObject>>();
    private bool poolsInitialized;

    /// <summary>
    /// Explicitly initializes pools for the active grid size (called by TerrainGenerator before spawning chunks).
    /// </summary>
    public void InitializePools(int totalChunkCount)
    {
        if (poolsInitialized)
        {
            return;
        }

        if (objectsParent == null)
        {
            Transform existing = transform.Find("PooledTerrainObjects");
            if (existing != null)
            {
                objectsParent = existing;
            }
            else
            {
                GameObject holder = new GameObject("PooledTerrainObjects");
                holder.transform.SetParent(transform, false);
                objectsParent = holder.transform;
            }
        }

        objectPools.Clear();

        for (int i = 0; i < objects.Count; i++)
        {
            Queue<GameObject> pool = new Queue<GameObject>();
            objectPools.Add(pool);

            ObjectInfo info = objects[i];
            if (info == null || info.prefab == null)
            {
                continue;
            }

            int count = info.GetPoolSize(totalChunkCount);
            for (int j = 0; j < count; j++)
            {
                GameObject instance = Instantiate(info.prefab, objectsParent);
                instance.SetActive(false);
                pool.Enqueue(instance);
            }
        }

        poolsInitialized = true;
    }

    /// <summary>
    /// Deterministically populates a chunk using analytical height & slope sampling.
    /// </summary>
    public void PopulateChunk(ChunkManager chunk, InfiniteTerrainConfig config)
    {
        if (chunk == null || config == null || !poolsInitialized)
        {
            return;
        }

        Vector3 min = chunk.ChunkMinLimit;
        Vector3 max = chunk.ChunkMaxLimit;

        for (int i = 0; i < objects.Count; i++)
        {
            ObjectInfo info = objects[i];
            if (info == null || info.prefab == null || i >= objectPools.Count)
            {
                continue;
            }

            int seed = ComputeDeterministicSeed(chunk.ChunkCord.x, chunk.ChunkCord.y, config.worldSeed, i);
            System.Random rng = new System.Random(seed);

            if (!info.ChunkShouldHaveObject(rng))
            {
                continue;
            }

            int quantity = info.QuantityToHaveInChunk(rng);
            if (quantity <= 0)
            {
                continue;
            }

            if (!chunk.spawnedObjectsByType.TryGetValue(i, out List<GameObject> spawnedList))
            {
                spawnedList = new List<GameObject>(quantity);
                chunk.spawnedObjectsByType[i] = spawnedList;
            }

            const float edgeMargin = 4f;
            for (int j = 0; j < quantity; j++)
            {
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    float rx = Mathf.Lerp(min.x + edgeMargin, max.x - edgeMargin, (float)rng.NextDouble());
                    float rz = Mathf.Lerp(min.z + edgeMargin, max.z - edgeMargin, (float)rng.NextDouble());

                    if (info.clearSpawnRadius > 0f && (rx * rx + rz * rz) < (info.clearSpawnRadius * info.clearSpawnRadius))
                    {
                        continue;
                    }

                    Vector3 normal = HeightGenerator.SampleWorldNormal(config, rx, rz);
                    float slope = Vector3.Angle(Vector3.up, normal);
                    if (slope > info.maxSlopeAngle)
                    {
                        continue;
                    }

                    float ry = HeightGenerator.SampleWorldHeight(config, rx, rz) + info.yOffset;

                    GameObject obj = RentFromPool(i, info);
                    obj.transform.position = new Vector3(rx, ry, rz);
                    obj.transform.rotation = info.GetObjectRotationVariation(rng, normal);
                    obj.transform.localScale = info.GetObjectScaleVariation(rng);
                    obj.SetActive(true);

                    spawnedList.Add(obj);
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Returns all props spawned on a chunk cleanly back to their object pools.
    /// </summary>
    public void UnpopulateChunk(ChunkManager chunk)
    {
        if (chunk == null)
        {
            return;
        }

        foreach (KeyValuePair<int, List<GameObject>> kvp in chunk.spawnedObjectsByType)
        {
            int typeIndex = kvp.Key;
            List<GameObject> list = kvp.Value;

            for (int i = 0; i < list.Count; i++)
            {
                GameObject obj = list[i];
                if (obj == null) continue;

                obj.SetActive(false);
                if (typeIndex >= 0 && typeIndex < objectPools.Count)
                {
                    objectPools[typeIndex].Enqueue(obj);
                }
            }

            list.Clear();
        }
    }

    private GameObject RentFromPool(int typeIndex, ObjectInfo info)
    {
        Queue<GameObject> pool = objectPools[typeIndex];
        if (pool.Count > 0)
        {
            GameObject pooled = pool.Dequeue();
            if (pooled != null)
            {
                return pooled;
            }
        }

        return Instantiate(info.prefab, objectsParent);
    }

    private static int ComputeDeterministicSeed(int cx, int cz, int worldSeed, int typeIndex)
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + cx * 73856093;
            hash = hash * 31 + cz * 19349663;
            hash = hash * 31 + worldSeed * 83492791;
            hash = hash * 31 + typeIndex * 297121507;
            return hash;
        }
    }
}
