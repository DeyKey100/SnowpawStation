using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Плавная смена освещения по фазам <see cref="DayLoopManager"/>: Утро → Смена → Вечер → Ночь.
/// Каждая фаза — набор настроек (солнце, ambient, туман, скайбокс, фон камеры).
/// Компонент живёт на персистентном GameSystems, поэтому при входе/выходе из интерьера
/// освещение улицы не меняется: после загрузки станционной сцены оно мгновенно
/// восстанавливается из последнего применённого вида, а не сбрасывается к пресету фазы.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Snowpaw/Day Phase Lighting")]
public class DayPhaseLighting : MonoBehaviour
{
    [Serializable]
    public class PhasePreset
    {
        public string label = "Фаза";
        public Color sunColor = new Color(0.217f, 0.217f, 0.217f);
        public float sunIntensity = 1f;
        public Vector3 sunEuler = new Vector3(42f, 197f, 0f);
        public float shadowStrength = 0.35f;

        public Color ambientSky = new Color(0.127f, 0.223f, 0.415f);
        public Color ambientEquator = new Color(0.470f, 0.515f, 0.604f);
        public Color ambientGround = new Color(0.079f, 0.088f, 0.114f);
        public float ambientIntensity = 1f;

        public Color fogColor = new Color(0.105f, 0.125f, 0.165f);
        public float fogDensity = 0.0011f;

        public Texture skyTexture;
        public float skyExposure = 1f;
        public Color skyTint = Color.white;

        public Color cameraBackground = new Color(0.075f, 0.089f, 0.12f);

        [Tooltip("0 — свет заправки выключен, 1 — работает на полную.")]
        public float stationLights = 1f;
    }

    private static readonly string[] StationLightNames =
    {
        "CanopyLamp_0", "CanopyLamp_1", "CanopyLamp_2", "CanopyLamp_3",
        "MoonFill", "ShopDoorLight", "ShopWindowWash"
    };

    private static readonly string[] StationGlowNames =
    {
        "LampCone_0", "LampCone_1", "LampCone_2", "LampCone_3"
    };

    [Header("Источники")]
    [SerializeField] private Light sun;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Material skyboxTemplate;

    [Header("Сцена улицы")]
    [Tooltip("Освещение применяется только в этой сцене. В интерьерах настройки не трогаем.")]
    [SerializeField] private string stationSceneName = "StationMain";

    [Header("Переход")]
    [Tooltip("Сколько секунд длится плавная смена освещения между фазами.")]
    [SerializeField] private float transitionSeconds = 30f;

    [Header("Пресеты фаз")]
    [SerializeField] private PhasePreset morning = new PhasePreset
    {
        label = "Утро",
        sunColor = new Color(1f, 0.88f, 0.72f),
        sunIntensity = 2.0f,
        sunEuler = new Vector3(24f, 135f, 0f),
        shadowStrength = 0.45f,
        ambientSky = new Color(0.340f, 0.380f, 0.460f),
        ambientEquator = new Color(0.420f, 0.420f, 0.440f),
        ambientGround = new Color(0.140f, 0.140f, 0.150f),
        fogColor = new Color(0.55f, 0.58f, 0.63f),
        fogDensity = 0.0026f,
        skyExposure = 0.85f,
        skyTint = Color.white,
        cameraBackground = new Color(0.45f, 0.50f, 0.58f),
        stationLights = 0f
    };

    [SerializeField] private PhasePreset shift = new PhasePreset
    {
        label = "Смена",
        sunColor = new Color(0.95f, 0.96f, 0.98f),
        sunIntensity = 2.1f,
        sunEuler = new Vector3(55f, 190f, 0f),
        shadowStrength = 0.55f,
        ambientSky = new Color(0.440f, 0.490f, 0.600f),
        ambientEquator = new Color(0.500f, 0.520f, 0.570f),
        ambientGround = new Color(0.160f, 0.165f, 0.185f),
        fogColor = new Color(0.60f, 0.64f, 0.70f),
        fogDensity = 0.0020f,
        skyExposure = 0.85f,
        skyTint = Color.white,
        cameraBackground = new Color(0.55f, 0.60f, 0.68f),
        stationLights = 0f
    };

    [SerializeField] private PhasePreset evening = new PhasePreset
    {
        label = "Вечер",
        sunColor = new Color(1f, 0.80f, 0.62f),
        sunIntensity = 1.5f,
        sunEuler = new Vector3(38f, 235f, 0f),
        shadowStrength = 0.5f,
        ambientSky = new Color(0.340f, 0.300f, 0.340f),
        ambientEquator = new Color(0.440f, 0.350f, 0.300f),
        ambientGround = new Color(0.150f, 0.130f, 0.130f),
        fogColor = new Color(0.36f, 0.28f, 0.26f),
        fogDensity = 0.0018f,
        skyExposure = 0.95f,
        skyTint = Color.white,
        cameraBackground = new Color(0.26f, 0.19f, 0.19f)
    };

    [SerializeField] private PhasePreset night = new PhasePreset
    {
        label = "Ночь",
        sunColor = new Color(0.217f, 0.217f, 0.217f),
        sunIntensity = 1f,
        sunEuler = new Vector3(42f, 197f, 0f),
        shadowStrength = 0.35f,
        ambientSky = new Color(0.127f, 0.223f, 0.415f),
        ambientEquator = new Color(0.470f, 0.515f, 0.604f),
        ambientGround = new Color(0.079f, 0.088f, 0.114f),
        fogColor = new Color(0.105f, 0.125f, 0.165f),
        fogDensity = 0.0011f,
        skyExposure = 1f,
        skyTint = new Color(0.9f, 0.9f, 0.9f),
        cameraBackground = new Color(0.075f, 0.089f, 0.12f)
    };

    private DayLoopManager dayLoop;
    private Material skyInstance;
    private PhasePreset from;
    private PhasePreset to;

    private Light[] stationLamps = new Light[0];
    private GameObject[] stationGlow = new GameObject[0];
    private float appliedStationLevel = 1f;

    /// <summary>Последний вид, реально применённый в сцене улицы — восстанавливается после смены сцен.</summary>
    private PhasePreset liveLook;
    private bool hasLiveLook;
    private float blend = 1f;
    private float blendDuration;
    private bool initialised;

    public DayLoopManager.DayState CurrentPhase { get; private set; } = DayLoopManager.DayState.Morning;

    private bool InStationScene
    {
        get
        {
            if (string.IsNullOrEmpty(stationSceneName))
            {
                return true;
            }

            return SceneManager.GetActiveScene().name == stationSceneName;
        }
    }

    private void Start()
    {
        Initialise();
        if (dayLoop != null)
        {
            CurrentPhase = dayLoop.CurrentState;
        }

        SnapTo(GetPreset(CurrentPhase));
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;

        if (dayLoop != null)
        {
            dayLoop.PhaseChanged -= OnPhaseChanged;
            dayLoop.DayStarted -= OnDayStarted;
        }

        if (skyInstance != null)
        {
            Destroy(skyInstance);
        }
    }

    private void Initialise()
    {
        if (initialised)
        {
            return;
        }

        initialised = true;

        sun = FindSun();
        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (skyboxTemplate == null)
        {
            skyboxTemplate = RenderSettings.skybox;
        }

        if (skyboxTemplate != null)
        {
            skyInstance = new Material(skyboxTemplate);
            skyInstance.name = "M_Env_Sky_Runtime";
            RenderSettings.skybox = skyInstance;
        }

        dayLoop = DayLoopManager.Instance != null ? DayLoopManager.Instance : FindFirstObjectByType<DayLoopManager>();
        if (dayLoop != null)
        {
            dayLoop.PhaseChanged += OnPhaseChanged;
            dayLoop.DayStarted += OnDayStarted;
        }

        CacheStationLights();

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    /// <summary>
    /// Собирает лампы и световые конусы заправки по именам. Ссылки на объекты сцены
    /// теряются при смене сцен, поэтому после каждой загрузки их надо искать заново.
    /// Ищем через корень NightLights — так находятся и выключенные (inactive) конусы.
    /// </summary>
    private void CacheStationLights()
    {
        System.Collections.Generic.List<Light> lamps = new System.Collections.Generic.List<Light>();
        System.Collections.Generic.List<GameObject> glow = new System.Collections.Generic.List<GameObject>();

        GameObject root = GameObject.Find("NightLights");
        if (root != null)
        {
            Light[] found = root.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < found.Length; i++)
            {
                if (System.Array.IndexOf(StationLightNames, found[i].gameObject.name) >= 0)
                {
                    lamps.Add(found[i]);
                }
            }

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (System.Array.IndexOf(StationGlowNames, transforms[i].gameObject.name) >= 0)
                {
                    glow.Add(transforms[i].gameObject);
                }
            }
        }

        // Лунная подсветка может лежать вне NightLights.
        if (lamps.Count == 0 || !HasLampNamed(lamps, "MoonFill"))
        {
            GameObject moon = GameObject.Find("MoonFill");
            if (moon != null)
            {
                Light moonLight = moon.GetComponent<Light>();
                if (moonLight != null)
                {
                    lamps.Add(moonLight);
                }
            }
        }

        stationLamps = lamps.ToArray();
        stationGlow = glow.ToArray();
    }

    private static bool HasLampNamed(System.Collections.Generic.List<Light> lamps, string name)
    {
        for (int i = 0; i < lamps.Count; i++)
        {
            if (lamps[i] != null && lamps[i].gameObject.name == name)
            {
                return true;
            }
        }

        return false;
    }

    private static Light FindSun()
    {
        Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i].type == LightType.Directional)
            {
                return lights[i];
            }
        }

        return null;
    }

    /// <summary>
    /// После загрузки любой сцены перецепляемся к новым объектам: сцена улицы при возврате
    /// из интерьера создаёт новые Directional Light и камеру, а старые ссылки уже уничтожены.
    /// Вид восстанавливаем мгновенно (под экраном загрузки), без перехода.
    /// </summary>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!string.IsNullOrEmpty(stationSceneName) && scene.name != stationSceneName)
        {
            return;
        }

        RebindSceneObjects();

        if (hasLiveLook && liveLook != null)
        {
            // Apply() без проверки активной сцены: при возврате она ещё может быть старой.
            Apply(liveLook, liveLook, 1f);
        }
        else
        {
            SnapTo(GetPreset(CurrentPhase), true);
        }
    }

    private void RebindSceneObjects()
    {
        sun = FindSun();
        targetCamera = Camera.main;
        CacheStationLights();

        if (skyInstance != null)
        {
            RenderSettings.skybox = skyInstance;
        }

        if (RenderSettings.ambientMode != AmbientMode.Trilight)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
        }
    }

    private void OnDayStarted(int day)
    {
        CurrentPhase = DayLoopManager.DayState.Morning;
        TransitionTo(GetPreset(DayLoopManager.DayState.Morning), -1f);
    }

    private void OnPhaseChanged(int day, DayLoopManager.DayState state)
    {
        CurrentPhase = state;
        TransitionTo(GetPreset(state), -1f);
    }

    private void Update()
    {
        if (blend >= 1f || from == null || to == null)
        {
            return;
        }

        if (!InStationScene)
        {
            return;
        }

        blend = blendDuration <= 0.001f ? 1f : Mathf.Clamp01(blend + Time.deltaTime / blendDuration);
        Apply(from, to, Mathf.SmoothStep(0f, 1f, blend));
    }

    // --- Публичное API / предпросмотр из контекстного меню ---

    public void TransitionTo(PhasePreset preset, float seconds)
    {
        Initialise();
        if (preset == null)
        {
            return;
        }

        if (seconds < 0f)
        {
            seconds = transitionSeconds;
        }

        if (seconds <= 0.001f)
        {
            SnapTo(preset);
            return;
        }

        // Если фаза меняется, пока игрок в интерьере, за начальную точку берём последний
        // уличный вид, а не настройки интерьера.
        if (InStationScene)
        {
            from = Capture();
        }
        else
        {
            from = hasLiveLook && liveLook != null ? liveLook : Capture();
        }

        to = preset;
        blend = 0f;
        blendDuration = Mathf.Max(0.01f, seconds);
    }

    [ContextMenu("Предпросмотр: Утро")]
    public void PreviewMorning()
    {
        CurrentPhase = DayLoopManager.DayState.Morning;
        TransitionTo(morning, 0f);
        EditorTouchScene();
    }

    [ContextMenu("Предпросмотр: Смена")]
    public void PreviewShift()
    {
        CurrentPhase = DayLoopManager.DayState.WorkShift;
        TransitionTo(shift, 0f);
        EditorTouchScene();
    }

    [ContextMenu("Предпросмотр: Вечер")]
    public void PreviewEvening()
    {
        CurrentPhase = DayLoopManager.DayState.Evening;
        TransitionTo(evening, 0f);
        EditorTouchScene();
    }

    [ContextMenu("Предпросмотр: Ночь")]
    public void PreviewNight()
    {
        CurrentPhase = DayLoopManager.DayState.NightTransition;
        TransitionTo(night, 0f);
        EditorTouchScene();
    }

    [ContextMenu("Сохранить текущий вид как пресет 'Ночь'")]
    public void CaptureCurrentAsNight()
    {
        night = Capture();
        night.label = "Ночь";
    }

    private static void EditorTouchScene()
    {
#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene());
#endif
    }

    private PhasePreset GetPreset(DayLoopManager.DayState state)
    {
        switch (state)
        {
            case DayLoopManager.DayState.Morning:
                return morning;
            case DayLoopManager.DayState.WorkShift:
                return shift;
            case DayLoopManager.DayState.Evening:
                return evening;
            default:
                return night;
        }
    }

    /// <summary>Снимок текущих настроек сцены.</summary>
    private PhasePreset Capture()
    {
        PhasePreset p = new PhasePreset();
        if (sun != null)
        {
            p.sunColor = sun.color;
            p.sunIntensity = sun.intensity;
            p.sunEuler = sun.transform.eulerAngles;
            p.shadowStrength = sun.shadowStrength;
        }

        p.ambientSky = RenderSettings.ambientSkyColor;
        p.ambientEquator = RenderSettings.ambientEquatorColor;
        p.ambientGround = RenderSettings.ambientGroundColor;
        p.ambientIntensity = RenderSettings.ambientIntensity;
        p.fogColor = RenderSettings.fogColor;
        p.fogDensity = RenderSettings.fogDensity;

        Material sky = skyInstance != null ? skyInstance : RenderSettings.skybox;
        if (sky != null)
        {
            if (sky.HasProperty("_MainTex"))
            {
                p.skyTexture = sky.GetTexture("_MainTex");
            }

            if (sky.HasProperty("_Exposure"))
            {
                p.skyExposure = sky.GetFloat("_Exposure");
            }

            if (sky.HasProperty("_Tint"))
            {
                p.skyTint = sky.GetColor("_Tint");
            }
        }

        if (targetCamera != null)
        {
            p.cameraBackground = targetCamera.backgroundColor;
        }

        p.stationLights = appliedStationLevel;

        return p;
    }

    private void SnapTo(PhasePreset preset, bool force = false)
    {
        if (preset == null)
        {
            return;
        }

        from = null;
        to = preset;
        blend = 1f;

        if (force || InStationScene)
        {
            Apply(preset, preset, 1f);
        }
    }

    private void Apply(PhasePreset a, PhasePreset b, float t)
    {
        if (sun == null)
        {
            sun = FindSun();
        }

        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (sun != null)
        {
            sun.color = Color.Lerp(a.sunColor, b.sunColor, t);
            sun.intensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
            sun.shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, t);
            sun.transform.rotation = Quaternion.Euler(
                Mathf.LerpAngle(a.sunEuler.x, b.sunEuler.x, t),
                Mathf.LerpAngle(a.sunEuler.y, b.sunEuler.y, t),
                Mathf.LerpAngle(a.sunEuler.z, b.sunEuler.z, t));
        }

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Color.Lerp(a.ambientSky, b.ambientSky, t);
        RenderSettings.ambientEquatorColor = Color.Lerp(a.ambientEquator, b.ambientEquator, t);
        RenderSettings.ambientGroundColor = Color.Lerp(a.ambientGround, b.ambientGround, t);
        RenderSettings.ambientIntensity = Mathf.Lerp(a.ambientIntensity, b.ambientIntensity, t);
        RenderSettings.fogColor = Color.Lerp(a.fogColor, b.fogColor, t);
        RenderSettings.fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t);

        Material sky = skyInstance != null ? skyInstance : RenderSettings.skybox;
        if (sky != null)
        {
            // Небо меняется в середине перехода (кроссфейд невозможен на одном скайбоксе).
            Texture tex = t < 0.5f ? a.skyTexture : b.skyTexture;
            if (tex != null && sky.HasProperty("_MainTex"))
            {
                sky.SetTexture("_MainTex", tex);
            }

            if (sky.HasProperty("_Exposure"))
            {
                sky.SetFloat("_Exposure", Mathf.Lerp(a.skyExposure, b.skyExposure, t));
            }

            if (sky.HasProperty("_Tint"))
            {
                sky.SetColor("_Tint", Color.Lerp(a.skyTint, b.skyTint, t));
            }

            RenderSettings.skybox = sky;
        }

        if (targetCamera != null)
        {
            targetCamera.backgroundColor = Color.Lerp(a.cameraBackground, b.cameraBackground, t);
        }

        // Свет заправки: днём и утром выключен, вечером и ночью — на полную.
        float stationLevel = Mathf.Lerp(a.stationLights, b.stationLights, t);
        ApplyStationLights(stationLevel);

        // Запоминаем итоговый вид, чтобы восстановить его после возврата из интерьера.
        if (t >= 0.999f)
        {
            liveLook = Capture();
            hasLiveLook = true;
        }
    }

    private void ApplyStationLights(float level)
    {
        appliedStationLevel = level;
        bool on = level > 0.01f;

        // Кэш мог не собраться в редакторе/после смены сцен — пробуем ещё раз.
        if (stationLamps.Length == 0)
        {
            CacheStationLights();
        }

        for (int i = 0; i < stationLamps.Length; i++)
        {
            Light light = stationLamps[i];
            if (light == null)
            {
                continue;
            }

            light.enabled = on;
        }

        for (int i = 0; i < stationGlow.Length; i++)
        {
            GameObject glow = stationGlow[i];
            if (glow != null && glow.activeSelf != on)
            {
                glow.SetActive(on);
            }
        }
    }
}
