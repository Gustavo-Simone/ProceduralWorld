using UnityEngine;

/// <summary>
/// Lightweight runtime HUD and keyboard shortcuts for testing the infinite procedural terrain
/// and 24-hour day/night cycle without requiring extra UI setup.
/// </summary>
public class WorldExplorationHUD : MonoBehaviour
{
    [SerializeField] private TerrainGenerator terrainGenerator;
    [SerializeField] private SunlightSimulation sunlight;
    [SerializeField] private float timeScrubSpeedHoursPerSec = 4f;

    private GUIStyle panelStyle;
    private GUIStyle titleStyle;
    private GUIStyle bodyStyle;

    private void Awake()
    {
        if (terrainGenerator == null)
        {
#if UNITY_2023_1_OR_NEWER
            terrainGenerator = FindAnyObjectByType<TerrainGenerator>();
#else
            terrainGenerator = FindObjectOfType<TerrainGenerator>();
#endif
        }

        if (sunlight == null)
        {
#if UNITY_2023_1_OR_NEWER
            sunlight = FindAnyObjectByType<SunlightSimulation>();
#else
            sunlight = FindObjectOfType<SunlightSimulation>();
#endif
        }
    }

    private void Update()
    {
        if (sunlight != null)
        {
            if (Input.GetKeyDown(KeyCode.T))
            {
                sunlight.simulateDayCycle = !sunlight.simulateDayCycle;
            }

            if (Input.GetKey(KeyCode.LeftBracket) || Input.GetKey(KeyCode.Q))
            {
                sunlight.timeOfDay = Mathf.Repeat(sunlight.timeOfDay - timeScrubSpeedHoursPerSec * Time.deltaTime, 24f);
            }
            else if (Input.GetKey(KeyCode.RightBracket) || Input.GetKey(KeyCode.E))
            {
                sunlight.timeOfDay = Mathf.Repeat(sunlight.timeOfDay + timeScrubSpeedHoursPerSec * Time.deltaTime, 24f);
            }
        }

        if (terrainGenerator != null && Input.GetKeyDown(KeyCode.R))
        {
            terrainGenerator.RegenerateWithNewSeed(Random.Range(1, 99999));
        }
    }

    private void OnGUI()
    {
        EnsureStyles();

        GUILayout.BeginArea(new Rect(14f, 14f, 320f, 145f), panelStyle);
        GUILayout.Label("Infinite Procedural World", titleStyle);

        if (terrainGenerator != null)
        {
            Vector2Int c = terrainGenerator.PlayerCurrentChunk;
            int seed = terrainGenerator.config != null ? terrainGenerator.config.worldSeed : 0;
            GUILayout.Label($"Chunk: ({c.x}, {c.y})  |  Active: {terrainGenerator.ActiveChunkCount}  |  Seed: {seed}", bodyStyle);
        }

        if (sunlight != null)
        {
            string state = sunlight.simulateDayCycle ? "Running" : "Paused";
            GUILayout.Label($"Time: {sunlight.FormattedTime} ({sunlight.CurrentPhaseLabel})  [{state}]", bodyStyle);
        }

        GUILayout.Space(4f);
        GUILayout.Label("WASD + Shift: Move/Sprint   |   Space: Jump", bodyStyle);
        GUILayout.Label("Q / E (or [ / ]): Scrub Time   |   T: Pause Day Cycle", bodyStyle);
        GUILayout.Label("R: New Random Seed   |   Esc: Unlock Cursor", bodyStyle);
        GUILayout.EndArea();
    }

    private void EnsureStyles()
    {
        if (panelStyle != null) return;

        Texture2D bg = new Texture2D(1, 1);
        bg.SetPixel(0, 0, new Color(0.06f, 0.08f, 0.12f, 0.72f));
        bg.Apply();

        panelStyle = new GUIStyle(GUI.skin.box)
        {
            padding = new RectOffset(12, 12, 10, 10)
        };
        panelStyle.normal.background = bg;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold
        };
        titleStyle.normal.textColor = new Color(0.95f, 0.97f, 1f);

        bodyStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12
        };
        bodyStyle.normal.textColor = new Color(0.84f, 0.89f, 0.95f);
    }
}
