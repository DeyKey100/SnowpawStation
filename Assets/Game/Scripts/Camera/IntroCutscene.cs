using System.Collections;
using System.Collections.Generic;
using System.Text;
using Unity.Cinemachine;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// КАТСЦЕНА: при первом запуске новой игры камера появляется высоко над началом
/// дороги и плавно пролетает к станции, до точки спавна игрока. Маршрут задают
/// дочерние точки (позиция + направление взгляда — синяя ось Z), их можно
/// двигать в редакторе: путь рисуется гизмо, проверка зазора — из контекстного меню.
///
/// Запуск: <see cref="RequestOnNextLoad"/> перед загрузкой станции (главное меню,
/// «Начать игру» без сохранений). Камера — временная CinemachineCamera с высоким
/// приоритетом: в конце её приоритет сбрасывается, и мозг Cinemachine плавно
/// смешивает пролёт с обычной камерой от третьего лица.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]
public sealed class IntroCutscene : MonoBehaviour
{
    private const string LockId = "IntroCutscene";
    private const int CutscenePriority = 1000;
    private const int SamplesPerSegment = 48;

    /// <summary>Катсцена идёт: HUD, подсказки и прицел не рисуются.</summary>
    public static bool IsPlaying { get; private set; }

    private static bool pending;

    /// <summary>Сыграть катсцену, как только загрузится сцена станции.</summary>
    public static void RequestOnNextLoad()
    {
        pending = true;
    }

    /// <summary>Перезагрузка домена выключена — сбрасываем статики вручную.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        pending = false;
        IsPlaying = false;
    }

    [Header("Маршрут")]
    [Tooltip("Точки пролёта по порядку. Позиция — путь камеры, синяя ось (forward) — куда она смотрит.")]
    [SerializeField] private List<Transform> waypoints = new List<Transform>();

    [Tooltip("Длительность самого пролёта, секунды.")]
    [SerializeField, Min(1f)] private float flightDuration = 13.5f;

    [Tooltip("Пауза на первом кадре после ухода загрузочного экрана.")]
    [SerializeField, Min(0f)] private float startHold = 0.8f;

    [Tooltip("Доля времени на плавный разгон.")]
    [SerializeField, Range(0f, 0.5f)] private float easeIn = 0.28f;

    [Tooltip("Доля времени на плавное торможение.")]
    [SerializeField, Range(0f, 0.5f)] private float easeOut = 0.38f;

    [SerializeField, Range(10f, 90f)] private float startFieldOfView = 46f;
    [SerializeField, Range(10f, 90f)] private float endFieldOfView = 55f;

    [Header("Переход к игре")]
    [Tooltip("Длительность смешивания пролёта с игровой камерой.")]
    [SerializeField, Min(0f)] private float blendToGameplay = 1.2f;

    [Tooltip("За сколько секунд до конца пролёта начинать смешивание (камера ещё движется — переход без остановки).")]
    [SerializeField, Min(0f)] private float handoffBeforeEnd = 1.0f;

    [Tooltip("Смешивание при пропуске катсцены.")]
    [SerializeField, Min(0f)] private float skipBlend = 1.0f;

    [Header("Кино")]
    [SerializeField] private bool letterbox = true;
    [SerializeField, Range(0f, 0.25f)] private float letterboxHeight = 0.1f;
    [SerializeField, Min(0.01f)] private float letterboxFade = 0.8f;
    [SerializeField] private bool allowSkip = true;

    [Header("Название игры")]
    [SerializeField] private bool showTitle = true;
    [SerializeField] private string titleText = "Snowpaw Station";
    [SerializeField, Min(0f)] private float titleDelay = 1.7f;
    [SerializeField, Min(0.1f)] private float titleFadeIn = 2.5f;
    [SerializeField, Min(0f)] private float titleHold = 3.0f;
    [SerializeField, Min(0.1f)] private float titleFadeOut = 2.5f;
    [SerializeField, Range(0.16f, 0.72f)] private float titleVerticalPosition = 0.28f;

    [Header("Отладка")]
    [Tooltip("Только в редакторе: играть катсцену, если Play Mode запущен прямо в этой сцене (без меню).")]
    [SerializeField] private bool previewWhenStartedHere;

    [Tooltip("Минимальный зазор до объектов при проверке маршрута, метры.")]
    [SerializeField, Min(0f)] private float validationClearance = 2.5f;

    private readonly List<float> arcLengths = new List<float>();
    private readonly List<float> arcParams = new List<float>();
    private Vector3[] points;
    private Vector3[] forwards;
    private float totalLength;

    private CinemachineCamera cutsceneCamera;
    private CinemachineBrain brain;
    private CinemachineBlendDefinition originalBlend;
    private CinemachineBlenderSettings originalCustomBlends;
    private Transform directCamera;
    private bool handedOff;
    private bool skipRequested;
    private float barsTarget;
    private float bars;
    private readonly IntroTitleOverlay titleOverlay = new IntroTitleOverlay();
    private float titleElapsed;
    private float titleEnvelope;
    private bool titleActive;

    private void Start()
    {
        bool preview = Application.isEditor && previewWhenStartedHere && !GameBoot.SessionStarted;
        if (!pending && !preview)
        {
            return;
        }

        pending = false;
        StartCoroutine(Play());
    }

    private void OnDestroy()
    {
        // Сцену выгрузили посреди пролёта (выход в меню из паузы) — не оставляем замков.
        if (IsPlaying)
        {
            Cleanup();
        }
        else
        {
            titleOverlay.Dispose();
        }
    }

    // ================= ПРОИГРЫВАНИЕ =================

    private IEnumerator Play()
    {
        if (!BuildPath())
        {
            Debug.LogWarning("[Snowpaw Station] Катсцена: в маршруте меньше двух точек — пропущена.", this);
            yield break;
        }

        IsPlaying = true;
        handedOff = false;
        skipRequested = false;
        PlayerControlLock.Add(LockId);
        InteractionLock.Add(LockId);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        Evaluate(0f, out Vector3 startPosition, out Quaternion startRotation);
        SetupCamera(startPosition, startRotation);
        barsTarget = 1f;
        bars = 1f;

        // Под загрузочным экраном камера уже стоит в начале маршрута.
        while (SceneLoadingScreen.IsCoveringScreen)
        {
            PlayerControlLock.Add(LockId);
            InteractionLock.Add(LockId);
            yield return null;
        }

        titleElapsed = 0f;
        titleEnvelope = 1f;
        titleActive = showTitle && !string.IsNullOrEmpty(titleText);

        // Вход в пролёт — «Cut» (выставлен в SetupCamera); плавное смешивание
        // включается только на выходе, в HandOff.
        float hold = 0f;
        while (hold < startHold && !skipRequested)
        {
            hold += Time.deltaTime;
            PlayerControlLock.Add(LockId);
            InteractionLock.Add(LockId);
            PollSkip(hold);
            yield return null;
        }

        float time = 0f;
        while (time < flightDuration && !skipRequested)
        {
            time += Time.deltaTime;
            float progress = SpeedProfile(time / flightDuration, easeIn, easeOut);
            Evaluate(progress * totalLength, out Vector3 position, out Quaternion rotation);
            float fov = Mathf.Lerp(startFieldOfView, endFieldOfView, progress);
            ApplyPose(position, rotation, fov);

            if (!handedOff && flightDuration - time <= handoffBeforeEnd)
            {
                HandOff(blendToGameplay);
            }

            if (!handedOff)
            {
                PlayerControlLock.Add(LockId);
                InteractionLock.Add(LockId);
            }

            PollSkip(startHold + time);
            yield return null;
        }

        if (!handedOff)
        {
            HandOff(skipRequested ? skipBlend : blendToGameplay);
        }

        // Ждём, пока мозг досмешает пролёт с игровой камерой.
        float wait = 0f;
        float limit = Mathf.Max(blendToGameplay, skipBlend) + 1f;
        yield return null;
        while (brain != null && brain.IsBlending && wait < limit)
        {
            wait += Time.deltaTime;
            yield return null;
        }

        Cleanup();
    }

    private Camera directUnityCamera;
    private Vector3 fallbackPosition;
    private Quaternion fallbackRotation;
    private float fallbackFov;

    private void SetupCamera(Vector3 position, Quaternion rotation)
    {
        Camera camera = Camera.main;
        brain = camera != null ? camera.GetComponent<CinemachineBrain>() : null;

        if (brain == null || !brain.isActiveAndEnabled)
        {
            // Без Cinemachine двигаем саму камеру; в конце она вернётся на место.
            brain = null;
            directUnityCamera = camera;
            directCamera = camera != null ? camera.transform : null;
            if (directCamera != null)
            {
                fallbackPosition = directCamera.position;
                fallbackRotation = directCamera.rotation;
                fallbackFov = directUnityCamera.fieldOfView;
                directCamera.SetPositionAndRotation(position, rotation);
                directUnityCamera.fieldOfView = startFieldOfView;
            }

            return;
        }

        originalBlend = brain.DefaultBlend;
        originalCustomBlends = brain.CustomBlends;
        brain.CustomBlends = null;
        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);

        GameObject host = new GameObject("IntroCutsceneCamera");
        host.transform.SetPositionAndRotation(position, rotation);
        cutsceneCamera = host.AddComponent<CinemachineCamera>();
        LensSettings lens = LensSettings.FromCamera(camera);
        lens.FieldOfView = startFieldOfView;
        cutsceneCamera.Lens = lens;
        cutsceneCamera.Priority = CutscenePriority;
    }

    private void ApplyPose(Vector3 position, Quaternion rotation, float fov)
    {
        if (cutsceneCamera != null)
        {
            cutsceneCamera.transform.SetPositionAndRotation(position, rotation);
            LensSettings lens = cutsceneCamera.Lens;
            lens.FieldOfView = fov;
            cutsceneCamera.Lens = lens;
        }
        else if (directCamera != null && !handedOff)
        {
            directCamera.SetPositionAndRotation(position, rotation);
            if (directUnityCamera != null)
            {
                directUnityCamera.fieldOfView = fov;
            }
        }
    }

    /// <summary>Отдаёт кадр игровой камере: снимает замок и роняет приоритет пролёта.</summary>
    private void HandOff(float blendTime)
    {
        if (handedOff)
        {
            return;
        }

        handedOff = true;
        barsTarget = 0f;

        if (brain != null)
        {
            brain.DefaultBlend = blendTime > 0.01f
                ? new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, blendTime)
                : new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
        }

        // Сначала снимаем полный замок: CameraZoneTrigger вернёт игровой камере её приоритет,
        // и мозг смешает пролёт именно с ней, а не с диалоговой. Движение остаётся
        // заблокированным через AddMoveOnly до завершения бленда.
        PlayerControlLock.Remove(LockId);
        PlayerControlLock.AddMoveOnly(LockId);

        if (cutsceneCamera != null)
        {
            cutsceneCamera.Priority = -CutscenePriority;
        }
        else if (directCamera != null)
        {
            directCamera.SetPositionAndRotation(fallbackPosition, fallbackRotation);
            if (directUnityCamera != null)
            {
                directUnityCamera.fieldOfView = fallbackFov;
            }
        }
    }

    private void Cleanup()
    {
        PlayerControlLock.Remove(LockId);
        PlayerControlLock.RemoveMoveOnly(LockId);
        InteractionLock.Remove(LockId);

        if (brain != null)
        {
            brain.DefaultBlend = originalBlend;
            brain.CustomBlends = originalCustomBlends;
        }

        if (cutsceneCamera != null)
        {
            Destroy(cutsceneCamera.gameObject);
            cutsceneCamera = null;
        }

        brain = null;
        directCamera = null;
        directUnityCamera = null;
        barsTarget = 0f;
        titleActive = false;
        titleEnvelope = 0f;
        titleOverlay.Dispose();
        IsPlaying = false;
    }

    private void PollSkip(float elapsed)
    {
        // Небольшая задержка: клик или Enter по пункту меню не должен сразу пропустить пролёт.
        if (!allowSkip || skipRequested || handedOff || elapsed < 0.6f || PauseMenu.IsPaused)
        {
            return;
        }

#if ENABLE_INPUT_SYSTEM
        bool pressed =
            (Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame ||
                                          Keyboard.current.enterKey.wasPressedThisFrame)) ||
            (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame ||
                                         Gamepad.current.startButton.wasPressedThisFrame));
#else
        bool pressed = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return);
#endif
        if (pressed)
        {
            skipRequested = true;
        }
    }

    private void Update()
    {
        bars = Mathf.MoveTowards(bars, barsTarget, Time.unscaledDeltaTime / letterboxFade);

        if (IsPlaying && titleActive)
        {
            titleElapsed += Time.deltaTime;
            if (handedOff || skipRequested)
            {
                titleEnvelope = Mathf.MoveTowards(titleEnvelope, 0f, Time.deltaTime / 0.65f);
            }
        }
    }

    private void OnGUI()
    {
        bool drawBars = letterbox && bars > 0.001f;
        bool drawTitle = titleActive && titleEnvelope > 0.001f && !SceneLoadingScreen.IsCoveringScreen && !PauseMenu.IsPaused;
        if (!drawBars && !drawTitle)
        {
            return;
        }

        // Глубже остальных IMGUI-слоёв: загрузочный экран и пауза ложатся поверх полос и титров.
        GUI.depth = 10;

        if (drawTitle)
        {
            IntroTitleOverlay.Sample sample = IntroTitleOverlay.Evaluate(
                titleElapsed, titleDelay, titleFadeIn, titleHold, titleFadeOut);
            float smoothedEnvelope = titleEnvelope * titleEnvelope * (3f - 2f * titleEnvelope);
            titleOverlay.Draw(titleText, sample, smoothedEnvelope, titleVerticalPosition);
        }

        if (!drawBars)
        {
            return;
        }

        float eased = bars * bars * (3f - 2f * bars);
        float height = Mathf.Round(Screen.height * letterboxHeight * eased);
        Color previous = GUI.color;
        GUI.color = Color.black;
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(0f, Screen.height - height, Screen.width, height), Texture2D.whiteTexture);
        GUI.color = previous;

        if (allowSkip && IsPlaying && !handedOff && !SceneLoadingScreen.IsCoveringScreen && !PauseMenu.IsPaused)
        {
            float s = UiTheme.Scale;
            GUIStyle hint = UiTheme.Label(14f, new Color(1f, 1f, 1f, 0.45f * eased), FontStyle.Normal, TextAnchor.MiddleRight);
            GUI.Label(new Rect(0f, Screen.height - height, Screen.width - 24f * s, height), "Пробел — пропустить", hint);
        }
    }

    // ================= МАРШРУТ =================

    [ContextMenu("Собрать точки из дочерних")]
    public void CollectChildWaypoints()
    {
        waypoints.Clear();
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child != null && child.gameObject.activeSelf)
            {
                waypoints.Add(child);
            }
        }
    }

    private bool BuildPath()
    {
        List<Transform> valid = new List<Transform>();
        foreach (Transform waypoint in waypoints)
        {
            if (waypoint != null)
            {
                valid.Add(waypoint);
            }
        }

        if (valid.Count < 2)
        {
            valid.Clear();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child != null && child.gameObject.activeSelf)
                {
                    valid.Add(child);
                }
            }
        }

        if (valid.Count < 2)
        {
            return false;
        }

        points = new Vector3[valid.Count];
        forwards = new Vector3[valid.Count];
        for (int i = 0; i < valid.Count; i++)
        {
            points[i] = valid[i].position;
            forwards[i] = valid[i].forward;
        }

        arcLengths.Clear();
        arcParams.Clear();
        totalLength = 0f;

        int segments = points.Length - 1;
        Vector3 previous = points[0];
        arcLengths.Add(0f);
        arcParams.Add(0f);
        for (int segment = 0; segment < segments; segment++)
        {
            for (int step = 1; step <= SamplesPerSegment; step++)
            {
                float t = step / (float)SamplesPerSegment;
                Vector3 point = PositionAt(segment, t);
                totalLength += Vector3.Distance(previous, point);
                previous = point;
                arcLengths.Add(totalLength);
                arcParams.Add(segment + t);
            }
        }

        return totalLength > 0.01f;
    }

    /// <summary>Поза камеры на заданном расстоянии вдоль маршрута.</summary>
    private void Evaluate(float distance, out Vector3 position, out Quaternion rotation)
    {
        float param = ParamAtDistance(distance);
        int segment = Mathf.Min(Mathf.FloorToInt(param), points.Length - 2);
        float t = Mathf.Clamp01(param - segment);

        position = PositionAt(segment, t);

        Vector3 forward = CatmullRom(
            Get(forwards, segment - 1, true), forwards[segment], forwards[segment + 1], Get(forwards, segment + 2, true),
            t, 0f);
        if (forward.sqrMagnitude < 1e-6f)
        {
            forward = forwards[segment];
        }

        forward.Normalize();
        // Горизонт ровный: без крена, как на операторском кране.
        Vector3 up = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.995f ? Vector3.forward : Vector3.up;
        rotation = Quaternion.LookRotation(forward, up);
    }

    private Vector3 PositionAt(int segment, float t)
    {
        return CatmullRom(
            Get(points, segment - 1, false), points[segment], points[segment + 1], Get(points, segment + 2, false),
            t, 0.5f);
    }

    /// <summary>Точка по индексу; за краями — отражение соседней, чтобы кривая не разворачивалась.</summary>
    private static Vector3 Get(Vector3[] array, int index, bool direction)
    {
        if (index < 0)
        {
            return direction ? array[0] : 2f * array[0] - array[1];
        }

        int last = array.Length - 1;
        if (index > last)
        {
            return direction ? array[last] : 2f * array[last] - array[last - 1];
        }

        return array[index];
    }

    private float ParamAtDistance(float distance)
    {
        if (distance <= 0f)
        {
            return 0f;
        }

        if (distance >= totalLength)
        {
            return arcParams[arcParams.Count - 1];
        }

        int low = 0;
        int high = arcLengths.Count - 1;
        while (high - low > 1)
        {
            int mid = (low + high) / 2;
            if (arcLengths[mid] < distance)
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        float span = arcLengths[high] - arcLengths[low];
        float k = span > 1e-5f ? (distance - arcLengths[low]) / span : 0f;
        return Mathf.Lerp(arcParams[low], arcParams[high], k);
    }

    /// <summary>
    /// Catmull-Rom (alpha 0.5 — центрипетальный, без петель и выбросов; 0 — равномерный).
    /// </summary>
    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t, float alpha)
    {
        float t0 = 0f;
        float t1 = t0 + Knot(p0, p1, alpha);
        float t2 = t1 + Knot(p1, p2, alpha);
        float t3 = t2 + Knot(p2, p3, alpha);
        float u = Mathf.Lerp(t1, t2, t);

        Vector3 a1 = Blend(p0, p1, t0, t1, u);
        Vector3 a2 = Blend(p1, p2, t1, t2, u);
        Vector3 a3 = Blend(p2, p3, t2, t3, u);
        Vector3 b1 = Blend(a1, a2, t0, t2, u);
        Vector3 b2 = Blend(a2, a3, t1, t3, u);
        return Blend(b1, b2, t1, t2, u);
    }

    private static float Knot(Vector3 a, Vector3 b, float alpha)
    {
        return Mathf.Max(Mathf.Pow((b - a).sqrMagnitude, alpha * 0.5f), 1e-4f);
    }

    private static Vector3 Blend(Vector3 a, Vector3 b, float ta, float tb, float t)
    {
        float span = tb - ta;
        return (tb - t) / span * a + (t - ta) / span * b;
    }

    /// <summary>
    /// Доля пройденного пути: плавный (косинусный) разгон, ровный ход, плавное торможение.
    /// </summary>
    private static float SpeedProfile(float u, float rampIn, float rampOut)
    {
        u = Mathf.Clamp01(u);
        float total = 1f - 0.5f * (rampIn + rampOut);
        float distance;

        if (rampIn > 1e-4f && u < rampIn)
        {
            distance = u * 0.5f - rampIn / (2f * Mathf.PI) * Mathf.Sin(Mathf.PI * u / rampIn);
        }
        else if (u <= 1f - rampOut || rampOut <= 1e-4f)
        {
            distance = rampIn * 0.5f + (u - rampIn);
        }
        else
        {
            float remaining = 1f - u;
            float tail = remaining * 0.5f - rampOut / (2f * Mathf.PI) * Mathf.Sin(Mathf.PI * remaining / rampOut);
            distance = total - tail;
        }

        return Mathf.Clamp01(distance / total);
    }

    // ================= РЕДАКТОР =================

    /// <summary>
    /// Проверяет, что путь камеры не задевает объекты: в каждой точке через 0.25 м
    /// ищет рендеры и коллайдеры на пути, возвращая минимальный зазор и пересечения.
    /// </summary>
    [ContextMenu("Проверить маршрут")]
    public string ValidatePath()
    {
        if (!BuildPath())
        {
            return "Маршрут пуст: нужно минимум две точки.";
        }

        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        Dictionary<string, float> hits = new Dictionary<string, float>();
        float lowestClearance = float.MaxValue;
        string lowestName = "";
        Vector3 prevPosition = Vector3.zero;
        bool hasPrev = false;

        for (float d = 0f; d <= totalLength; d += 0.25f)
        {
            Evaluate(d, out Vector3 position, out _);

            if (hasPrev && Physics.Linecast(prevPosition, position, out RaycastHit lineHit, ~0, QueryTriggerInteraction.Ignore))
            {
                Collider hitCollider = lineHit.collider;
                Renderer hitRenderer = hitCollider != null ? hitCollider.GetComponent<Renderer>() : null;
                bool isInvisibleWall = hitCollider != null && hitCollider.name.StartsWith("InvisibleWall") &&
                                       (hitRenderer == null || !hitRenderer.enabled);
                if (hitCollider != null && !isInvisibleWall && !hitCollider.transform.IsChildOf(transform))
                {
                    lowestClearance = 0f;
                    lowestName = hitCollider.name;
                    if (!hits.ContainsKey(hitCollider.name) || hits[hitCollider.name] > d)
                    {
                        hits[hitCollider.name] = d;
                    }
                }
            }

            prevPosition = position;
            hasPrev = true;

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || renderer is ParticleSystemRenderer ||
                    renderer.transform.IsChildOf(transform))
                {
                    continue;
                }

                Bounds bounds = renderer.bounds;
                float gap;

                if (bounds.size.x > 80f || bounds.size.z > 80f)
                {
                    Collider col = renderer.GetComponent<Collider>();
                    if (col != null && col.Raycast(new Ray(position + Vector3.up * 200f, Vector3.down), out RaycastHit hit, 400f))
                    {
                        gap = Mathf.Max(0f, position.y - hit.point.y);
                    }
                    else if (position.y > bounds.max.y)
                    {
                        gap = Mathf.Sqrt(bounds.SqrDistance(position));
                    }
                    else
                    {
                        continue;
                    }
                }
                else
                {
                    gap = Mathf.Sqrt(bounds.SqrDistance(position));
                }

                if (gap < lowestClearance)
                {
                    lowestClearance = gap;
                    lowestName = renderer.name;
                }

                if (gap < validationClearance && (!hits.ContainsKey(renderer.name) || hits[renderer.name] > d))
                {
                    hits[renderer.name] = d;
                }
            }
        }

        StringBuilder report = new StringBuilder();
        report.Append($"Длина маршрута {totalLength:0.0} м, минимальный зазор {lowestClearance:0.00} м ({lowestName}).");
        if (hits.Count == 0)
        {
            report.Append($" Пересечений ближе {validationClearance:0.0} м нет.");
        }
        else
        {
            report.Append($" Ближе {validationClearance:0.0} м: ");
            foreach (KeyValuePair<string, float> hit in hits)
            {
                report.Append($"{hit.Key} (на {hit.Value:0} м пути); ");
            }
        }

        Debug.Log("[Snowpaw Station] Катсцена: " + report, this);
        return report.ToString();
    }

    private void OnDrawGizmos()
    {
        if (Application.isPlaying && IsPlaying)
        {
            return;
        }

        if (!BuildPath())
        {
            return;
        }

        Gizmos.color = new Color(1f, 0.8f, 0.2f, 1f);
        Vector3 previous = points[0];
        for (float d = 1f; d <= totalLength + 0.5f; d += 1f)
        {
            Evaluate(Mathf.Min(d, totalLength), out Vector3 point, out Quaternion rotation);
            Gizmos.DrawLine(previous, point);
            previous = point;
        }

        Gizmos.color = new Color(0.3f, 0.7f, 1f, 1f);
        for (float d = 0f; d <= totalLength; d += 8f)
        {
            Evaluate(d, out Vector3 point, out Quaternion rotation);
            Gizmos.DrawLine(point, point + rotation * Vector3.forward * 3f);
        }

        foreach (Vector3 point in points)
        {
            Gizmos.DrawWireSphere(point, 0.6f);
        }
    }
}
