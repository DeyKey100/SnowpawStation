using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Чёрный экран с надписью «Загрузка» на время асинхронной смены сцены.
/// Объект создаётся кодом и не уничтожается при загрузке сцены.
/// </summary>
public class SceneLoadingScreen : MonoBehaviour
{
    public static bool IsLoading { get; private set; }

    /// <summary>
    /// Экран загрузки перекрывает кадр: true от начала загрузки и до конца затемнения включительно.
    /// Интерфейс сцены пока не рисуется, иначе он проступает через затемнение.
    /// </summary>
    public static bool IsCoveringScreen { get; private set; }

    private const float FadeInDuration = 0.15f;
    private const float FadeOutDuration = 0.25f;
    private const float MinimumVisibleDuration = 0.5f;
    private const float ProgressCap = 0.9f;

    /// <summary>Живой экран (он же будущий экран загрузки), чтобы затемнение и загрузка шли одним объектом.</summary>
    private static SceneLoadingScreen active;

    private float screenAlpha;
    private float progress;
    private bool failed;
    private Texture2D blackTexture;
    private Texture2D barBackground;
    private Texture2D barFill;

    private readonly struct SceneFacingKey : System.IEquatable<SceneFacingKey>
    {
        public readonly string SceneName;
        public readonly string ZoneKey;

        public SceneFacingKey(string sceneName, string zoneKey)
        {
            SceneName = sceneName ?? string.Empty;
            ZoneKey = zoneKey ?? string.Empty;
        }

        public bool Equals(SceneFacingKey other) =>
            string.Equals(SceneName, other.SceneName, System.StringComparison.Ordinal) &&
            string.Equals(ZoneKey, other.ZoneKey, System.StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is SceneFacingKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = System.StringComparer.Ordinal.GetHashCode(SceneName);
                return (hash * 397) ^ System.StringComparer.Ordinal.GetHashCode(ZoneKey);
            }
        }
    }

    /// <summary>
    /// Куда смотрела камера в каждой зоне каждой сцены на момент ухода из неё.
    /// Нужно, чтобы после возврата камера стояла так же, как до входа,
    /// не смешивая ракурсы разных изолированных зон одной сцены.
    /// </summary>
    private static readonly Dictionary<SceneFacingKey, StarterAssets.FirstPersonController.CameraFacing> SavedFacings
        = new Dictionary<SceneFacingKey, StarterAssets.FirstPersonController.CameraFacing>();

    private static string activeZoneKey = string.Empty;

    public static void ClearSavedFacings()
    {
        SavedFacings.Clear();
        activeZoneKey = string.Empty;
    }

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsLoading = false;
        IsCoveringScreen = false;
        active = null;
        activeZoneKey = string.Empty;
        SavedFacings.Clear();
    }

    /// <summary>
    /// Мягко уводит кадр в чёрное, ничего не загружая. Меню пользуется этим, чтобы
    /// страница дневника оставалась видимой до конца затемнения, а подмена модели
    /// и смена сцены прошли уже под занавесом.
    /// </summary>
    public static IEnumerator Cover(float duration)
    {
        SceneLoadingScreen screen = EnsureScreen();
        IsCoveringScreen = true;
        screen.progress = 0f;
        yield return screen.FadeTo(1f, duration);
    }

    /// <summary>Единственный экран на всю сессию: затемнение меню и загрузка не дублируются.</summary>
    private static SceneLoadingScreen EnsureScreen()
    {
        if (active != null)
        {
            return active;
        }

        GameObject host = new GameObject("SceneLoadingScreen");
        DontDestroyOnLoad(host);
        active = host.AddComponent<SceneLoadingScreen>();
        return active;
    }

    /// <summary>
    /// Загружает сцену под чёрным экраном. Повторные вызовы во время загрузки игнорируются.
    /// </summary>
    public static void Load(string sceneName)
    {
        Load(sceneName, false, Vector3.zero, 0f, null);
    }

    /// <summary>
    /// Загружает сцену под чёрным экраном с применением заданного пресета камеры.
    /// </summary>
    public static void Load(string sceneName, CameraZonePreset cameraPreset)
    {
        Load(sceneName, false, Vector3.zero, 0f, cameraPreset);
    }

    /// <summary>
    /// Загружает сцену под чёрным экраном и переносит игрока в заданную точку.
    /// </summary>
    public static void Load(string sceneName, Vector3 spawnPosition, float spawnYaw)
    {
        Load(sceneName, true, spawnPosition, spawnYaw, null);
    }

    /// <summary>
    /// Загружает сцену под чёрным экраном, переносит игрока в точку и применяет пресет камеры.
    /// </summary>
    public static void Load(string sceneName, Vector3 spawnPosition, float spawnYaw, CameraZonePreset cameraPreset)
    {
        Load(sceneName, true, spawnPosition, spawnYaw, cameraPreset);
    }

    private static void Load(
        string sceneName,
        bool movePlayer,
        Vector3 spawnPosition,
        float spawnYaw,
        CameraZonePreset cameraPreset)
    {
        if (IsLoading)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(sceneName))
        {
            Debug.LogError("SceneLoadingScreen: не задано имя сцены.");
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"SceneLoadingScreen: сцена '{sceneName}' не добавлена в Build Settings.");
            return;
        }

        IsLoading = true;
        IsCoveringScreen = true;

        RememberCameraFacing();

        SceneLoadingScreen screen = EnsureScreen();
        screen.StartCoroutine(screen.LoadRoutine(sceneName, movePlayer, spawnPosition, spawnYaw, cameraPreset));
    }

    private void Awake()
    {
        active = this;
        blackTexture = MakeSolidTexture(Color.black);
        barBackground = MakeSolidTexture(new Color(1f, 1f, 1f, 0.18f));
        barFill = MakeSolidTexture(Color.white);
    }

    private void OnDestroy()
    {
        if (active == this)
        {
            active = null;
        }

        // Страховка: если объект сняли посреди загрузки (выход из Play Mode, ошибка),
        // интерфейс не должен остаться скрытым навсегда.
        IsCoveringScreen = false;

        if (blackTexture != null) Destroy(blackTexture);
        if (barBackground != null) Destroy(barBackground);
        if (barFill != null) Destroy(barFill);
    }

    private IEnumerator LoadRoutine(
        string sceneName,
        bool movePlayer,
        Vector3 spawnPosition,
        float spawnYaw,
        CameraZonePreset cameraPreset)
    {
        yield return FadeTo(1f, FadeInDuration);

        AsyncOperation operation = null;
        try
        {
            operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        }
        catch (System.Exception exception)
        {
            Debug.LogError($"SceneLoadingScreen: не удалось загрузить сцену '{sceneName}'. {exception.Message}");
        }

        if (operation == null)
        {
            yield return ShowFailure();
            yield break;
        }

        operation.allowSceneActivation = false;

        float visibleTime = 0f;
        while (operation.progress < ProgressCap)
        {
            progress = Mathf.Clamp01(operation.progress / ProgressCap);
            visibleTime += Time.unscaledDeltaTime;
            yield return null;
        }

        progress = 1f;

        while (visibleTime < MinimumVisibleDuration)
        {
            visibleTime += Time.unscaledDeltaTime;
            yield return null;
        }

        operation.allowSceneActivation = true;

        while (!operation.isDone)
        {
            yield return null;
        }

        if (movePlayer)
        {
            MovePlayer(sceneName, spawnPosition, spawnYaw, cameraPreset);
        }
        else
        {
            ApplySceneCameraPreset(ResolveThirdPersonCamera(null), cameraPreset);
        }

        // Дать новой сцене отрисовать первый кадр под чёрным экраном.
        yield return null;

        // Wait for the car shader warmup while the screen is still black.
        yield return Snowpaw.Service.CarSpawnWarmup.WaitForWarm();

        IsLoading = false;
        yield return FadeTo(0f, FadeOutDuration);

        IsCoveringScreen = false;
        Destroy(gameObject);
    }

    private static void MovePlayer(
        string sceneName,
        Vector3 spawnPosition,
        float spawnYaw,
        CameraZonePreset cameraPreset)
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null)
        {
            activeZoneKey = ResolveZoneKey(null, cameraPreset);
            Debug.LogWarning("SceneLoadingScreen: игрок не найден, точка появления не применена.");
            return;
        }

        CharacterController controller = player.GetComponent<CharacterController>();
        bool controllerWasEnabled = controller != null && controller.enabled;

        if (controllerWasEnabled)
        {
            controller.enabled = false;
        }

        player.transform.SetPositionAndRotation(spawnPosition, Quaternion.Euler(0f, spawnYaw, 0f));

        StarterAssets.FirstPersonController controller3d = player.GetComponent<StarterAssets.FirstPersonController>();
        ThirdPersonCameraInput externalCamera = ResolveThirdPersonCamera(controller3d);
        ApplySceneCameraPreset(externalCamera, cameraPreset);

        if (controller3d != null)
        {
            // Если игрок уже был в этой зоне сцены, камера должна встать ровно так,
            // как он её оставил: сохраняем и восстанавливаем диагональ, смещение
            // внутри коридора и наклон. Иначе — разворот по точке спавна.
            SceneFacingKey key = new SceneFacingKey(sceneName, activeZoneKey);
            if (SavedFacings.TryGetValue(key, out StarterAssets.FirstPersonController.CameraFacing facing))
            {
                controller3d.ApplyFacing(facing);
                externalCamera?.Snap();
            }
            else
            {
                controller3d.SetFacingYaw(spawnYaw);
            }
        }

        if (controllerWasEnabled)
        {
            controller.enabled = true;
        }
    }

    private static ThirdPersonCameraInput ResolveThirdPersonCamera(StarterAssets.FirstPersonController controller3d)
    {
        if (controller3d != null && controller3d.ExternalCamera is ThirdPersonCameraInput external)
        {
            return external;
        }

        return FindAnyObjectByType<ThirdPersonCameraInput>(FindObjectsInactive.Exclude);
    }

    private static void ApplySceneCameraPreset(ThirdPersonCameraInput externalCamera, CameraZonePreset cameraPreset)
    {
        activeZoneKey = ResolveZoneKey(externalCamera, cameraPreset);
        if (externalCamera == null)
        {
            return;
        }

        if (cameraPreset != null)
        {
            externalCamera.ApplyPreset(cameraPreset, true);
        }
        else
        {
            externalCamera.ResetToDefault(true);
        }
    }

    private static string ResolveZoneKey(ThirdPersonCameraInput externalCamera, CameraZonePreset cameraPreset)
    {
        if (cameraPreset == null)
        {
            return string.Empty;
        }

        if (externalCamera != null && externalCamera.IsDefaultPreset(cameraPreset))
        {
            return string.Empty;
        }

        return cameraPreset.ZoneKey;
    }

    /// <summary>Запоминает текущее положение камеры для сцены, из которой уходим.</summary>
    private static void RememberCameraFacing()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null)
        {
            return;
        }

        StarterAssets.FirstPersonController controller3d = player.GetComponent<StarterAssets.FirstPersonController>();
        if (controller3d == null)
        {
            return;
        }

        string sceneName = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(sceneName))
        {
            return;
        }

        SavedFacings[new SceneFacingKey(sceneName, activeZoneKey)] = controller3d.CaptureFacing();
    }

    private IEnumerator ShowFailure()
    {
        failed = true;
        yield return new WaitForSecondsRealtime(2.5f);
        IsLoading = false;
        yield return FadeTo(0f, FadeOutDuration);
        IsCoveringScreen = false;
        Destroy(gameObject);
    }

    private IEnumerator FadeTo(float targetAlpha, float duration)
    {
        float startAlpha = screenAlpha;
        float elapsed = 0f;

        if (duration <= 0f)
        {
            screenAlpha = targetAlpha;
            yield break;
        }

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            // Плавное начало и конец: резкая вспышка чёрного на старте читается
            // как рывок, а ровный линейный ход — как «залипание».
            t = t * t * (3f - 2f * t);
            screenAlpha = Mathf.Lerp(startAlpha, targetAlpha, t);
            yield return null;
        }

        screenAlpha = targetAlpha;
    }

    private void OnGUI()
    {
        if (blackTexture == null || screenAlpha <= 0.001f)
        {
            return;
        }

        Color previousColor = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, screenAlpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), blackTexture, ScaleMode.StretchToFill);

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            font = UiTheme.Font,
            fontSize = 34,
            fontStyle = FontStyle.Bold,
            normal = { textColor = failed ? new Color(1f, 0.35f, 0.35f) : Color.white }
        };

        string title = failed ? "Не удалось загрузить сцену" : "Загрузка";
        Rect titleRect = new Rect(0f, Screen.height * 0.5f - 60f, Screen.width, 48f);
        GUI.Label(titleRect, title, titleStyle);

        if (failed)
        {
            GUI.color = previousColor;
            return;
        }

        float barWidth = Mathf.Min(360f, Screen.width - 80f);
        Rect barBackRect = new Rect(Screen.width * 0.5f - barWidth * 0.5f, Screen.height * 0.5f + 2f, barWidth, 8f);
        GUI.DrawTexture(barBackRect, barBackground, ScaleMode.StretchToFill);

        Rect barFillRect = new Rect(barBackRect.x, barBackRect.y, barWidth * progress, barBackRect.height);
        GUI.DrawTexture(barFillRect, barFill, ScaleMode.StretchToFill);

        GUIStyle percentStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            font = UiTheme.Font,
            fontSize = 18,
            normal = { textColor = new Color(1f, 1f, 1f, 0.75f) }
        };

        Rect percentRect = new Rect(0f, barBackRect.y + 18f, Screen.width, 24f);
        GUI.Label(percentRect, $"{Mathf.RoundToInt(progress * 100f)}%", percentStyle);

        GUI.color = previousColor;
    }

    private static Texture2D MakeSolidTexture(Color color)
    {
        Texture2D texture = new Texture2D(1, 1);
        texture.SetPixel(0, 0, color);
        texture.Apply();
        return texture;
    }
}
