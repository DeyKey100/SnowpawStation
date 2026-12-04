using System.Collections;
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
        GameState.ResetRun();
        SaveStore.Delete();

        if (StationHeatSystem.Active != null)
        {
            StationHeatSystem.Active.ResetHeat(75f);
        }

        if (DayLoopManager.Instance != null)
        {
            DayLoopManager.Instance.StartDay(1);
        }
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

        if (StationHeatSystem.Active != null)
        {
            StationHeatSystem.Active.ResetHeat(data.heat);
        }

        if (DayLoopManager.Instance != null)
        {
            DayLoopManager.Instance.ApplyFrom(data);
        }

        GameState.ApplyFrom(data);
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

    private void OnEnable()
    {
        GameState.FlagsChanged += MarkDirty;

        if (DayLoopManager.Instance != null)
        {
            DayLoopManager.Instance.DayChanged += OnDayChanged;
            DayLoopManager.Instance.PhaseChanged += OnPhaseChanged;
        }
    }

    private void OnDisable()
    {
        GameState.FlagsChanged -= MarkDirty;

        if (DayLoopManager.Instance != null)
        {
            DayLoopManager.Instance.DayChanged -= OnDayChanged;
            DayLoopManager.Instance.PhaseChanged -= OnPhaseChanged;
        }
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
