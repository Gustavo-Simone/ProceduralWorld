using UnityEngine;

/// <summary>
/// Simulates a continuous 24-hour directional day/night cycle with smooth sunrise,
/// noon, sunset, twilight, and moonlit night transitions (no abrupt jumps at cycle wrap).
/// Runs in both Edit Mode (for live time-of-day preview via OnValidate) and Play Mode.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Light))]
public class SunlightSimulation : MonoBehaviour
{
    public static SunlightSimulation Instance { get; private set; }

    [Header("Time of Day")]
    [Tooltip("Current time of day in hours (0 = midnight, 6 = sunrise, 12 = noon, 18 = sunset).")]
    [Range(0f, 24f)]
    public float timeOfDay = 15.2f;

    [Tooltip("Continuously advance the sun and moon across the sky during Play Mode.")]
    public bool simulateDayCycle = true;

    [Tooltip("Real-world seconds for a full 24-hour day/night cycle.")]
    [Range(15f, 1200f)]
    public float dayDurationSeconds = 180f;

    [Tooltip("Optional debug toggle: if enabled, keeps time in daytime hours. Leave false for full 24-hour day/night cycle.")]
    public bool loopDaytimeOnly = false;

    [Header("Sun & Moon Path")]
    [Tooltip("Horizontal rotation offset (degrees) controlling compass orientation of sunrise/sunset.")]
    [Range(-180f, 180f)]
    public float sunAzimuthOffset = -35f;

    [Tooltip("Peak elevation angle (degrees) at solar noon and lunar midnight.")]
    [Range(25f, 82f)]
    public float maxElevationAngle = 68f;

    [Tooltip("Peak sunlight intensity at noon.")]
    [Range(0.5f, 4f)]
    public float peakSunIntensity = 2.2f;

    [Tooltip("Peak moonlight intensity at midnight.")]
    [Range(0.05f, 1.5f)]
    public float nightMoonIntensity = 0.42f;

    [Header("Shadows")]
    [Range(0f, 1f)]
    public float shadowStrength = 0.88f;

    [Range(0f, 1f)]
    public float nightShadowStrengthMultiplier = 0.55f;

    [Range(0.01f, 0.25f)]
    public float shadowBias = 0.04f;

    [Range(0.1f, 1.0f)]
    public float shadowNormalBias = 0.35f;

    [Header("Sun & Moon Colors")]
    public Color noonSunColor = new Color(1.0f, 0.97f, 0.91f);
    public Color goldenHourSunColor = new Color(1.0f, 0.62f, 0.32f);
    public Color nightMoonColor = new Color(0.48f, 0.62f, 0.88f);

    [Header("Ambient Colors — Day")]
    public Color daySkyAmbient = new Color(0.56f, 0.68f, 0.82f);
    public Color dayEquatorAmbient = new Color(0.48f, 0.46f, 0.42f);
    public Color dayGroundAmbient = new Color(0.28f, 0.22f, 0.16f);

    [Header("Ambient Colors — Twilight (Sunrise / Sunset)")]
    public Color twilightSkyAmbient = new Color(0.32f, 0.28f, 0.44f);
    public Color twilightEquatorAmbient = new Color(0.58f, 0.34f, 0.24f);
    public Color twilightGroundAmbient = new Color(0.18f, 0.13f, 0.11f);

    [Header("Ambient Colors — Night")]
    public Color nightSkyAmbient = new Color(0.08f, 0.12f, 0.22f);
    public Color nightEquatorAmbient = new Color(0.07f, 0.10f, 0.16f);
    public Color nightGroundAmbient = new Color(0.04f, 0.05f, 0.08f);

    [Header("Skybox & Fog Adaptation")]
    public bool modulateSkyboxExposure = true;

    [Tooltip("Automatically binds Unity's Procedural Skybox at runtime if the scene skybox is static, so day/sunset/night sky colors & sun disc animate continuously.")]
    public bool useProceduralDynamicSkybox = true;

    [Range(0.5f, 2.0f)]
    public float daySkyboxExposure = 1.25f;

    [Range(0.05f, 0.8f)]
    public float nightSkyboxExposure = 0.18f;

    public Color dayFogColor = new Color(0.68f, 0.76f, 0.84f);
    public Color twilightFogColor = new Color(0.46f, 0.30f, 0.26f);
    public Color nightFogColor = new Color(0.04f, 0.06f, 0.11f);

    private Light sunLight;
    private Light moonLight;
    private Material originalSkybox;
    private Material runtimeSkyboxInstance;

    /// <summary>Sine of the sun's orbital angle: +1 at noon, 0 at sunrise/sunset, -1 at midnight.</summary>
    public float SunHeight { get; private set; } = 0.75f;

    /// <summary>Smooth 0..1 daylight factor (0 = full night, 1 = full day).</summary>
    public float DaylightFactor { get; private set; } = 1f;

    /// <summary>Smooth 0..1 night factor (0 = full day, 1 = full night).</summary>
    public float NightFactor => 1f - DaylightFactor;

    /// <summary>True when the sun is low enough to count as dusk or night.</summary>
    public bool IsNightOrDusk => NightFactor > 0.35f;

    public string FormattedTime
    {
        get
        {
            float wrapped = Mathf.Repeat(timeOfDay, 24f);
            int hours = Mathf.FloorToInt(wrapped);
            int minutes = Mathf.FloorToInt((wrapped - hours) * 60f);
            return $"{hours:00}:{minutes:00}";
        }
    }

    public string CurrentPhaseLabel
    {
        get
        {
            float t = Mathf.Repeat(timeOfDay, 24f);
            if (t >= 5.2f && t < 7.5f) return "Sunrise";
            if (t >= 7.5f && t < 16.5f) return "Day";
            if (t >= 16.5f && t < 19.2f) return "Sunset";
            return "Night";
        }
    }

    private void Awake()
    {
        Instance = this;
        CacheLights();
        EnsureRuntimeSkybox();
        ApplySunlight();
    }

    private void OnEnable()
    {
        Instance = this;
        CacheLights();
        EnsureRuntimeSkybox();
        ApplySunlight();
    }

    private void OnDisable()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        if (runtimeSkyboxInstance != null)
        {
            if (RenderSettings.skybox == runtimeSkyboxInstance && originalSkybox != null)
            {
                RenderSettings.skybox = originalSkybox;
            }

            if (Application.isPlaying)
            {
                Destroy(runtimeSkyboxInstance);
            }
            else
            {
                DestroyImmediate(runtimeSkyboxInstance);
            }

            runtimeSkyboxInstance = null;
        }
    }

    private void OnValidate()
    {
        timeOfDay = Mathf.Repeat(timeOfDay, 24f);
        CacheLights();
        ApplySunlight();
    }

    private void Update()
    {
        if (Application.isPlaying && simulateDayCycle && dayDurationSeconds > 1f)
        {
            timeOfDay += (24f / dayDurationSeconds) * Time.deltaTime;

            if (loopDaytimeOnly)
            {
                if (timeOfDay > 17.4f || timeOfDay < 6.8f)
                {
                    timeOfDay = 6.8f;
                }
            }
            else
            {
                timeOfDay = Mathf.Repeat(timeOfDay, 24f);
            }
        }

        ApplySunlight();
    }

    public void ApplySunlight()
    {
        CacheLights();
        if (sunLight == null)
        {
            return;
        }

        float wrappedTime = Mathf.Repeat(timeOfDay, 24f);
        float sunAngleRad = ((wrappedTime - 6f) / 24f) * Mathf.PI * 2f;
        float sinA = Mathf.Sin(sunAngleRad);
        float cosA = Mathf.Cos(sunAngleRad);
        SunHeight = sinA;

        float maxElevRad = maxElevationAngle * Mathf.Deg2Rad;
        Vector3 localToSun = new Vector3(
            cosA,
            sinA * Mathf.Sin(maxElevRad),
            sinA * Mathf.Cos(maxElevRad)
        );

        Vector3 toSun = Quaternion.Euler(0f, sunAzimuthOffset, 0f) * localToSun;
        Vector3 sunLightForward = -toSun.normalized;
        transform.rotation = Quaternion.LookRotation(sunLightForward, Vector3.up);

        DaylightFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.14f, 0.22f, SunHeight));
        float sunVisibility = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.14f, SunHeight));
        float moonVisibility = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.16f, -SunHeight));

        sunLight.type = LightType.Directional;
        sunLight.shadows = LightShadows.Soft;
        sunLight.shadowBias = shadowBias;
        sunLight.shadowNormalBias = shadowNormalBias;

        float goldenFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.42f, SunHeight));
        sunLight.color = Color.Lerp(goldenHourSunColor, noonSunColor, goldenFactor);
        sunLight.intensity = peakSunIntensity * sunVisibility * Mathf.Lerp(0.45f, 1f, goldenFactor);
        sunLight.shadowStrength = shadowStrength * sunVisibility;
        sunLight.enabled = sunVisibility > 0.001f;

        if (moonLight != null)
        {
            Vector3 moonLightForward = toSun.normalized;
            moonLight.transform.rotation = Quaternion.LookRotation(moonLightForward, Vector3.up);
            moonLight.type = LightType.Directional;
            moonLight.shadows = LightShadows.Soft;
            moonLight.shadowBias = shadowBias;
            moonLight.shadowNormalBias = shadowNormalBias;
            moonLight.color = nightMoonColor;
            moonLight.intensity = nightMoonIntensity * moonVisibility;
            moonLight.shadowStrength = shadowStrength * nightShadowStrengthMultiplier * moonVisibility;
            moonLight.enabled = moonVisibility > 0.001f;
        }

        RenderSettings.sun = sunLight;

        float twilightWeight = 1f - Mathf.Clamp01(Mathf.Abs(SunHeight) / 0.28f);
        twilightWeight = twilightWeight * twilightWeight * (3f - 2f * twilightWeight);

        Color baseSky = Color.Lerp(nightSkyAmbient, daySkyAmbient, DaylightFactor);
        Color baseEquator = Color.Lerp(nightEquatorAmbient, dayEquatorAmbient, DaylightFactor);
        Color baseGround = Color.Lerp(nightGroundAmbient, dayGroundAmbient, DaylightFactor);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Color.Lerp(baseSky, twilightSkyAmbient, twilightWeight * 0.75f);
        RenderSettings.ambientEquatorColor = Color.Lerp(baseEquator, twilightEquatorAmbient, twilightWeight * 0.85f);
        RenderSettings.ambientGroundColor = Color.Lerp(baseGround, twilightGroundAmbient, twilightWeight * 0.65f);

        if (RenderSettings.fog)
        {
            Color baseFog = Color.Lerp(nightFogColor, dayFogColor, DaylightFactor);
            RenderSettings.fogColor = Color.Lerp(baseFog, twilightFogColor, twilightWeight * 0.75f);
        }

        if (modulateSkyboxExposure && runtimeSkyboxInstance != null)
        {
            if (runtimeSkyboxInstance.HasProperty("_Exposure"))
            {
                float exposure = Mathf.Lerp(nightSkyboxExposure, daySkyboxExposure, DaylightFactor);
                runtimeSkyboxInstance.SetFloat("_Exposure", exposure);
            }
            if (runtimeSkyboxInstance.HasProperty("_SkyTint"))
            {
                Color dayTint = new Color(0.38f, 0.56f, 0.85f);
                Color sunsetTint = new Color(0.85f, 0.44f, 0.28f);
                Color nightTint = new Color(0.05f, 0.08f, 0.18f);
                Color tint = Color.Lerp(Color.Lerp(nightTint, dayTint, DaylightFactor), sunsetTint, twilightWeight * 0.8f);
                runtimeSkyboxInstance.SetColor("_SkyTint", tint);
            }
            if (runtimeSkyboxInstance.HasProperty("_AtmosphereThickness"))
            {
                float thickness = Mathf.Lerp(0.45f, 1.0f, DaylightFactor) + twilightWeight * 0.9f;
                runtimeSkyboxInstance.SetFloat("_AtmosphereThickness", thickness);
            }
        }
    }

    private void EnsureRuntimeSkybox()
    {
        if (!Application.isPlaying || !modulateSkyboxExposure || runtimeSkyboxInstance != null)
        {
            return;
        }

        Material currentSky = RenderSettings.skybox;
        if (currentSky != null && currentSky.shader != null && currentSky.shader.name == "Skybox/Procedural")
        {
            originalSkybox = currentSky;
            runtimeSkyboxInstance = new Material(currentSky)
            {
                name = currentSky.name + " (Runtime DayNight)"
            };
            RenderSettings.skybox = runtimeSkyboxInstance;
            return;
        }

        if (useProceduralDynamicSkybox)
        {
            Shader proceduralSky = Shader.Find("Skybox/Procedural");
            if (proceduralSky != null)
            {
                originalSkybox = currentSky;
                runtimeSkyboxInstance = new Material(proceduralSky)
                {
                    name = "ProceduralDayNightSkybox (Runtime)"
                };
                if (runtimeSkyboxInstance.HasProperty("_SunSize")) runtimeSkyboxInstance.SetFloat("_SunSize", 0.045f);
                if (runtimeSkyboxInstance.HasProperty("_SunSizeConvergence")) runtimeSkyboxInstance.SetFloat("_SunSizeConvergence", 6f);
                if (runtimeSkyboxInstance.HasProperty("_GroundColor")) runtimeSkyboxInstance.SetColor("_GroundColor", new Color(0.18f, 0.16f, 0.14f));
                RenderSettings.skybox = runtimeSkyboxInstance;
                return;
            }
        }

        if (currentSky != null && currentSky.HasProperty("_Exposure"))
        {
            originalSkybox = currentSky;
            runtimeSkyboxInstance = new Material(currentSky)
            {
                name = currentSky.name + " (Runtime DayNight)"
            };
            RenderSettings.skybox = runtimeSkyboxInstance;
        }
    }

    private void CacheLights()
    {
        if (sunLight == null)
        {
            sunLight = GetComponent<Light>();
        }

        if (moonLight == null)
        {
            Transform moonTransform = transform.Find("MoonLight");
            if (moonTransform != null)
            {
                moonLight = moonTransform.GetComponent<Light>();
            }

            if (moonLight == null)
            {
                GameObject moonObj = new GameObject("MoonLight");
                moonObj.transform.SetParent(transform, false);
                moonLight = moonObj.AddComponent<Light>();
                moonLight.type = LightType.Directional;
                moonLight.shadows = LightShadows.Soft;
                moonLight.intensity = 0f;
                moonLight.enabled = false;
            }
        }
    }
}
