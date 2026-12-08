using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Освещение StationMain по фазам <see cref="DayLoopManager"/>: Утро → День → Вечер → Ночь.
/// Солнце, небо и туман меняются плавно, а лампы переключаются при смене фазы.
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

        [Tooltip("0 — лампы выключены, 1 — включены с началом фазы.")]
        public float stationLights;

        [Tooltip("Яркость комнатных ламп (0 — выключены, 1 — как в сцене). Для интерьеров.")]
        public float roomLightLevel = 1f;

        [Tooltip("Горит ли лампа на письменном столе в этой фазе.")]
        public bool deskLamp = true;
    }

    [Header("Источники")]
    [SerializeField] private Light sun;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Material skyboxTemplate;

    [Header("Комнатные лампы")]
    [Tooltip("Светильники интерьера, яркость которых масштабируется по фазе (roomLightLevel).")]
    [SerializeField] private Light[] roomLights = new Light[0];

    [Tooltip("Базовые яркости ламп (заполняются один раз и сохраняются в сцене).")]
    [SerializeField] private float[] roomLightBase = new float[0];

    [Header("Лампа на столе")]
    [Tooltip("Лампа на письменном столе; включается/выключается отдельно в каждой фазе (галочка в пресете).")]
    [SerializeField] private Light deskLamp;

    [Header("Сцена улицы")]
    [Tooltip("Освещение применяется только в этой сцене. Для интерьера добавь GameSystems с этим компонентом в сцену интерьера и укажи её имя.")]
    [SerializeField] private string targetSceneName = "StationMain";

    [Header("Переход")]
    [Tooltip("Сколько секунд длится плавная смена освещения между фазами.")]
    [SerializeField] private float transitionSeconds = 8f;

    [Header("Пресеты фаз")]
    [SerializeField] private PhasePreset morning = new PhasePreset
    {
        label = "Утро",
        sunColor = new Color(1f, 0.85f, 0.72f),
        sunIntensity = 1.45f,
        sunEuler = new Vector3(20f, 135f, 0f),
        shadowStrength = 0.45f,
        ambientSky = new Color(0.52f, 0.56f, 0.66f),
        ambientEquator = new Color(0.49f, 0.51f, 0.58f),
        ambientGround = new Color(0.31f, 0.33f, 0.39f),
        fogColor = new Color(0.62f, 0.64f, 0.71f),
        fogDensity = 0.0038f,
        skyExposure = 0.85f,
        skyTint = Color.white,
        cameraBackground = new Color(0.45f, 0.50f, 0.58f),
        stationLights = 0f
    };

    [SerializeField] private PhasePreset shift = new PhasePreset
    {
        label = "День",
        sunColor = new Color(0.95f, 0.96f, 0.98f),
        sunIntensity = 1.95f,
        sunEuler = new Vector3(55f, 190f, 0f),
        shadowStrength = 0.55f,
        ambientSky = new Color(0.68f, 0.73f, 0.82f),
        ambientEquator = new Color(0.61f, 0.65f, 0.72f),
        ambientGround = new Color(0.39f, 0.43f, 0.49f),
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
        sunColor = new Color(1f, 0.68f, 0.46f),
        sunIntensity = 0.83f,
        sunEuler = new Vector3(14f, 235f, 0f),
        shadowStrength = 0.4f,
        ambientSky = new Color(0.44f, 0.43f, 0.57f),
        ambientEquator = new Color(0.45f, 0.41f, 0.46f),
        ambientGround = new Color(0.28f, 0.27f, 0.33f),
        fogColor = new Color(0.44f, 0.35f, 0.40f),
        fogDensity = 0.003f,
        skyExposure = 0.86f,
        skyTint = Color.white,
        cameraBackground = new Color(0.26f, 0.19f, 0.19f),
        stationLights = 1f
    };

    [SerializeField] private PhasePreset night = new PhasePreset
    {
        label = "Ночь",
        sunColor = new Color(0.58f, 0.72f, 1f),
        sunIntensity = 0.32f,
        sunEuler = new Vector3(42f, 197f, 0f),
        shadowStrength = 0.25f,
        ambientSky = new Color(0.29f, 0.37f, 0.53f),
        ambientEquator = new Color(0.30f, 0.36f, 0.47f),
        ambientGround = new Color(0.19f, 0.23f, 0.33f),
        fogColor = new Color(0.105f, 0.125f, 0.165f),
        fogDensity = 0.0028f,
        skyExposure = 1f,
        skyTint = new Color(0.9f, 0.9f, 0.9f),
        cameraBackground = new Color(0.075f, 0.089f, 0.12f),
        stationLights = 1f
    };

    private DayLoopManager dayLoop;
    private Material skyInstance;
    private Texture defaultSkyTexture;
    private PhasePreset from;
    private PhasePreset to;

    private Light[] stationLamps = new Light[0];
    private GameObject[] stationGlow = new GameObject[0];
    private float[] roomBaseIntensity = new float[0];
    private float lastRoomLevel;
    private bool roomLightsApplied;
    private float blend = 1f;
    private float blendDuration;
    private bool initialised;

    public DayLoopManager.DayState CurrentPhase { get; private set; } = DayLoopManager.DayState.Morning;

    private bool InTargetScene
    {
        get
        {
            if (string.IsNullOrEmpty(targetSceneName))
            {
                return true;
            }

            return SceneManager.GetActiveScene().name == targetSceneName;
        }
    }

    private void Start()
    {
        Initialise();
        CurrentPhase = ResolvePhase();
        SnapTo(GetPreset(CurrentPhase));
    }

    /// <summary>
    /// Фаза дня из живого менеджера, а если его в сцене нет (комната без GameSystems,
    /// старт «Продолжить» сразу в интерьере) — из отложенного сохранения. Иначе свет
    /// в комнате оставался бы утренним до выхода на улицу.
    /// </summary>
    private DayLoopManager.DayState ResolvePhase()
    {
        if (dayLoop != null)
        {
            CurrentPhase = dayLoop.CurrentState;
            return CurrentPhase;
        }

        SaveData pending = SaveService.Pending;
        if (pending != null)
        {
            CurrentPhase = (DayLoopManager.DayState)Mathf.Clamp(
                pending.phase, 0, (int)DayLoopManager.DayState.NightTransition);
        }

        return CurrentPhase;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;

        if (dayLoop != null)
        {
            dayLoop.PhaseChanged -= OnPhaseChanged;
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

        dayLoop = DayLoopManager.Instance != null ? DayLoopManager.Instance : FindFirstObjectByType<DayLoopManager>();
        if (dayLoop != null)
        {
            dayLoop.PhaseChanged += OnPhaseChanged;
        }

        if (InTargetScene)
        {
            BindStationScene();
        }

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
                if (found[i].name.StartsWith("CanopyLamp_", StringComparison.Ordinal))
                {
                    lamps.Add(found[i]);
                }
            }

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i].name.StartsWith("LampCone_", StringComparison.Ordinal))
                {
                    glow.Add(transforms[i].gameObject);
                }
            }
        }

        stationLamps = lamps.ToArray();
        stationGlow = glow.ToArray();
        CacheRoomLights();
    }

    /// <summary>
    /// Запоминает исходные яркости комнатных ламп, чтобы масштабировать их по фазе.
    /// </summary>
    private void CacheRoomLights()
    {
        if (roomLights == null || roomLights.Length == 0)
        {
            roomBaseIntensity = new float[0];
            return;
        }

        if (roomLightBase == null)
        {
            roomLightBase = new float[0];
        }

        if (roomLightBase.Length != roomLights.Length)
        {
            float[] old = roomLightBase;
            roomLightBase = new float[roomLights.Length];
            for (int i = 0; i < roomLights.Length; i++)
            {
                if (i < old.Length && old[i] > 0f)
                {
                    roomLightBase[i] = old[i];
                }
                else
                {
                    roomLightBase[i] = roomLights[i] != null ? roomLights[i].intensity : 0f;
                }
            }
        }

        roomBaseIntensity = roomLightBase;
    }

    /// <summary>
    /// Масштабирует яркость комнатных ламп интерьера по уровню фазы.
    /// </summary>
    private void ApplyRoomLights(float level)
    {
        if (roomLights == null || roomLights.Length == 0)
        {
            return;
        }

        if (roomBaseIntensity == null || roomBaseIntensity.Length != roomLights.Length)
        {
            CacheRoomLights();
        }

        bool on = level > 0.01f;
        float k = Mathf.Max(0f, level);

        for (int i = 0; i < roomLights.Length; i++)
        {
            Light light = roomLights[i];
            if (light == null || light == deskLamp)
            {
                continue;
            }

            light.enabled = on;
            light.intensity = roomBaseIntensity[i] * k;
        }

        lastRoomLevel = level;
        roomLightsApplied = true;
    }

    /// <summary>
    /// Лампа на столе: в каждой фазе своя галочка, в переходе переключается на середине.
    /// </summary>
    private void ApplyDeskLamp(bool on, float roomLevel)
    {
        if (deskLamp == null)
        {
            return;
        }

        int index = System.Array.IndexOf(roomLights, deskLamp);
        float baseIntensity = index >= 0 && index < roomBaseIntensity.Length
            ? roomBaseIntensity[index]
            : deskLamp.intensity;

        deskLamp.intensity = baseIntensity * Mathf.Max(0f, roomLevel);
        deskLamp.enabled = on && roomLevel > 0.01f;
    }

    private void OnValidate()
    {
        if (deskLamp == null || !roomLightsApplied)
        {
            return;
        }

        if (Application.isPlaying)
        {
            return;
        }

        // В редакторе применяем галочку пресета, который сейчас показан в сцене.
        PhasePreset preset = to != null ? to : GetPreset(CurrentPhase);
        if (preset != null)
        {
            ApplyDeskLamp(preset.deskLamp, lastRoomLevel);
        }
    }

    /// <summary>
    /// При возврате на станцию восстанавливаем вид, включая незавершённый переход.
    /// </summary>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!string.IsNullOrEmpty(targetSceneName) && scene.name != targetSceneName)
        {
            return;
        }

        BindStationScene();
        PhasePreset target = to ?? GetPreset(CurrentPhase);
        Apply(from ?? target, target, Mathf.SmoothStep(0f, 1f, blend));
        ApplyStationLights(target.stationLights);
    }

    private void BindStationScene()
    {
        if (sun == null)
        {
            sun = RenderSettings.sun;
        }

        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (skyInstance == null && skyboxTemplate != null)
        {
            skyInstance = new Material(skyboxTemplate) { name = "M_Env_Sky_Runtime" };
            if (skyboxTemplate.HasProperty("_MainTex"))
            {
                defaultSkyTexture = skyboxTemplate.GetTexture("_MainTex");
            }
        }

        CacheStationLights();
    }

    private void OnPhaseChanged(int day, DayLoopManager.DayState state)
    {
        CurrentPhase = state;
        // Сразу после загрузки сцены (продолжение игры) свет ставим мгновенно —
        // иначе первые секунды показывается фаза из сцены, а не сохранённая.
        float seconds = Time.timeSinceLevelLoad < 1.5f ? 0f : -1f;
        TransitionTo(GetPreset(state), seconds);
    }

    private void Update()
    {
        if (blend >= 1f || from == null || to == null)
        {
            return;
        }

        if (!InTargetScene)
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

        if (seconds <= 0.001f || !InTargetScene)
        {
            SnapTo(preset);
            return;
        }

        from = Capture();
        to = preset;
        blend = 0f;
        blendDuration = Mathf.Max(0.01f, seconds);
        ApplyStationLights(preset.stationLights);
    }

    [ContextMenu("Предпросмотр: Утро")]
    public void PreviewMorning()
    {
        CurrentPhase = DayLoopManager.DayState.Morning;
        TransitionTo(morning, 0f);
        EditorTouchScene();
    }

    [ContextMenu("Предпросмотр: День")]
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
        Initialise();
        night = Capture();
        night.label = "Ночь";
    }

    private static void EditorTouchScene()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }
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

        Material sky = skyInstance != null ? skyInstance : (skyboxTemplate != null ? RenderSettings.skybox : null);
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

        p.stationLights = to?.stationLights ?? 0f;
        p.deskLamp = deskLamp == null || deskLamp.enabled;

        return p;
    }

    private void SnapTo(PhasePreset preset)
    {
        if (preset == null)
        {
            return;
        }

        from = null;
        to = preset;
        blend = 1f;

        if (InTargetScene)
        {
            Apply(preset, preset, 1f);
            ApplyStationLights(preset.stationLights);
        }
    }

    private void Apply(PhasePreset a, PhasePreset b, float t)
    {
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

        bool managesSky = skyInstance != null || skyboxTemplate != null;
        Material sky = skyInstance != null ? skyInstance : (managesSky ? RenderSettings.skybox : null);
        if (sky != null)
        {
            // Небо меняется в середине перехода (кроссфейд невозможен на одном скайбоксе).
            Texture tex = t < 0.5f ? a.skyTexture : b.skyTexture;
            if (sky.HasProperty("_MainTex"))
            {
                sky.SetTexture("_MainTex", tex != null ? tex : defaultSkyTexture);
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

        float roomLevel = Mathf.Lerp(a.roomLightLevel, b.roomLightLevel, t);
        ApplyRoomLights(roomLevel);
        ApplyDeskLamp(t < 0.5f ? a.deskLamp : b.deskLamp, roomLevel);

        if (!Application.isPlaying)
        {
            DynamicGI.UpdateEnvironment();
        }
    }

    private void ApplyStationLights(float level)
    {
        bool on = level > 0.01f;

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
