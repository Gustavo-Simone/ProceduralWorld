using UnityEngine;

/// <summary>
/// Modular ScriptableObject controlling the infinite procedural Unity Terrain system:
/// chunk size, streaming grid radius, multi-octave FBM noise, terrain shaping,
/// and multi-layer height/slope splatmap blending (dirt, grass, rock, sand).
/// </summary>
[CreateAssetMenu(fileName = "InfiniteTerrainConfig", menuName = "ProceduralWorld/Infinite Terrain Config", order = 1)]
public class InfiniteTerrainConfig : ScriptableObject
{
    [Header("Chunk Grid & Streaming")]
    [Tooltip("World-space width and length of each terrain tile (meters).")]
    [Range(60, 260)]
    public int chunkSize = 120;

    [Tooltip("Streaming radius around the player (1 = 3x3 = 9 chunks, 2 = 5x5 = 25 chunks).")]
    [Range(1, 3)]
    public int gridRadius = 2;

    [Tooltip("Heightmap resolution per chunk (must be 2^n + 1, e.g. 65 or 129).")]
    public int heightmapResolution = 65;

    [Tooltip("Alphamap (splatmap) texture blending resolution per chunk (power of 2, e.g. 64 or 128).")]
    public int alphamapResolution = 64;

    [Tooltip("Maximum possible terrain height (TerrainData.size.y).")]
    [Range(20f, 150f)]
    public float maxTerrainHeight = 50f;

    [Header("Multi-Octave Procedural Noise (FBM)")]
    [Tooltip("World seed for deterministic infinite generation.")]
    public int worldSeed = 1337;

    [Tooltip("Primary noise wavelength in world meters. Higher = broader, smoother hills.")]
    [Range(30f, 350f)]
    public float noiseScale = 125f;

    [Tooltip("Number of fractal noise octaves layered together.")]
    [Range(1, 6)]
    public int octaves = 4;

    [Tooltip("Amplitude multiplier per octave (0.3 - 0.6 gives natural rolling hills).")]
    [Range(0.15f, 0.75f)]
    public float persistence = 0.44f;

    [Tooltip("Frequency multiplier per octave.")]
    [Range(1.5f, 3.5f)]
    public float lacunarity = 2.15f;

    [Tooltip("Peak elevation amplitude of hills in meters.")]
    [Range(2f, 45f)]
    public float heightMultiplier = 18f;

    [Tooltip("Shapes the noise distribution (flatter valleys, rolling peaks).")]
    public AnimationCurve heightCurve = new AnimationCurve(
        new Keyframe(0.0f, 0.0f),
        new Keyframe(0.35f, 0.22f),
        new Keyframe(0.70f, 0.62f),
        new Keyframe(1.0f, 1.0f)
    );

    [Header("Spawn Flat Area")]
    [Tooltip("Radius around world origin (0, 0) kept gently flat for a clean spawn.")]
    [Range(0f, 80f)]
    public float spawnFlatRadius = 20f;

    [Tooltip("Smooth transition distance beyond spawnFlatRadius.")]
    [Range(10f, 90f)]
    public float spawnBlendDistance = 32f;

    [Header("Terrain Layers (Dirt, Grass, Rock, Sand)")]
    [Tooltip("TerrainLayers painted automatically by height and slope. Falls back to procedural textures if empty.")]
    public TerrainLayer[] terrainLayers;

    [Tooltip("Slope angle (degrees) where exposed rock starts blending in.")]
    [Range(8f, 45f)]
    public float rockSlopeStartAngle = 18f;

    [Tooltip("Slope angle (degrees) where surface becomes full rock.")]
    [Range(15f, 65f)]
    public float rockSlopeFullAngle = 34f;

    [Tooltip("Normalized height (0..1 of heightMultiplier) below which sand/dry dirt dominates.")]
    [Range(0f, 0.6f)]
    public float sandHeightThreshold = 0.28f;

    [Tooltip("Normalized height (0..1 of heightMultiplier) where grass blends in on gentle slopes.")]
    [Range(0.2f, 0.9f)]
    public float grassHeightThreshold = 0.42f;

    public int GridDimension => gridRadius * 2 + 1;
    public int TotalChunkCount => GridDimension * GridDimension;

    public int GetValidHeightmapResolution()
    {
        int clamped = Mathf.Clamp(heightmapResolution, 33, 257);
        int p = Mathf.ClosestPowerOfTwo(clamped - 1);
        return Mathf.Clamp(p + 1, 33, 257);
    }

    public int GetValidAlphamapResolution()
    {
        int clamped = Mathf.Clamp(alphamapResolution, 32, 256);
        return Mathf.Clamp(Mathf.ClosestPowerOfTwo(clamped), 32, 256);
    }

    private void OnValidate()
    {
        if (rockSlopeFullAngle < rockSlopeStartAngle + 1f)
        {
            rockSlopeFullAngle = rockSlopeStartAngle + 1f;
        }

        if (Application.isPlaying)
        {
            NotifyActiveGenerators();
        }
#if UNITY_EDITOR
        else
        {
            UnityEditor.EditorApplication.delayCall -= NotifyActiveGeneratorsInEditor;
            UnityEditor.EditorApplication.delayCall += NotifyActiveGeneratorsInEditor;
        }
#endif
    }

#if UNITY_EDITOR
    private void NotifyActiveGeneratorsInEditor()
    {
        if (this == null || Application.isPlaying)
        {
            return;
        }
        NotifyActiveGenerators();
    }
#endif

    private void NotifyActiveGenerators()
    {
#if UNITY_6000_0_OR_NEWER
        TerrainGenerator[] generators = FindObjectsByType<TerrainGenerator>();
#elif UNITY_2023_1_OR_NEWER
        TerrainGenerator[] generators = FindObjectsByType<TerrainGenerator>(FindObjectsSortMode.None);
#else
        TerrainGenerator[] generators = FindObjectsOfType<TerrainGenerator>();
#endif
        for (int i = 0; i < generators.Length; i++)
        {
            if (generators[i] != null && generators[i].config == this)
            {
                generators[i].ApplyConfigChanges();
            }
        }
    }
}
