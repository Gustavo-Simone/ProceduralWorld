using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Streams an infinite (2 * gridRadius + 1) x (2 * gridRadius + 1) grid of seamless Unity Terrain
/// chunks around the player, handling diagonal crossings & teleports, stitching Terrain.SetNeighbors,
/// reusing TerrainData with zero leaks, and coordinating deterministic pooled prop spawning.
/// </summary>
public class TerrainGenerator : MonoBehaviour
{
    [Header("Configuration")]
    [Tooltip("ScriptableObject controlling chunk size, grid radius, noise octaves, and TerrainLayers.")]
    public InfiniteTerrainConfig config;

    [Header("Player Tracking")]
    [Tooltip("Player Transform to stream infinite chunks around. Auto-finds PlayerMovement or Camera.main if unassigned.")]
    public Transform playerTransform;

    [Tooltip("Snap the player cleanly onto the generated terrain surface at Start so they never spawn underground.")]
    public bool snapPlayerToTerrainOnStart = true;

    [Header("Runtime Telemetry (Read-Only)")]
    [SerializeField] private Vector2Int playerCurrentChunk;

    private readonly Dictionary<Vector2Int, ChunkManager> activeChunks = new Dictionary<Vector2Int, ChunkManager>();
    private readonly List<ChunkManager> allChunks = new List<ChunkManager>();
    private readonly List<Vector2Int> coordsToRecycle = new List<Vector2Int>();
    private readonly Queue<ChunkManager> recycleQueue = new Queue<ChunkManager>();

    private ObjectsManager objectsManager;
    private Transform chunksContainer;
    private Material sharedUrpTerrainMaterial;
    private TerrainLayer[] runtimeFallbackLayers;
    private bool isInitialized;

    public event Action OnWorldGenerated;
    public event Action OnChunksStreamed;

    public Vector2Int PlayerCurrentChunk => playerCurrentChunk;
    public int ActiveChunkCount => activeChunks.Count;

    private void Start()
    {
        InitializeWorld();
    }

    private void OnValidate()
    {
        if (config == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            if (isInitialized)
            {
                ApplyConfigChanges();
            }
        }
#if UNITY_EDITOR
        else
        {
            UnityEditor.EditorApplication.delayCall -= DelayedEditorApply;
            UnityEditor.EditorApplication.delayCall += DelayedEditorApply;
        }
#endif
    }

#if UNITY_EDITOR
    private void DelayedEditorApply()
    {
        if (this == null || Application.isPlaying)
        {
            return;
        }
        ApplyConfigChanges();
    }
#endif

    /// <summary>
    /// Applies live InfiniteTerrainConfig changes immediately in both Edit Mode and Play Mode.
    /// </summary>
    public void ApplyConfigChanges()
    {
        if (config == null)
        {
            return;
        }

        if (!Application.isPlaying)
        {
            RebuildPreviewInEditor();
            if (snapPlayerToTerrainOnStart && playerTransform != null)
            {
                SnapPlayerToSurface();
            }
            return;
        }

        if (!isInitialized)
        {
            return;
        }

        RefreshAllActiveChunksRuntime();
    }

    /// <summary>
    /// Randomizes the world seed and refreshes all active chunks and pooled objects in-place.
    /// </summary>
    public void RegenerateWithNewSeed(int newSeed)
    {
        if (config == null) return;
        config.worldSeed = newSeed;
        ApplyConfigChanges();
        if (snapPlayerToTerrainOnStart && playerTransform != null)
        {
            SnapPlayerToSurface();
        }
    }

    private void RefreshAllActiveChunksRuntime()
    {
        if (sharedUrpTerrainMaterial == null)
        {
            sharedUrpTerrainMaterial = CreateUrpTerrainMaterial();
        }

        TerrainLayer[] layers = ResolveTerrainLayers();
        int desiredCount = config.TotalChunkCount;

        if (activeChunks.Count != desiredCount)
        {
            foreach (KeyValuePair<Vector2Int, ChunkManager> kvp in activeChunks)
            {
                if (objectsManager != null)
                {
                    objectsManager.UnpopulateChunk(kvp.Value);
                }
            }
            isInitialized = false;
            InitializeWorld();
            return;
        }

        if (playerTransform != null)
        {
            playerCurrentChunk = WorldToChunkCoord(playerTransform.position);
        }

        foreach (KeyValuePair<Vector2Int, ChunkManager> kvp in activeChunks)
        {
            ChunkManager chunk = kvp.Value;
            if (chunk == null) continue;

            if (objectsManager != null)
            {
                objectsManager.UnpopulateChunk(chunk);
            }

            chunk.SetChunkCoordinate(kvp.Key, config.chunkSize);
            chunk.HeightGen.GenerateTerrain(config, layers, sharedUrpTerrainMaterial);

            if (objectsManager != null)
            {
                objectsManager.PopulateChunk(chunk, config);
            }
        }

        UpdateAllTerrainNeighbors();
    }

    private void Update()
    {
        if (!isInitialized || playerTransform == null || config == null)
        {
            return;
        }

        Vector2Int newChunk = WorldToChunkCoord(playerTransform.position);
        if (newChunk != playerCurrentChunk)
        {
            playerCurrentChunk = newChunk;
            StreamChunksAround(playerCurrentChunk);
        }
    }

    /// <summary>
    /// Initializes config, URP terrain material, object pools, and the initial streaming grid.
    /// </summary>
    public void InitializeWorld()
    {
        EnsureConfigAndReferences();
        if (config == null)
        {
            return;
        }

        ClearAllExistingChunks();

        sharedUrpTerrainMaterial = CreateUrpTerrainMaterial();
        TerrainLayer[] layers = ResolveTerrainLayers();

        if (objectsManager != null)
        {
            objectsManager.InitializePools(config.TotalChunkCount);
        }

        playerCurrentChunk = playerTransform != null
            ? WorldToChunkCoord(playerTransform.position)
            : Vector2Int.zero;

        EnsureChunksContainer();

        int r = config.gridRadius;
        for (int dz = -r; dz <= r; dz++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                Vector2Int coord = new Vector2Int(playerCurrentChunk.x + dx, playerCurrentChunk.y + dz);
                ChunkManager chunk = CreateChunkObject(coord);
                chunk.HeightGen.GenerateTerrain(config, layers, sharedUrpTerrainMaterial);

                activeChunks[coord] = chunk;
                allChunks.Add(chunk);

                if (objectsManager != null)
                {
                    objectsManager.PopulateChunk(chunk, config);
                }
            }
        }

        UpdateAllTerrainNeighbors();

        if (snapPlayerToTerrainOnStart && playerTransform != null)
        {
            SnapPlayerToSurface();
        }

        isInitialized = true;
        OnWorldGenerated?.Invoke();
    }

    /// <summary>
    /// Builds a static preview of the initial terrain chunks in Edit Mode.
    /// </summary>
    [ContextMenu("Rebuild Infinite Terrain Preview")]
    public void RebuildPreviewInEditor()
    {
        EnsureConfigAndReferences();
        if (config == null)
        {
            return;
        }

        ClearAllExistingChunks();

        sharedUrpTerrainMaterial = CreateUrpTerrainMaterial();
        TerrainLayer[] layers = ResolveTerrainLayers();
        EnsureChunksContainer();

        Vector2Int center = playerTransform != null
            ? WorldToChunkCoord(playerTransform.position)
            : Vector2Int.zero;

        int previewRadius = Mathf.Min(config.gridRadius, 1);
        for (int dz = -previewRadius; dz <= previewRadius; dz++)
        {
            for (int dx = -previewRadius; dx <= previewRadius; dx++)
            {
                Vector2Int coord = new Vector2Int(center.x + dx, center.y + dz);
                ChunkManager chunk = CreateChunkObject(coord);
                chunk.HeightGen.GenerateTerrain(config, layers, sharedUrpTerrainMaterial);
                activeChunks[coord] = chunk;
                allChunks.Add(chunk);
            }
        }

        UpdateAllTerrainNeighbors();
    }

    private void StreamChunksAround(Vector2Int centerCoord)
    {
        int r = config.gridRadius;
        TerrainLayer[] layers = ResolveTerrainLayers();

        coordsToRecycle.Clear();
        recycleQueue.Clear();

        foreach (KeyValuePair<Vector2Int, ChunkManager> kvp in activeChunks)
        {
            Vector2Int c = kvp.Key;
            if (Mathf.Abs(c.x - centerCoord.x) > r || Mathf.Abs(c.y - centerCoord.y) > r)
            {
                coordsToRecycle.Add(c);
            }
        }

        for (int i = 0; i < coordsToRecycle.Count; i++)
        {
            Vector2Int oldCoord = coordsToRecycle[i];
            ChunkManager chunk = activeChunks[oldCoord];
            activeChunks.Remove(oldCoord);

            if (objectsManager != null)
            {
                objectsManager.UnpopulateChunk(chunk);
            }

            recycleQueue.Enqueue(chunk);
        }

        for (int dz = -r; dz <= r; dz++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                Vector2Int targetCoord = new Vector2Int(centerCoord.x + dx, centerCoord.y + dz);
                if (activeChunks.ContainsKey(targetCoord))
                {
                    continue;
                }

                ChunkManager chunk = recycleQueue.Count > 0
                    ? recycleQueue.Dequeue()
                    : CreateChunkObject(targetCoord);

                chunk.SetChunkCoordinate(targetCoord, config.chunkSize);
                chunk.HeightGen.GenerateTerrain(config, layers, sharedUrpTerrainMaterial);

                activeChunks[targetCoord] = chunk;

                if (objectsManager != null)
                {
                    objectsManager.PopulateChunk(chunk, config);
                }
            }
        }

        UpdateAllTerrainNeighbors();
        OnChunksStreamed?.Invoke();
    }

    private void UpdateAllTerrainNeighbors()
    {
        foreach (KeyValuePair<Vector2Int, ChunkManager> kvp in activeChunks)
        {
            Vector2Int c = kvp.Key;
            ChunkManager chunk = kvp.Value;
            if (chunk == null || chunk.TerrainComponent == null)
            {
                continue;
            }

            Terrain left = activeChunks.TryGetValue(new Vector2Int(c.x - 1, c.y), out ChunkManager l) ? l.TerrainComponent : null;
            Terrain top = activeChunks.TryGetValue(new Vector2Int(c.x, c.y + 1), out ChunkManager t) ? t.TerrainComponent : null;
            Terrain right = activeChunks.TryGetValue(new Vector2Int(c.x + 1, c.y), out ChunkManager r) ? r.TerrainComponent : null;
            Terrain bottom = activeChunks.TryGetValue(new Vector2Int(c.x, c.y - 1), out ChunkManager b) ? b.TerrainComponent : null;

            chunk.TerrainComponent.SetNeighbors(left, top, right, bottom);
        }
    }

    private void SnapPlayerToSurface()
    {
        Vector3 pos = playerTransform.position;
        float groundY = HeightGenerator.SampleWorldHeight(config, pos.x, pos.z);
        float verticalOffset = 1.15f;

        CharacterController cc = playerTransform.GetComponent<CharacterController>();
        if (cc != null)
        {
            verticalOffset = cc.height * 0.5f + 0.2f;
            bool wasEnabled = cc.enabled;
            cc.enabled = false;
            playerTransform.position = new Vector3(pos.x, groundY + verticalOffset, pos.z);
            cc.enabled = wasEnabled;
        }
        else
        {
            playerTransform.position = new Vector3(pos.x, groundY + verticalOffset, pos.z);
        }

        Rigidbody rb = playerTransform.GetComponent<Rigidbody>();
        if (rb != null)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = Vector3.zero;
#else
            rb.velocity = Vector3.zero;
#endif
            rb.angularVelocity = Vector3.zero;
        }
    }

    private Vector2Int WorldToChunkCoord(Vector3 worldPos)
    {
        int size = Mathf.Max(1, config.chunkSize);
        return new Vector2Int(
            Mathf.FloorToInt(worldPos.x / size),
            Mathf.FloorToInt(worldPos.z / size)
        );
    }

    private ChunkManager CreateChunkObject(Vector2Int coord)
    {
        GameObject chunkObj = new GameObject($"TerrainChunk_{coord.x}_{coord.y}");
        int groundLayer = LayerMask.NameToLayer("Ground");
        chunkObj.layer = groundLayer >= 0 ? groundLayer : 0;
        chunkObj.transform.SetParent(chunksContainer, false);

        chunkObj.AddComponent<Terrain>();
        chunkObj.AddComponent<TerrainCollider>();
        ChunkManager manager = chunkObj.AddComponent<ChunkManager>();
        chunkObj.AddComponent<HeightGenerator>();

        manager.SetChunkCoordinate(coord, config.chunkSize);
        return manager;
    }

    private void EnsureChunksContainer()
    {
        if (chunksContainer != null)
        {
            return;
        }

        Transform existing = transform.Find("TerrainChunks");
        if (existing != null)
        {
            chunksContainer = existing;
            return;
        }

        GameObject container = new GameObject("TerrainChunks");
        container.transform.SetParent(transform, false);
        chunksContainer = container.transform;
    }

    private void ClearAllExistingChunks()
    {
        activeChunks.Clear();
        allChunks.Clear();

        Transform existing = transform.Find("TerrainChunks");
        if (existing != null)
        {
            List<GameObject> children = new List<GameObject>();
            for (int i = 0; i < existing.childCount; i++)
            {
                children.Add(existing.GetChild(i).gameObject);
            }

            for (int i = 0; i < children.Count; i++)
            {
                if (Application.isPlaying)
                {
                    Destroy(children[i]);
                }
                else
                {
                    DestroyImmediate(children[i]);
                }
            }
        }
    }

    private void EnsureConfigAndReferences()
    {
        if (config == null)
        {
            config = Resources.Load<InfiniteTerrainConfig>("InfiniteTerrainConfig");
        }
        if (config == null && Application.isPlaying)
        {
            config = ScriptableObject.CreateInstance<InfiniteTerrainConfig>();
        }

        if (objectsManager == null)
        {
            objectsManager = GetComponent<ObjectsManager>();
        }

        if (playerTransform == null)
        {
#if UNITY_2023_1_OR_NEWER
            PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
#else
            PlayerMovement pm = FindObjectOfType<PlayerMovement>();
#endif
            if (pm != null)
            {
                playerTransform = pm.transform;
            }
            else if (Camera.main != null)
            {
                playerTransform = Camera.main.transform;
            }
        }
    }

    private TerrainLayer[] ResolveTerrainLayers()
    {
        if (config.terrainLayers != null && config.terrainLayers.Length > 0)
        {
            bool allValid = true;
            for (int i = 0; i < config.terrainLayers.Length; i++)
            {
                if (config.terrainLayers[i] == null || config.terrainLayers[i].diffuseTexture == null)
                {
                    allValid = false;
                    break;
                }
            }
            if (allValid)
            {
                return config.terrainLayers;
            }
        }

        if (runtimeFallbackLayers == null)
        {
            runtimeFallbackLayers = TerrainTextureFactory.CreateRuntimeFallbackLayers();
        }
        return runtimeFallbackLayers;
    }

    private static Material CreateUrpTerrainMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        if (shader == null)
        {
            shader = Shader.Find("Nature/Terrain/Standard");
        }

        return shader != null ? new Material(shader) { name = "InfiniteTerrain_URP_Lit" } : null;
    }
}
