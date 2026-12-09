using System.Collections;
using StarterAssets;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Мост между игрой и файлом прогресса: снять состояние, восстановить его,
/// начать новый прогон. Автосохранение включается только после того, как игрок
/// выбрал пункт меню, — до этого файла прогресса не существует.
/// </summary>
public static class SaveService
{
    private const string PlayerTag = "Player";

    public static SaveData Load() => SaveStore.Load();

    public static bool HasProgress => SaveStore.Exists && Load() != null;

    /// <summary>Снимает текущее состояние игры в файл.</summary>
    public static void Capture()
    {
        // Пока идёт переход между сценами, сцена и игрок ещё «чужие»: снимок
        // записал бы точку из старой сцены. Пишем только на готовом кадре.
        if (SceneLoadingScreen.IsCoveringScreen)
        {
            return;
        }

        // Пока снимок из меню не накатан (в комнате с дневником ещё нет GameSystems),
        // писать нечего: текущее состояние — не игра, и снимок затёр бы прогресс.
        if (pendingRestore != null)
        {
            return;
        }

        SaveData data = new SaveData();
        GameState.CaptureInto(data);

        if (DayLoopManager.Instance != null)
        {
            DayLoopManager.Instance.CaptureInto(data);
        }

        if (StationHeatSystem.Active != null)
        {
            data.heat = StationHeatSystem.Active.CurrentHeat;
        }

        CapturePlayer(data);
        SaveStore.Save(data);
    }

    private static void CapturePlayer(SaveData data)
    {
        GameObject player = GameObject.FindGameObjectWithTag(PlayerTag);
        Scene active = SceneManager.GetActiveScene();
        if (player == null || player.scene != active)
        {
            return;
        }

        Vector3 position = player.transform.position;
        // Точка в пустоте (падение, баг телепорта) не должна уехать в сохранение.
        if (position.y < -50f || !HasGroundBelow(position))
        {
            return;
        }

        data.sceneName = active.name;
        data.playerX = position.x;
        data.playerY = position.y;
        data.playerZ = position.z;
        data.playerYaw = player.transform.eulerAngles.y;
        FirstPersonController controller = player.GetComponent<FirstPersonController>();
        if (controller != null)
        {
            FirstPersonController.CameraFacing facing = controller.CaptureFacing();
            data.playerYaw = facing.BaseYaw + facing.YawOffset;
            data.playerPitch = facing.Pitch;
        }

        data.hasPlayerPose = true;
    }

    /// <summary>Есть ли под точкой пол в пределах трёх метров.</summary>
    private static bool HasGroundBelow(Vector3 position)
    {
        return Physics.Raycast(position + Vector3.up * 0.5f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore);
    }

    /// <summary>Чистый прогон: день 1, утро, пустой дневник.</summary>
    public static void NewGame()
    {
        pendingRestore = null;
        heatRestored = false;
        gameStateRestored = false;
        GameState.ResetRun();
        FirewoodStorage.Active?.Clear();
        StoryDirector.Instance?.SetWoodShedCount(0);
        StoryDirector.Instance?.Dialogue?.Abort();
        SceneLoadingScreen.ClearSavedFacings();
        SaveStore.Delete();

        if (StationHeatSystem.Active != null)
        {
            StationHeatSystem.Active.ResetHeat(35f);
        }

        if (DayLoopManager.Instance != null)
        {
            DayLoopManager.Instance.StartDay(1);
        }
    }

    /// <summary>Удаляет прогресс и останавливает автосохранение до следующего выбора в главном меню.</summary>
    public static void DeleteProgress()
    {
        NewGame();
        SaveRunner.Stop();
    }

    /// <summary>
    /// Накатывает сохранённое состояние на живые системы. Вызывать после загрузки сцены,
    /// чтобы подписчики фаз (машины, визиты, свет) увидели итоговую фазу.
    /// </summary>
    public static void Apply(SaveData data)
    {
        if (data == null)
        {
            return;
        }

        // Новый снимок — значит переносить его заново, даже если старый застрял в комнате.
        pendingRestore = data;
        heatRestored = false;
        gameStateRestored = false;
        TryCompleteRestore();
    }

    /// <summary>
    /// Снимок, который ещё некуда накатить: день и тепло живут на GameSystems,
    /// а в комнате с дневником его нет. Донакатываем, как только менеджер дня появился.
    /// </summary>
    private static SaveData pendingRestore;

    /// <summary>Тепло уже перенесено на живую систему (в комнате оно есть, а менеджера дня — нет).</summary>
    private static bool heatRestored;

    /// <summary>Флаги и дневник уже восстановлены: они не зависят от менеджера дня.</summary>
    private static bool gameStateRestored;

    /// <summary>
    /// Сохранение, которое ещё некуда накатить (сейчас игрок в комнате без GameSystems).
    /// HUD берёт из него день, фазу, задачи и тепло, чтобы не показывать пустоту до улицы.
    /// </summary>
    public static SaveData Pending => pendingRestore;

    /// <summary>
    /// В комнате тепло уже живёт (печь в комнате не нужна, но таймер потерь идёт),
    /// поэтому его текущее значение подкладываем в отложенный снимок — иначе на улице
    /// прогресс откатился бы к значению на момент выбора «Продолжить».
    /// </summary>
    public static void SyncPendingHeat(float heat)
    {
        if (pendingRestore != null)
        {
            pendingRestore.heat = heat;
        }
    }


    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPending()
    {
        pendingRestore = null;
        heatRestored = false;
        gameStateRestored = false;
    }

    public static void TryCompleteRestore()
    {
        if (pendingRestore == null)
        {
            return;
        }

        // Тепло накатываем сразу, как только появилась живая система: в комнате менеджера
        // дня нет, но тепло там своё (комната тёплая) — иначе HUD и печь разъезжаются.
        if (!heatRestored && StationHeatSystem.Active != null)
        {
            heatRestored = true;
            StationHeatSystem.Active.ResetHeat(pendingRestore.heat);
        }

        // Флаги и дневник не зависят от менеджера дня: применяем их сразу, чтобы
        // в комнате блокнот и руки уже были в сохранённом состоянии.
        if (!gameStateRestored)
        {
            gameStateRestored = true;
            GameState.ApplyFrom(pendingRestore);
        }

        if (DayLoopManager.Instance == null)
        {
            return;
        }

        SaveData data = pendingRestore;
        pendingRestore = null;
        heatRestored = false;
        gameStateRestored = false;


        DayLoopManager.Instance.ApplyFrom(data);
        GameState.ApplyFrom(data);

        // Тепло ставим последним: ApplyFrom поднимает DayStarted, а тот сбрасывает
        // печь на «стартовое» значение дня и затёр бы сохранённое.
        if (StationHeatSystem.Active != null)
        {
            StationHeatSystem.Active.ResetHeat(data.heat);
        }
    }

    /// <summary>Включает автосохранение после выбора в меню (повторные вызовы безопасны).</summary>
    public static void BeginAutoSave()
    {
        SaveRunner.Ensure();
        SaveRunner.Instance.Begin();
    }
}

/// <summary>
/// Живёт между сценами и пишет прогресс по событиям дня/флагов, не чаще раза в секунду.
/// </summary>
[DisallowMultipleComponent]
public class SaveRunner : MonoBehaviour
{
    public static SaveRunner Instance { get; private set; }

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }


    private bool dirty;
    private float nextWriteTime;
    private bool loopStarted;

    public static void Ensure()
    {
        if (Instance != null)
        {
            return;
        }

        GameObject host = new GameObject("SaveRunner");
        Object.DontDestroyOnLoad(host);
        host.AddComponent<SaveRunner>();
    }

    public static void Stop()
    {
        if (Instance == null)
        {
            return;
        }

        Object.Destroy(Instance.gameObject);
        Instance = null;
    }

    public void Begin()
    {
        MarkDirty();

        if (loopStarted)
        {
            return;
        }

        loopStarted = true;
        StartCoroutine(AutoSaveLoop());
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    /// <summary>Менеджер дня, на который оформлена подписка; null — подписки нет.</summary>
    private DayLoopManager dayLoop;

    private void OnEnable()
    {
        GameState.FlagsChanged += MarkDirty;
        BindDayLoop();
    }

    private void OnDisable()
    {
        GameState.FlagsChanged -= MarkDirty;
        UnbindDayLoop();
    }

    private void Update()
    {
        if (dayLoop != DayLoopManager.Instance)
        {
            BindDayLoop();
        }

        // Продолжение началось в комнате без GameSystems — докатываем снимок,
        // когда менеджер дня наконец появился (игрок вышел на улицу).
        SaveService.TryCompleteRestore();
    }

    /// <summary>
    /// Подписка на день для автосейва. GameSystems может появиться позже
    /// (старт из интерьера), поэтому подписка перепроверяется каждый кадр.
    /// </summary>
    private void BindDayLoop()
    {
        DayLoopManager current = DayLoopManager.Instance;
        if (current == dayLoop)
        {
            return;
        }

        UnbindDayLoop();
        dayLoop = current;
        if (dayLoop == null)
        {
            return;
        }

        dayLoop.DayChanged += OnDayChanged;
        dayLoop.PhaseChanged += OnPhaseChanged;
    }

    private void UnbindDayLoop()
    {
        if (dayLoop == null)
        {
            return;
        }

        dayLoop.DayChanged -= OnDayChanged;
        dayLoop.PhaseChanged -= OnPhaseChanged;
        dayLoop = null;
    }

    private void OnApplicationQuit()
    {
        if (GameBoot.SessionStarted)
        {
            SaveService.Capture();
        }
    }

    private void MarkDirty()
    {
        dirty = true;
    }

    private void OnDayChanged(int day)
    {
        dirty = true;
    }

    private void OnPhaseChanged(int day, DayLoopManager.DayState state)
    {
        dirty = true;
    }

    /// <summary>Пишет прогресс не чаще раза в секунду — события идут пачками.</summary>
    public IEnumerator AutoSaveLoop()
    {
        while (true)
        {
            yield return null;

            if (!dirty || Time.unscaledTime < nextWriteTime)
            {
                continue;
            }

            dirty = false;
            nextWriteTime = Time.unscaledTime + 1f;

            if (GameBoot.SessionStarted && !SceneLoadingScreen.IsCoveringScreen)
            {
                SaveService.Capture();
            }
        }
    }
}
