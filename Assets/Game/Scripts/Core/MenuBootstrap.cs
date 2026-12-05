using System.Collections;
using System.Collections.Generic;
using StarterAssets;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Точка входа сессии: при старте игры камера склоняется над блокнотом на столе,
/// строки меню лежат прямо на бумаге. После выбора — либо новая смена на улице,
/// либо возвращение туда, где игрок остановился.
/// </summary>
public static class GameBoot
{
    /// <summary>Сцена, в которой лежит стол с блокнотом.</summary>
    public const string MenuScene = "HouseInterior";

    /// <summary>Сцена, с которой начинается новая игра (улица станции).</summary>
    public const string FirstScene = "StationMain";

    /// <summary>Игрок уже выбрал пункт меню — автопоказ страницы больше не нужен.</summary>
    public static bool SessionStarted { get; private set; }

    public static void MarkSessionStarted()
    {
        SessionStarted = true;
    }

    /// <summary>
    /// Перезагрузка домена выключена, поэтому статики переживают выход из Play Mode.
    /// Без сброса <see cref="SessionStarted"/> меню больше не открывается после первой смены.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        SessionStarted = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        GameObject host = new GameObject("MenuBootstrap");
        Object.DontDestroyOnLoad(host);
        host.AddComponent<MenuBootstrap>();
    }
}

/// <summary>
/// Живёт между сценами. Первый кадр сессии — блокнот на столе; дальнейшие
/// загрузки сцен проходят мимо меню.
/// </summary>
[DisallowMultipleComponent]
public sealed class MenuBootstrap : MonoBehaviour
{
    private const string MenuLock = "MainMenu";
    private const string ReturnLock = "MainMenuReturn";

    private const float MenuFieldOfView = 40f;
    private const float MenuEyeHeight = 1.17f;
    private const float PullBackDuration = 1.4f;

    private static MenuBootstrap instance;

    private readonly List<Behaviour> suspended = new List<Behaviour>();

    private SaveData pendingContinue;

    private bool returnToMenu;

    private Vector3 roomPosition;
    private Quaternion roomRotation;
    private float roomFieldOfView = 60f;
    private bool hasRoomView;

    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        SceneManager.sceneLoaded += OnAnySceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnAnySceneLoaded;

        RestoreDrivers();

        if (instance == this)
        {
            instance = null;
        }
    }

    /// <summary>Страница не должна переживать выбор пункта меню.</summary>
    private void OnAnySceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (GameBoot.SessionStarted && MainMenuUI.IsOpen)
        {
            MainMenuUI.CloseIfOpen();
        }

        // Возврат из игры в главное меню: комнату уже загрузили, садимся к дневнику.
        if (returnToMenu && scene.name == GameBoot.MenuScene)
        {
            returnToMenu = false;
            StartCoroutine(OpenMenuAfterLoad());
        }
    }

    /// <summary>Из паузы игрок вернулся к дневнику — раскрываем страницу на новой сцене.</summary>
    public static void ReturnToMenu()
    {
        if (instance == null)
        {
            return;
        }

        instance.ReturnToMenuInternal();
    }

    private void ReturnToMenuInternal()
    {
        if (returnToMenu)
        {
            return;
        }

        returnToMenu = true;

        if (SceneManager.GetActiveScene().name == GameBoot.MenuScene)
        {
            returnToMenu = false;
            StartCoroutine(OpenMenuAfterLoad());
            return;
        }

        SceneLoadingScreen.Load(GameBoot.MenuScene);
    }

    /// <summary>Даём сцене подняться (камера, спавн, коллайдеры), потом открываем меню.</summary>
    private IEnumerator OpenMenuAfterLoad()
    {
        yield return null;
        yield return null;

        if (GameBoot.SessionStarted)
        {
            OpenMenu();
        }
    }

    private void Start()
    {
        if (GameBoot.SessionStarted)
        {
            return;
        }

        // В редакторе могут открыть любую сцену: меню показываем только в комнате.
        if (SceneManager.GetActiveScene().name != GameBoot.MenuScene)
        {
            return;
        }

        OpenMenu();
    }

    // ================= МЕНЮ =================

    private void OpenMenu()
    {
        PlayerControlLock.Add(MenuLock);

        Camera camera = Camera.main;
        if (camera != null)
        {
            roomPosition = camera.transform.position;
            roomRotation = camera.transform.rotation;
            roomFieldOfView = camera.fieldOfView;
            hasRoomView = true;
            SuspendDrivers(camera);
            AimCameraAtNotebook(camera);
        }

        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        SaveData progress = SaveService.Load();
        MainMenuUI menu = MainMenuUI.Open(progress, OnNewGame, OnContinue);
        if (menu == null)
        {
            // Блокнота в сцене нет (например, черновая сцена) — не запираем игрока.
            ReturnCursor();
            PlayerControlLock.Remove(MenuLock);
            RestoreDrivers();
            if (camera != null && hasRoomView)
            {
                camera.transform.SetPositionAndRotation(roomPosition, roomRotation);
                camera.fieldOfView = roomFieldOfView;
            }

            return;
        }

        Debug.Log(progress != null
            ? "[Snowpaw Station] Меню: найден прогресс — можно продолжить."
            : "[Snowpaw Station] Меню: прогресса нет — только новая игра.");
    }

    /// <summary>Снимает с камеры её штатные драйверы, чтобы смотреть на стол вручную.</summary>
    private void SuspendDrivers(Camera camera)
    {
        Suspend(camera.GetComponent<FixedCornerCamera>());
        Suspend(camera.GetComponent("CinemachineBrain") as Behaviour);
        Suspend(camera.GetComponent<CameraZoneTrigger>());
    }

    private void Suspend(Behaviour behaviour)
    {
        if (behaviour == null || !behaviour.enabled)
        {
            return;
        }

        behaviour.enabled = false;
        suspended.Add(behaviour);
    }

    private void RestoreDrivers()
    {
        for (int i = suspended.Count - 1; i >= 0; i--)
        {
            if (suspended[i] != null)
            {
                suspended[i].enabled = true;
            }
        }

        suspended.Clear();
    }

    /// <summary>Камера склоняется над блокнотом: читаем страницу как за столом.</summary>
    private static void AimCameraAtNotebook(Camera camera)
    {
        if (!TryGetNotebookView(out Vector3 position, out Quaternion rotation))
        {
            return;
        }

        camera.transform.SetPositionAndRotation(position, rotation);
        camera.fieldOfView = MenuFieldOfView;
    }

    /// <summary>Точка обзора над разворотом: сверху и чуть со стороны игрока.</summary>
    private static bool TryGetNotebookView(out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;

        NotebookInteractable notebook = FindObjectOfType<NotebookInteractable>();
        if (notebook == null)
        {
            return false;
        }

        // В сцене живут два блокнота: старый (невидимый, держит лог-взаимодействие)
        // и новая модель меню. Смотрим на ту, что рисуется.
        MainMenuBook book = FindObjectOfType<MainMenuBook>();
        Transform root = book != null ? book.transform : notebook.transform;

        Renderer cover = null;
        foreach (Renderer part in root.GetComponentsInChildren<Renderer>(true))
        {
            // Обложка лежит ровно по развороту; поднятый лепесток и тексты
            // сдвинули бы цель камеры вверх.
            if (part != null && part.name == "OpenJournal")
            {
                cover = part;
                break;
            }
        }

        if (cover == null)
        {
            cover = root.GetComponentInChildren<Renderer>(true);
        }

        if (cover == null)
        {
            return false;
        }

        // Центр разворота целиком, а не верх обложки: бумага лежит ниже кромки.
        Bounds bounds = cover.bounds;

        Vector3 target = bounds.center;

        // Блокнот лежит на тумбе плашмя, поэтому камера смотрит строго сверху:
        // верх страницы — это +Z мира, иначе текст на бумаге читается вверх ногами.
        Vector3 eye = target + Vector3.up * MenuEyeHeight;

        position = eye;
        rotation = Quaternion.LookRotation(Vector3.down, Vector3.back);
        return true;
    }

    private void OnNewGame()
    {
        GameBoot.MarkSessionStarted();
        ReturnCursor();
        PlayerControlLock.Remove(MenuLock);

        SaveService.NewGame();
        SaveService.BeginAutoSave();

        InteractionTutorialHint hint = GetComponent<InteractionTutorialHint>();
        if (hint == null)
        {
            hint = gameObject.AddComponent<InteractionTutorialHint>();
        }
        hint.BeginNewGame();

        SceneManager.sceneLoaded += CaptureAfterLoad;
        SceneLoadingScreen.Load(GameBoot.FirstScene);
        Debug.Log("[Snowpaw Station] Новая игра: день 1, станция.");
    }

    /// <summary>Первый снимок новой игры — уже в стартовой сцене, а не в комнате с меню.</summary>
    private void CaptureAfterLoad(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= CaptureAfterLoad;
        StartCoroutine(CaptureNextFrame());
    }

    private IEnumerator CaptureNextFrame()
    {
        // Ждём, пока загрузочный экран уйдёт: до этого снимок запрещён.
        float timeout = 0f;
        while (SceneLoadingScreen.IsCoveringScreen && timeout < 5f)
        {
            timeout += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return null;
        SaveService.Capture();
    }

    private void OnContinue()
    {
        SaveData data = SaveService.Load();
        if (data == null)
        {
            OnNewGame();
            return;
        }

        GameBoot.MarkSessionStarted();
        ReturnCursor();
        PlayerControlLock.Remove(MenuLock);

        pendingContinue = data;
        PlayerControlLock.Add(ReturnLock);
        SceneManager.sceneLoaded += OnContinueSceneLoaded;

        // Возвращаемся туда, где игрок остановился: сцена из снимка, а не всегда комната.
        string target = ResolveContinueScene(data);
        SceneLoadingScreen.Load(target);
        Debug.Log($"[Snowpaw Station] Продолжение: день {data.day}, фаза {data.phase}, сцена {target}.");
    }

    /// <summary>Сцена из снимка, если она есть в сборке; иначе — комната с дневником.</summary>
    private static string ResolveContinueScene(SaveData data)
    {
        string sceneName = data.sceneName;
        if (!string.IsNullOrEmpty(sceneName) && Application.CanStreamedLevelBeLoaded(sceneName))
        {
            return sceneName;
        }

        return GameBoot.MenuScene;
    }

    private void OnContinueSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= OnContinueSceneLoaded;
        StartCoroutine(ResumeAfterLoad(pendingContinue));
    }

    private IEnumerator ResumeAfterLoad(SaveData data)
    {
        // Даём сцене подняться (Awake/Start, спавн машин и коллизий).
        yield return null;
        yield return null;

        SaveService.Apply(data);
        SaveService.BeginAutoSave();
        yield return null;

        bool inRoom = SceneManager.GetActiveScene().name == GameBoot.MenuScene;
        Camera camera = Camera.main;

        if (inRoom && camera != null)
        {
            // Новая сцена уже стоит в штатной точке обзора: запоминаем её,
            // садимся к блокноту и плавно поднимаемся обратно.
            roomPosition = camera.transform.position;
            roomRotation = camera.transform.rotation;
            roomFieldOfView = camera.fieldOfView;
            hasRoomView = true;

            SuspendDrivers(camera);
            AimCameraAtNotebook(camera);

            yield return PullBackToRoom();
            RestoreDrivers();
        }
        else
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null && data.hasPlayerPose)
            {
                PlacePlayer(player, data);

                FirstPersonController controller = player.GetComponent<FirstPersonController>();
                if (controller != null)
                {
                    controller.ApplyFacing(new FirstPersonController.CameraFacing(data.playerYaw, 0f, data.playerPitch));
                }
            }
        }

        PlayerControlLock.Remove(ReturnLock);
        pendingContinue = null;
    }

    /// <summary>Плавно поднимает камеру с блокнота к её обычному месту в комнате.</summary>
    private IEnumerator PullBackToRoom()
    {
        Camera camera = Camera.main;
        if (camera == null || !hasRoomView)
        {
            yield break;
        }

        // Ждём, пока уйдёт загрузочный экран — движение должно быть видно.
        while (SceneLoadingScreen.IsCoveringScreen)
        {
            yield return null;
        }

        Behaviour corner = camera.GetComponent<FixedCornerCamera>();
        if (corner != null)
        {
            corner.enabled = false;
        }

        Behaviour brain = camera.GetComponent("CinemachineBrain") as Behaviour;
        if (brain != null)
        {
            brain.enabled = false;
        }

        if (TryGetNotebookView(out Vector3 start, out Quaternion startRotation))
        {
            camera.transform.SetPositionAndRotation(start, startRotation);
        }

        camera.fieldOfView = MenuFieldOfView;

        Vector3 from = camera.transform.position;
        Quaternion fromRotation = camera.transform.rotation;
        float fromFov = camera.fieldOfView;

        float time = 0f;
        while (time < PullBackDuration)
        {
            time += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(time / PullBackDuration);
            t = t * t * (3f - 2f * t);
            camera.transform.SetPositionAndRotation(
                Vector3.Lerp(from, roomPosition, t),
                Quaternion.Slerp(fromRotation, roomRotation, t));
            camera.fieldOfView = Mathf.Lerp(fromFov, roomFieldOfView, t);
            yield return null;
        }

        camera.transform.SetPositionAndRotation(roomPosition, roomRotation);
        camera.fieldOfView = roomFieldOfView;

        if (brain != null)
        {
            brain.enabled = true;
        }

        if (corner != null)
        {
            corner.enabled = true;
        }
    }

    private void ReturnCursor()
    {
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
    }

    private static void PlacePlayer(GameObject player, SaveData data)
    {
        Vector3 target = new Vector3(data.playerX, data.playerY, data.playerZ);

        // Если сохранённая точка оказалась в пустоте — остаёмся на спавне сцены.
        if (target.y < -50f ||
            !Physics.Raycast(target + Vector3.up * 0.5f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
        {
            Debug.LogWarning($"[Snowpaw Station] Точка возобновления {target} не на земле — оставлен спавн сцены.");
            return;
        }

        CharacterController body = player.GetComponent<CharacterController>();
        if (body != null)
        {
            body.enabled = false;
        }

        player.transform.position = target;

        if (body != null)
        {
            body.enabled = true;
        }
    }
}
