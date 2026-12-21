using UnityEngine;

/// <summary>
/// Generates seamlessly tileable procedural albedo and tangent-space normal maps
/// for the 4 default TerrainLayers: Dirt, Grass, Exposed Rock, and Warm Sand.
/// </summary>
public static class TerrainTextureFactory
{
    public struct LayerSpec
    {
        public string Name;
        public Color BaseColor;
        public Color AccentColor;
        public Color DetailColor;
        public float TileSize;
        public float NormalStrength;
        public float Smoothness;
        public int Seed;
    }

    public static readonly LayerSpec[] DefaultSpecs =
    {
        new LayerSpec
        {
            Name = "Layer_Dirt",
            BaseColor = new Color(0.50f, 0.37f, 0.25f),
            AccentColor = new Color(0.39f, 0.28f, 0.19f),
            DetailColor = new Color(0.62f, 0.51f, 0.38f),
            TileSize = 14f,
            NormalStrength = 2.8f,
            Smoothness = 0.08f,
            Seed = 11
        },
        new LayerSpec
        {
            Name = "Layer_Grass",
            BaseColor = new Color(0.31f, 0.48f, 0.22f),
            AccentColor = new Color(0.22f, 0.37f, 0.16f),
            DetailColor = new Color(0.45f, 0.54f, 0.25f),
            TileSize = 16f,
            NormalStrength = 2.2f,
            Smoothness = 0.06f,
            Seed = 37
        },
        new LayerSpec
        {
            Name = "Layer_ExposedRock",
            BaseColor = new Color(0.43f, 0.41f, 0.39f),
            AccentColor = new Color(0.30f, 0.29f, 0.28f),
            DetailColor = new Color(0.56f, 0.53f, 0.49f),
            TileSize = 18f,
            NormalStrength = 4.2f,
            Smoothness = 0.14f,
            Seed = 73
        },
        new LayerSpec
        {
            Name = "Layer_WarmSand",
            BaseColor = new Color(0.68f, 0.56f, 0.39f),
            AccentColor = new Color(0.58f, 0.46f, 0.31f),
            DetailColor = new Color(0.76f, 0.65f, 0.48f),
            TileSize = 15f,
            NormalStrength = 1.9f,
            Smoothness = 0.09f,
            Seed = 109
        }
    };

    public static TerrainLayer[] CreateRuntimeFallbackLayers(int textureSize = 256)
    {
        TerrainLayer[] layers = new TerrainLayer[DefaultSpecs.Length];
        for (int i = 0; i < DefaultSpecs.Length; i++)
        {
            LayerSpec spec = DefaultSpecs[i];
            Texture2D albedo = GenerateAlbedo(spec, textureSize);
            Texture2D normal = GenerateNormal(spec, textureSize);

            TerrainLayer layer = new TerrainLayer
            {
                name = spec.Name,
                diffuseTexture = albedo,
                normalMapTexture = normal,
                normalScale = 0.9f,
                tileSize = new Vector2(spec.TileSize, spec.TileSize),
                smoothness = spec.Smoothness,
                metallic = 0f
            };
            layers[i] = layer;
        }
        return layers;
    }

    public static Texture2D GenerateAlbedo(LayerSpec spec, int texSize = 512)
    {
        Texture2D tex = new Texture2D(texSize, texSize, TextureFormat.RGB24, true)
        {
            name = $"{spec.Name}_Albedo",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 8
        };

        Color[] pixels = new Color[texSize * texSize];

        for (int y = 0; y < texSize; y++)
        {
            float v = (float)y / texSize;
            for (int x = 0; x < texSize; x++)
            {
                float u = (float)x / texSize;

                float h = SampleTileableHeight(u, v, spec.Seed);
                float macro = PeriodicNoise(u, v, 4, spec.Seed + 5);
                float fine = PeriodicNoise(u, v, 28, spec.Seed + 19);
                float micro = PeriodicNoise(u, v, 56, spec.Seed + 41);

                Color c = Color.Lerp(spec.AccentColor, spec.BaseColor, Mathf.SmoothStep(0.22f, 0.72f, h));
                c = Color.Lerp(c, spec.DetailColor, macro * 0.45f);

                if (fine > 0.72f)
                {
                    float p = Mathf.Clamp01((fine - 0.72f) / 0.25f);
                    c = Color.Lerp(c, spec.DetailColor * 1.08f, p * 0.5f);
                }

                c *= Mathf.Lerp(0.89f, 1.11f, micro);
                pixels[y * texSize + x] = c;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(true, false);
        return tex;
    }

    public static Texture2D GenerateNormal(LayerSpec spec, int texSize = 512)
    {
        Texture2D tex = new Texture2D(texSize, texSize, TextureFormat.RGB24, true, linear: true)
        {
            name = $"{spec.Name}_Normal",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 8
        };

        Color[] pixels = new Color[texSize * texSize];
        float inv = 1f / texSize;

        for (int y = 0; y < texSize; y++)
        {
            float v = y * inv;
            for (int x = 0; x < texSize; x++)
            {
                float u = x * inv;

                float hL = SampleTileableHeight(u - inv, v, spec.Seed);
                float hR = SampleTileableHeight(u + inv, v, spec.Seed);
                float hD = SampleTileableHeight(u, v - inv, spec.Seed);
                float hU = SampleTileableHeight(u, v + inv, spec.Seed);

                float dx = (hL - hR) * spec.NormalStrength;
                float dy = (hD - hU) * spec.NormalStrength;
                Vector3 n = new Vector3(dx, dy, 1f).normalized;

                pixels[y * texSize + x] = new Color(
                    n.x * 0.5f + 0.5f,
                    n.y * 0.5f + 0.5f,
                    n.z * 0.5f + 0.5f,
                    1f
                );
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(true, false);
        return tex;
    }

    private static float SampleTileableHeight(float u, float v, int seed)
    {
        float n1 = PeriodicNoise(u, v, 4, seed + 1) * 0.42f;
        float n2 = PeriodicNoise(u, v, 10, seed + 13) * 0.30f;
        float n3 = PeriodicNoise(u, v, 24, seed + 29) * 0.18f;
        float n4 = PeriodicNoise(u, v, 48, seed + 53) * 0.10f;
        return n1 + n2 + n3 + n4;
    }

    private static float PeriodicNoise(float u, float v, int period, int seed)
    {
        float x = u * period;
        float y = v * period;

        int x0 = Mathf.FloorToInt(x);
        int y0 = Mathf.FloorToInt(y);
        float fx = x - x0;
        float fy = y - y0;

        float sx = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
        float sy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);

        int ix0 = ((x0 % period) + period) % period;
        int iy0 = ((y0 % period) + period) % period;
        int ix1 = (ix0 + 1) % period;
        int iy1 = (iy0 + 1) % period;

        float v00 = Hash2D(ix0, iy0, seed);
        float v10 = Hash2D(ix1, iy0, seed);
        float v01 = Hash2D(ix0, iy1, seed);
        float v11 = Hash2D(ix1, iy1, seed);

        float nx0 = Mathf.Lerp(v00, v10, sx);
        float nx1 = Mathf.Lerp(v01, v11, sx);
        return Mathf.Lerp(nx0, nx1, sy);
    }

    private static float Hash2D(int x, int y, int seed)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + seed * 1442695041;
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x7FFFFFFF) / (float)0x7FFFFFFF;
        }
    }
}
