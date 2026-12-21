using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Generates seamless multi-octave FBM heightmaps and height/slope-driven URP splatmaps
/// for an individual terrain chunk, reusing a single TerrainData per chunk with zero leaks
/// and eliminating negative-coordinate Perlin mirroring and chunk-border seams.
/// </summary>
[RequireComponent(typeof(Terrain))]
[RequireComponent(typeof(TerrainCollider))]
[RequireComponent(typeof(ChunkManager))]
public class HeightGenerator : MonoBehaviour
{
    private Terrain terrain;
    private TerrainCollider terrainCollider;
    private ChunkManager chunkManager;

    private TerrainData reusableTerrainData;
    private float[,] heightBuffer;
    private float[,,] alphamapBuffer;

    private void Awake()
    {
        CacheComponents();
    }

    private void OnDestroy()
    {
        if (reusableTerrainData != null)
        {
            if (Application.isPlaying)
            {
                Destroy(reusableTerrainData);
            }
            else
            {
                DestroyImmediate(reusableTerrainData);
            }
            reusableTerrainData = null;
        }
    }

    private void CacheComponents()
    {
        if (terrain == null) terrain = GetComponent<Terrain>();
        if (terrainCollider == null) terrainCollider = GetComponent<TerrainCollider>();
        if (chunkManager == null) chunkManager = GetComponent<ChunkManager>();
    }

    /// <summary>
    /// Regenerates heightmap & splatmap in-place for the chunk's current ChunkCord.
    /// </summary>
    public void GenerateTerrain(InfiniteTerrainConfig config, TerrainLayer[] layers, Material terrainMaterial)
    {
        CacheComponents();
        if (config == null || terrain == null || terrainCollider == null || chunkManager == null)
        {
            return;
        }

        int res = config.GetValidHeightmapResolution();
        int alphaRes = config.GetValidAlphamapResolution();
        int chunkSize = config.chunkSize;
        float maxHeight = Mathf.Max(1f, config.maxTerrainHeight);

        EnsureTerrainData(res, alphaRes, chunkSize, maxHeight, layers);

        float originX = chunkManager.ChunkCord.x * chunkSize;
        float originZ = chunkManager.ChunkCord.y * chunkSize;

        // Populate heightmap: indices [z, x] cover [0, chunkSize] INCLUSIVE so neighbor borders match identically
        float invStep = 1f / (res - 1);
        for (int z = 0; z < res; z++)
        {
            float worldZ = originZ + (z * invStep) * chunkSize;
            for (int x = 0; x < res; x++)
            {
                float worldX = originX + (x * invStep) * chunkSize;
                float worldH = SampleWorldHeight(config, worldX, worldZ);
                heightBuffer[z, x] = Mathf.Clamp01(worldH / maxHeight);
            }
        }

        reusableTerrainData.SetHeights(0, 0, heightBuffer);

        int layerCount = reusableTerrainData.terrainLayers != null ? reusableTerrainData.terrainLayers.Length : 0;
        if (layerCount > 0)
        {
            PaintAlphamaps(config, originX, originZ, chunkSize, alphaRes, layerCount);
        }

        if (terrainMaterial != null)
        {
            terrain.materialTemplate = terrainMaterial;
        }

        terrain.terrainData = reusableTerrainData;
        terrain.shadowCastingMode = ShadowCastingMode.On;
        terrain.drawInstanced = true;
        terrain.heightmapPixelError = 5f;
        terrain.basemapDistance = 500f;
        terrain.Flush();

        terrainCollider.terrainData = reusableTerrainData;
    }

    private void EnsureTerrainData(int res, int alphaRes, int chunkSize, float maxHeight, TerrainLayer[] layers)
    {
        if (reusableTerrainData == null)
        {
            reusableTerrainData = new TerrainData
            {
                name = $"ChunkTerrainData_{gameObject.name}"
            };
        }

        if (reusableTerrainData.heightmapResolution != res)
        {
            reusableTerrainData.heightmapResolution = res;
        }

        if (reusableTerrainData.alphamapResolution != alphaRes)
        {
            reusableTerrainData.alphamapResolution = alphaRes;
        }

        reusableTerrainData.size = new Vector3(chunkSize, maxHeight, chunkSize);

        if (layers != null && layers.Length > 0)
        {
            reusableTerrainData.terrainLayers = layers;
        }

        if (heightBuffer == null || heightBuffer.GetLength(0) != res || heightBuffer.GetLength(1) != res)
        {
            heightBuffer = new float[res, res];
        }

        int layerCount = reusableTerrainData.terrainLayers != null ? reusableTerrainData.terrainLayers.Length : 0;
        if (layerCount > 0 && (alphamapBuffer == null ||
                               alphamapBuffer.GetLength(0) != alphaRes ||
                               alphamapBuffer.GetLength(1) != alphaRes ||
                               alphamapBuffer.GetLength(2) != layerCount))
        {
            alphamapBuffer = new float[alphaRes, alphaRes, layerCount];
        }
    }

    private void PaintAlphamaps(
        InfiniteTerrainConfig config,
        float originX,
        float originZ,
        int chunkSize,
        int alphaRes,
        int layerCount)
    {
        // Layer convention: 0 = Dirt, 1 = Grass, 2 = Exposed Rock, 3 = Warm Sand
        float invAlpha = 1f / alphaRes;
        float invPeak = 1f / Mathf.Max(1f, config.heightMultiplier);

        for (int z = 0; z < alphaRes; z++)
        {
            float worldZ = originZ + ((z + 0.5f) * invAlpha) * chunkSize;
            for (int x = 0; x < alphaRes; x++)
            {
                float worldX = originX + ((x + 0.5f) * invAlpha) * chunkSize;

                float h = SampleWorldHeight(config, worldX, worldZ);
                Vector3 normal = SampleWorldNormal(config, worldX, worldZ);
                float slopeAngle = Vector3.Angle(Vector3.up, normal);
                float normalizedH = Mathf.Clamp01(h * invPeak);

                float patchNoise = Mathf.PerlinNoise((worldX + 5123f) * 0.018f, (worldZ + 5123f) * 0.018f);

                float wDirt = 0.45f;
                float wGrass = 0f;
                float wRock = 0f;
                float wSand = 0f;

                float rockT = Mathf.InverseLerp(config.rockSlopeStartAngle, config.rockSlopeFullAngle, slopeAngle);
                wRock = Mathf.SmoothStep(0f, 1f, rockT) * 1.4f;

                if (normalizedH < config.sandHeightThreshold + 0.15f)
                {
                    float sandT = 1f - Mathf.InverseLerp(
                        config.sandHeightThreshold - 0.12f,
                        config.sandHeightThreshold + 0.15f,
                        normalizedH
                    );
                    wSand = sandT * Mathf.Lerp(0.45f, 1.0f, patchNoise) * (1f - rockT);
                }

                if (normalizedH > config.grassHeightThreshold - 0.18f)
                {
                    float grassT = Mathf.InverseLerp(
                        config.grassHeightThreshold - 0.18f,
                        config.grassHeightThreshold + 0.22f,
                        normalizedH
                    );
                    wGrass = grassT * Mathf.Lerp(0.55f, 1.25f, 1f - patchNoise) * (1f - rockT);
                }

                if (layerCount == 1)
                {
                    alphamapBuffer[z, x, 0] = 1f;
                }
                else
                {
                    float[] weights = new float[layerCount];
                    weights[0] = wDirt;
                    if (layerCount > 1) weights[1] = wGrass;
                    if (layerCount > 2) weights[2] = wRock;
                    if (layerCount > 3) weights[3] = wSand;

                    float sum = 0f;
                    for (int i = 0; i < layerCount; i++) sum += weights[i];
                    float invSum = sum > 0.0001f ? 1f / sum : 1f;

                    for (int i = 0; i < layerCount; i++)
                    {
                        alphamapBuffer[z, x, i] = weights[i] * invSum;
                    }
                }
            }
        }

        reusableTerrainData.SetAlphamaps(0, 0, alphamapBuffer);
    }

    /// <summary>
    /// Deterministic, seamless world-space height function shared by HeightGenerator,
    /// ObjectsManager, and player spawn alignment. Works identically across all 4 quadrants.
    /// </summary>
    public static float SampleWorldHeight(InfiniteTerrainConfig config, float worldX, float worldZ)
    {
        if (config == null)
        {
            return 0f;
        }

        // Large positive seed offset prevents Mathf.PerlinNoise negative-coordinate mirroring
        float seedOffsetX = 10000f + (config.worldSeed * 137.3f % 5000f);
        float seedOffsetZ = 10000f + (config.worldSeed * 293.7f % 5000f);

        float scale = Mathf.Max(5f, config.noiseScale);
        float amplitude = 1f;
        float frequency = 1f;
        float noiseSum = 0f;
        float maxPossible = 0f;

        int octaveCount = Mathf.Clamp(config.octaves, 1, 8);
        for (int i = 0; i < octaveCount; i++)
        {
            float sampleX = (worldX * frequency) / scale + seedOffsetX + i * 71.13f;
            float sampleZ = (worldZ * frequency) / scale + seedOffsetZ + i * 113.27f;

            float p = Mathf.PerlinNoise(sampleX, sampleZ);
            noiseSum += p * amplitude;
            maxPossible += amplitude;

            amplitude *= config.persistence;
            frequency *= config.lacunarity;
        }

        float normalized = maxPossible > 0.0001f ? Mathf.Clamp01(noiseSum / maxPossible) : 0f;
        float shaped = config.heightCurve != null ? config.heightCurve.Evaluate(normalized) : normalized;
        float height = shaped * config.heightMultiplier;

        if (config.spawnFlatRadius > 0f)
        {
            float dist = Mathf.Sqrt(worldX * worldX + worldZ * worldZ);
            float flatHeight = config.heightMultiplier * 0.22f;
            float blend = Mathf.SmoothStep(
                config.spawnFlatRadius,
                config.spawnFlatRadius + Mathf.Max(1f, config.spawnBlendDistance),
                dist
            );
            height = Mathf.Lerp(flatHeight, height, blend);
        }

        return Mathf.Clamp(height, 0f, config.maxTerrainHeight);
    }

    /// <summary>
    /// Computes analytical finite-difference terrain surface normal at (worldX, worldZ).
    /// </summary>
    public static Vector3 SampleWorldNormal(InfiniteTerrainConfig config, float worldX, float worldZ, float delta = 1.5f)
    {
        float hL = SampleWorldHeight(config, worldX - delta, worldZ);
        float hR = SampleWorldHeight(config, worldX + delta, worldZ);
        float hD = SampleWorldHeight(config, worldX, worldZ - delta);
        float hU = SampleWorldHeight(config, worldX, worldZ + delta);

        Vector3 normal = new Vector3(hL - hR, 2f * delta, hD - hU);
        return normal.normalized;
    }
}
