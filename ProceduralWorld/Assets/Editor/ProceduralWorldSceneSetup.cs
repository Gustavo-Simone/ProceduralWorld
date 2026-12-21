using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ProceduralWorldSceneSetup
{
    private const string ConfigAssetPath = "Assets/Resources/InfiniteTerrainConfig.asset";
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";

    [MenuItem("Tools/Procedural World/Upgrade & Validate SampleScene")]
    public static void UpgradeAndValidateScene()
    {
        if (AssetDatabase.AssetPathExists("Assets/TutorialInfo"))
        {
            AssetDatabase.DeleteAsset("Assets/TutorialInfo");
        }

        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }

        InfiniteTerrainConfig config = AssetDatabase.LoadAssetAtPath<InfiniteTerrainConfig>(ConfigAssetPath);
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<InfiniteTerrainConfig>();
            AssetDatabase.CreateAsset(config, ConfigAssetPath);
            EditorUtility.SetDirty(config);
        }

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        // Remove any legacy pre-placed static Terrain objects in the scene root
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.GetComponent<Terrain>() != null && root.GetComponent<TerrainGenerator>() == null)
            {
                Object.DestroyImmediate(root);
            }
        }

        // Ensure TerrainGenerator + ObjectsManager host exists
        TerrainGenerator generator = Object.FindAnyObjectByType<TerrainGenerator>();
        if (generator == null)
        {
            GameObject worldObj = new GameObject("InfiniteWorld");
            generator = worldObj.AddComponent<TerrainGenerator>();
        }

        generator.config = config;
        generator.snapPlayerToTerrainOnStart = true;

        ObjectsManager objManager = generator.GetComponent<ObjectsManager>();
        if (objManager == null)
        {
            objManager = generator.gameObject.AddComponent<ObjectsManager>();
        }

        // Auto-wire all ObjectInfo ScriptableObjects in Assets/ScriptableObjects
        string[] guids = AssetDatabase.FindAssets("t:ObjectInfo");
        if (guids.Length > 0)
        {
            var foundInfos = new List<ObjectInfo>();
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                ObjectInfo info = AssetDatabase.LoadAssetAtPath<ObjectInfo>(path);
                if (info != null)
                {
                    foundInfos.Add(info);
                }
            }
            objManager.objects = foundInfos;
        }

        // Ensure Player exists and is linked
        PlayerMovement player = Object.FindAnyObjectByType<PlayerMovement>();
        if (player != null)
        {
            generator.playerTransform = player.transform;
        }

        // Ensure Directional Light has SunlightSimulation (24h Day/Night cycle)
        Light dirLight = null;
#if UNITY_6000_0_OR_NEWER
        Light[] sceneLights = Object.FindObjectsByType<Light>();
#else
        Light[] sceneLights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
#endif
        foreach (Light l in sceneLights)
        {
            if (l.type == LightType.Directional && l.gameObject.name != "MoonLight")
            {
                dirLight = l;
                break;
            }
        }
        if (dirLight == null)
        {
            GameObject lightObj = new GameObject("Directional Light");
            dirLight = lightObj.AddComponent<Light>();
            dirLight.type = LightType.Directional;
        }

        SunlightSimulation sunSim = dirLight.GetComponent<SunlightSimulation>();
        if (sunSim == null)
        {
            sunSim = dirLight.gameObject.AddComponent<SunlightSimulation>();
        }
        sunSim.timeOfDay = 15.2f;
        sunSim.simulateDayCycle = true;
        sunSim.dayDurationSeconds = 180f;
        sunSim.ApplySunlight();

        // Enable atmospheric fog so day/twilight/night fog blending is visible immediately
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0022f;

        // Ensure runtime exploration HUD exists
        if (Object.FindAnyObjectByType<WorldExplorationHUD>() == null)
        {
            generator.gameObject.AddComponent<WorldExplorationHUD>();
        }

        // Build clean Edit Mode preview chunks
        generator.RebuildPreviewInEditor();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        // Check for missing scripts across the scene
        int missing = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
            }
        }

        Debug.Log($"[ProceduralWorldSceneSetup] SampleScene upgraded & validated! ObjectInfos: {objManager.objects.Count}, Missing scripts: {missing}");
        if (missing > 0)
        {
            throw new System.Exception($"SampleScene has {missing} missing scripts!");
        }
    }
}
