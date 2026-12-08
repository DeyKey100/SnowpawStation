using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Runtime-only спавнер StationMain. Живёт рядом с Day1WorldBootstrap и сохраняет
/// очищенные слоты при посещении магазина. Сугробы создаёт из префаба
/// Resources/Prefabs/SnowPile, точки берёт из расставленных в сцене SnowSpawnPoint.
/// Сугробов ровно столько, сколько требуют
/// утренние задачи дня; со второго дня точки выбираются случайно и к конкретным местам
/// (дверь, колонка) не привязаны; в пределах дня выбранные места не меняются, в том числе
/// после возврата из магазина. В первый день первый сугроб всегда появляется на
/// SnowPoint_00 (с координатами этой точки), чтобы вход был завален предсказуемо.
/// Спавнер создаётся на StoryDirector через Day1WorldBootstrap и не размещается в сцене.
/// </summary>
[DisallowMultipleComponent]
public sealed class SnowPileSpawner : MonoBehaviour
{
    private const float GroundY = 0.5f; // Верх SnowFloor под всей площадкой станции.
    private const float PilePivotHeight = 0.25f; // Половина высоты шаблона (scale.y = 0.5).

    private const string StationSceneName = "StationMain";
    private const string PilePrefabPath = "Prefabs/SnowPile"; // Assets/Game/Resources/Prefabs/SnowPile.prefab
    private const int MaxPileCount = 6;

    // В первый день первый сугроб ставим на заранее выбранную точку, а не случайную.
    private const int FirstDay = 1;
    private const string FirstDayPointName = "SnowPoint_00";

    private readonly List<GameObject> sceneRoots = new List<GameObject>();
    private readonly List<SnowPileInteractable> pool = new List<SnowPileInteractable>(MaxPileCount);
    private readonly List<Terrain> terrains = new List<Terrain>();
    private readonly List<Terrain> terrainBuffer = new List<Terrain>();
    private readonly List<string> requiredTasks = new List<string>(MaxPileCount);
    private readonly List<SnowSpawnPoint> spawnPoints = new List<SnowSpawnPoint>();
    private readonly List<SnowSpawnPoint> pointBuffer = new List<SnowSpawnPoint>();
    private readonly bool[] clearedSlots = new bool[MaxPileCount];
    private readonly int[] occupiedPoints = new int[MaxPileCount];
    private readonly Action[] clearCallbacks = new Action[MaxPileCount];

    private DayLoopManager manager;
    private Scene stationScene;
    private Transform poolRoot;
    private int[] dayOrder = Array.Empty<int>();
    private int daySeed;
    private int pileCount;
    private bool refreshPending;

    private void Awake()
    {
        for (int i = 0; i < MaxPileCount; i++)
        {
            int slot = i;
            clearCallbacks[i] = () => OnPileCleared(slot);
            occupiedPoints[i] = -1;
        }
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
        refreshPending = true;
        // При повторном включении загрузка StationMain могла пройти без sceneLoaded.
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            OnSceneLoaded(SceneManager.GetSceneAt(i), LoadSceneMode.Single);
        }
    }

    private void Start()
    {
        BindManager();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        for (int i = 0; i < pool.Count; i++)
        {
            if (pool[i] != null)
            {
                pool[i].gameObject.SetActive(false);
            }
        }
        // DayStarted слушаем до уничтожения, чтобы не потерять даже StartDay того
        // же номера при временно выключенном координаторе.
    }

    private void OnDestroy()
    {
        if (manager != null)
        {
            manager.DayStarted -= OnDayStarted;
        }
    }

    private bool BindManager()
    {
        DayLoopManager active = DayLoopManager.Instance;
        if (manager == active && active != null)
        {
            return true;
        }
        if (active == null)
        {
            return false;
        }
        if (manager != null)
        {
            manager.DayStarted -= OnDayStarted;
        }
        manager = active;
        manager.DayStarted += OnDayStarted;
        OnDayStarted(manager.CurrentDay);
        return true;
    }

    private readonly HashSet<string> skippedTasks = new HashSet<string>();

    private void OnDayStarted(int day)
    {
        for (int i = 0; i < pool.Count; i++)
        {
            if (pool[i] != null)
            {
                pool[i].gameObject.SetActive(false);
            }
        }
        // Новый день — новый случайный порядок точек. Seed хранится, чтобы при возврате
        // из магазина в тот же день сугробы остались на своих местах.
        daySeed = UnityEngine.Random.Range(0, int.MaxValue);
        Array.Clear(clearedSlots, 0, clearedSlots.Length);
        skippedTasks.Clear();
        // Привязка слот → точка живёт весь день: после возврата из магазина сугроб встаёт
        // на своё место, а место уже расчищенного остаётся пустым (иначе второй сугроб
        // «переезжал» на точку первого). Сбрасывается только с новым днём.
        for (int i = 0; i < occupiedPoints.Length; i++)
        {
            occupiedPoints[i] = -1;
        }
        refreshPending = true;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid() || !scene.isLoaded || scene.name != StationSceneName ||
            (stationScene.IsValid() && stationScene.handle == scene.handle))
        {
            return;
        }

        stationScene = scene;
        SnowPileInteractable prefab = LoadPilePrefab();
        if (prefab == null)
        {
            return;
        }

        sceneRoots.Clear();
        scene.GetRootGameObjects(sceneRoots);
        CollectTerrains();
        CollectSpawnPoints();
        if (spawnPoints.Count == 0)
        {
            Debug.LogWarning("[Snowpaw Station] В сцене StationMain нет SnowSpawnPoint — сугробы не будут созданы.", this);
            return;
        }

        // Пул создаётся из префаба один раз на загрузку сцены; сугробы в самой сцене не нужны.
        GameObject holder = new GameObject("DailySnowPiles");
        SceneManager.MoveGameObjectToScene(holder, scene);
        poolRoot = holder.transform;
        pool.Clear();
        for (int i = 0; i < MaxPileCount; i++)
        {
            SnowPileInteractable pile = Instantiate(prefab, poolRoot);
            pile.name = "SnowPile_" + i;
            pile.gameObject.SetActive(false);
            pool.Add(pile);
        }

        refreshPending = true;
    }

    private SnowPileInteractable LoadPilePrefab()
    {
        GameObject prefab = Resources.Load<GameObject>(PilePrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[Snowpaw Station] Нет префаба Assets/Game/Resources/" + PilePrefabPath +
                           ".prefab — сугробы не будут созданы.", this);
            return null;
        }
        if (!prefab.TryGetComponent(out SnowPileInteractable pile))
        {
            Debug.LogError("[Snowpaw Station] На префабе " + PilePrefabPath + " нет SnowPileInteractable.", prefab);
            return null;
        }
        return pile;
    }

    private void CollectTerrains()
    {
        terrains.Clear();
        for (int i = 0; i < sceneRoots.Count; i++)
        {
            sceneRoots[i].GetComponentsInChildren(true, terrainBuffer);
            terrains.AddRange(terrainBuffer);
        }
        terrainBuffer.Clear();
    }

    private void CollectSpawnPoints()
    {
        spawnPoints.Clear();
        for (int i = 0; i < sceneRoots.Count; i++)
        {
            sceneRoots[i].GetComponentsInChildren(true, pointBuffer);
            spawnPoints.AddRange(pointBuffer);
        }
        pointBuffer.Clear();
    }

    internal int ClearActivePilesImmediately()
    {
        int cleared = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            if (pool[i] != null && pool[i].TryClearImmediately())
            {
                cleared++;
            }
        }

        return cleared;
    }

    internal void SkipTask(string taskId)
    {
        skippedTasks.Add(taskId);
        for (int slot = 0; slot < pileCount && slot < pool.Count; slot++)
        {
            if (requiredTasks[slot] == taskId)
            {
                pool[slot].gameObject.SetActive(false);
            }
        }
    }

    private void OnSceneUnloaded(Scene scene)
    {
        if (stationScene.handle != scene.handle)
        {
            return;
        }
        stationScene = default;
        poolRoot = null;
        pool.Clear();
        spawnPoints.Clear();
        dayOrder = Array.Empty<int>();
        terrains.Clear();
        sceneRoots.Clear();
        // clearedSlots живут до DayStarted, а не до выхода из StationMain.
    }

    private void Update()
    {
        if (!refreshPending || SceneLoadingScreen.IsLoading || !BindManager() ||
            !stationScene.IsValid() || !stationScene.isLoaded || poolRoot == null ||
            spawnPoints.Count == 0)
        {
            return;
        }
        ApplyDayLayout();
    }

    private void ApplyDayLayout()
    {
        refreshPending = false;
        requiredTasks.Clear();
        IReadOnlyList<DayPlan.MorningTask> tasks = manager.GetCurrentMorningTasks();
        for (int i = 0; i < tasks.Count; i++)
        {
            DayPlan.MorningTask task = tasks[i];
            if (!task.required || string.IsNullOrEmpty(task.id) ||
                !task.id.StartsWith("snow", StringComparison.Ordinal))
            {
                continue;
            }
            for (int j = 0; j < task.target && requiredTasks.Count < MaxPileCount; j++)
            {
                requiredTasks.Add(task.id);
            }
        }
        // Дополнительных сугробов сверх задач нет: сколько задач по снегу — столько и сугробов.
        pileCount = requiredTasks.Count;
        for (int i = 0; i < pool.Count; i++)
        {
            pool[i].gameObject.SetActive(false);
        }
        // occupiedPoints здесь не трогаем: при перезагрузке StationMain в тот же день
        // слоты возвращаются на уже выбранные точки.
        dayOrder = BuildDayOrder(daySeed);

        // В первый день первый сугроб должен стоять строго на SnowPoint_00.
        int firstDayPointIndex = manager.CurrentDay == FirstDay
            ? FindPointIndex(FirstDayPointName)
            : -1;

        for (int slot = 0; slot < pileCount; slot++)
        {
            if (clearedSlots[slot] || skippedTasks.Contains(requiredTasks[slot]))
            {
                continue;
            }
            // Слот с уже выбранной точкой возвращается на неё;
            // новую точку ищут только слоты без привязки.
            int pointIndex = occupiedPoints[slot];
            Vector3 position;
            if (pointIndex >= 0)
            {
                if (!TryPlaceAt(pointIndex, out position))
                {
                    continue;
                }
            }
            else if (slot == 0 && firstDayPointIndex >= 0 &&
                     !IsPointOccupied(firstDayPointIndex) &&
                     TryPlaceAt(firstDayPointIndex, out position))
            {
                // Первый день: вход всегда заваливает SnowPoint_00.
                pointIndex = firstDayPointIndex;
            }
            else
            {
                pointIndex = FindFreePoint(out position);
                if (pointIndex < 0)
                {
                    continue;
                }
            }
            // Id задачи нужен только для зачёта расчистки; место сугроба от задачи не зависит.
            SnowPileInteractable pile = pool[slot];
            // Reset восстанавливает позицию шаблона, поэтому конфигурация ПЕРЕД размещением.
            pile.ConfigureSpawn(manager, requiredTasks[slot], clearCallbacks[slot]);
            pile.transform.SetPositionAndRotation(position, Quaternion.identity);
            occupiedPoints[slot] = pointIndex;
            pile.gameObject.SetActive(true);
        }
    }

    /// <summary>
    /// Порядок обхода точек на день: случайная перестановка. Seed выбирается в OnDayStarted,
    /// поэтому каждый день раскладка новая, а в пределах дня (перезагрузка StationMain) — та же.
    /// </summary>
    private int[] BuildDayOrder(int seed)
    {
        int[] order = new int[spawnPoints.Count];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }
        System.Random random = new System.Random(seed);
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            int swap = order[i];
            order[i] = order[j];
            order[j] = swap;
        }
        return order;
    }

    /// <summary>Индекс точки по имени объекта (например, SnowPoint_00); -1, если её нет.</summary>
    private int FindPointIndex(string pointName)
    {
        for (int i = 0; i < spawnPoints.Count; i++)
        {
            SnowSpawnPoint point = spawnPoints[i];
            if (point != null && point.name == pointName)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Первая незанятая точка в случайном порядке дня.</summary>
    private int FindFreePoint(out Vector3 position)
    {
        for (int i = 0; i < dayOrder.Length && i < spawnPoints.Count; i++)
        {
            int pointIndex = dayOrder[i];
            if (!IsPointOccupied(pointIndex) && TryPlaceAt(pointIndex, out position))
            {
                return pointIndex;
            }
        }
        position = default;
        return -1;
    }

    /// <summary>Точка существует и включена.</summary>
    private bool TryPlaceAt(int pointIndex, out Vector3 position)
    {
        position = default;
        if (pointIndex < 0 || pointIndex >= spawnPoints.Count)
        {
            return false;
        }
        SnowSpawnPoint point = spawnPoints[pointIndex];
        if (!IsUsable(point))
        {
            return false;
        }
        Vector3 candidate = point.transform.position;
        candidate.y = Mathf.Max(candidate.y, GetGroundHeight(candidate) + PilePivotHeight);
        position = candidate;
        return true;
    }

    private static bool IsUsable(SnowSpawnPoint point)
    {
        return point != null && point.IsActive && point.gameObject.activeInHierarchy;
    }

    private bool IsPointOccupied(int pointIndex)
    {
        for (int i = 0; i < pileCount; i++)
        {
            if (occupiedPoints[i] == pointIndex)
            {
                return true;
            }
        }
        return false;
    }

    private float GetGroundHeight(Vector3 position)
    {
        float height = GroundY;
        for (int i = 0; i < terrains.Count; i++)
        {
            Terrain terrain = terrains[i];
            if (terrain == null || !terrain.isActiveAndEnabled || terrain.terrainData == null)
            {
                continue;
            }
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            if (position.x < origin.x || position.x > origin.x + size.x ||
                position.z < origin.z || position.z > origin.z + size.z)
            {
                continue;
            }
            height = Mathf.Max(height, terrain.SampleHeight(position) + origin.y);
        }
        return height;
    }

    private void OnPileCleared(int slot)
    {
        clearedSlots[slot] = true;
    }
}
