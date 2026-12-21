using UnityEngine;

/// <summary>
/// ScriptableObject configuring deterministic pooled prop spawning per infinite terrain chunk,
/// with slope limits, terrain normal alignment, spawn-area clearance, and scale/rotation variation.
/// </summary>
[CreateAssetMenu(fileName = "ObjectInfo", menuName = "ScriptableObjects/ObjectInfo", order = 1)]
public class ObjectInfo : ScriptableObject
{
    public GameObject prefab;

    [Header("Quantity in Chunk")]
    [Tooltip("Probability (0..1) that a given chunk contains this prop type.")]
    [Range(0f, 1f)]
    public float probabilityToHaveObjectPerChunk = 0.85f;

    [Tooltip("Minimum number of instances spawned per chunk.")]
    [Min(0)]
    public int minQntPerChunk = 1;

    [Tooltip("Maximum number of instances spawned per chunk (inclusive).")]
    [Min(0)]
    public int maxQntPerChunk = 4;

    [Header("Placement Rules")]
    [Tooltip("Maximum terrain slope angle (degrees) allowed for spawning this object.")]
    [Range(5f, 75f)]
    public float maxSlopeAngle = 32f;

    [Tooltip("Minimum clearance radius from world origin (0, 0) so props don't block player spawn.")]
    [Min(0f)]
    public float clearSpawnRadius = 18f;

    [Tooltip("Align the object's up axis to the terrain surface normal.")]
    public bool alignToTerrainNormal = false;

    [Tooltip("Vertical offset applied after grounding on the terrain surface.")]
    public float yOffset = -0.08f;

    [Header("Object Scale Variation")]
    public float minScale = 0.85f;
    public float maxScale = 1.45f;

    [Header("Object Rotation Variation")]
    public bool shouldRotateX = false;
    public float minRotVariationX = -8f;
    public float maxRotVariationX = 8f;

    public bool shouldRotateY = true;
    public float minRotVariationY = 0f;
    public float maxRotVariationY = 360f;

    public bool shouldRotateZ = false;
    public float minRotVariationZ = -8f;
    public float maxRotVariationZ = 8f;

    /// <summary>
    /// Pool size scaled dynamically to the active chunk count.
    /// </summary>
    public int GetPoolSize(int totalChunks)
    {
        return Mathf.Max(1, maxQntPerChunk) * Mathf.Max(1, totalChunks);
    }

    public bool ChunkShouldHaveObject(System.Random rng)
    {
        return rng.NextDouble() <= probabilityToHaveObjectPerChunk;
    }

    public int QuantityToHaveInChunk(System.Random rng)
    {
        int min = Mathf.Min(minQntPerChunk, maxQntPerChunk);
        int max = Mathf.Max(minQntPerChunk, maxQntPerChunk);
        return rng.Next(min, max + 1);
    }

    public Vector3 GetObjectScaleVariation(System.Random rng)
    {
        float scale = Mathf.Lerp(minScale, maxScale, (float)rng.NextDouble());
        return new Vector3(scale, scale, scale);
    }

    public Quaternion GetObjectRotationVariation(System.Random rng, Vector3 surfaceNormal)
    {
        float rotX = shouldRotateX ? Mathf.Lerp(minRotVariationX, maxRotVariationX, (float)rng.NextDouble()) : 0f;
        float rotY = shouldRotateY ? Mathf.Lerp(minRotVariationY, maxRotVariationY, (float)rng.NextDouble()) : 0f;
        float rotZ = shouldRotateZ ? Mathf.Lerp(minRotVariationZ, maxRotVariationZ, (float)rng.NextDouble()) : 0f;

        Quaternion localRot = Quaternion.Euler(rotX, rotY, rotZ);
        if (alignToTerrainNormal)
        {
            Quaternion slopeAlign = Quaternion.FromToRotation(Vector3.up, surfaceNormal);
            return slopeAlign * localRot;
        }
        return localRot;
    }
}
