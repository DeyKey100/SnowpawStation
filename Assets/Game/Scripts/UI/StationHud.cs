using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class StationHud : MonoBehaviour
{
    private static StationHud persistent;

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        persistent = null;
    }

    [SerializeField] private DayLoopManager dayLoopManager;
    [SerializeField] private StationHeatSystem heatSystem;
    [SerializeField, Tooltip("Показывать HUD: текущий день, фаза смены и уровень тепла.")]
    private bool hud = true;

    /// <summary>
    /// HUD переезжает между сценами: иначе в интерьере магазина задачи и тепло пропадают.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        Adopt();
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Adopt();
    }

    private static void Adopt()
    {
        if (persistent != null)
        {
            return;
        }

        StationHud found = FindFirstObjectByType<StationHud>();
        if (found == null)
        {
            GameObject go = new GameObject("StationHUD");
            found = go.AddComponent<StationHud>();
        }

        persistent = found;
        if (found.transform.parent == null)
        {
            DontDestroyOnLoad(found.gameObject);
        }
    }

    private void OnDestroy()
    {
        if (persistent == this)
        {
            persistent = null;
        }
    }

    private string phaseLabel = "Утро";
    private int displayedDay = 1;
    private float displayedHeat = 75f;
    private float maximumHeat = 100f;
    private string storyTitle;
    private readonly System.Collections.Generic.List<string> storyRows = new System.Collections.Generic.List<string>();
    private readonly System.Collections.Generic.List<int> storyMarks = new System.Collections.Generic.List<int>();

    private const int MarkNone = 0;
    private const int MarkTodo = 1;
    private const int MarkDone = 2;

    // Пока GameSystems нет (комната с дневником), день, фаза и задачи берутся
    // из отложенного сохранения — иначе HUD пуст до выхода на улицу.
    private SaveData snapshot;

    /// <summary>Снимок, который уже показан: новый подхватываем без перезагрузки сцены.</summary>
    private SaveData shownSnapshot;

    private bool HasSnapshot => dayLoopManager == null && snapshot != null;

    private int CurrentDay => dayLoopManager != null
        ? dayLoopManager.CurrentDay
        : snapshot != null ? snapshot.day : displayedDay;

    private DayLoopManager.DayState CurrentPhase => dayLoopManager != null
        ? dayLoopManager.CurrentState
        : snapshot != null ? (DayLoopManager.DayState)snapshot.phase : DayLoopManager.DayState.Morning;

    private void RefreshFromSnapshot()
    {
        snapshot = dayLoopManager == null ? SaveService.Pending : null;
        shownSnapshot = snapshot;
        if (snapshot == null)
        {
            displayedDay = 1;
            phaseLabel = GetPhaseLabel(DayLoopManager.DayState.Morning);
            return;
        }

        displayedDay = snapshot.day;
        phaseLabel = GetPhaseLabel((DayLoopManager.DayState)snapshot.phase);
        displayedHeat = snapshot.heat;
    }

    private int TaskProgress(string taskId)
    {
        if (dayLoopManager != null)
        {
            return dayLoopManager.GetTaskProgress(taskId);
        }

        if (snapshot == null || snapshot.taskIds == null || snapshot.taskValues == null)
        {
            return 0;
        }

        for (int i = 0; i < snapshot.taskIds.Length && i < snapshot.taskValues.Length; i++)
        {
            if (snapshot.taskIds[i] == taskId)
            {
                return snapshot.taskValues[i];
            }
        }

        return 0;
    }

    /// <summary>Правило гейта утренних задач, продублированное для снимка: записка открывает остальные.</summary>
    private bool MorningTaskUnlocked(string taskId)
    {
        if (dayLoopManager != null)
        {
            return dayLoopManager.IsMorningTaskUnlocked(taskId);
        }

        if (CurrentPhase != DayLoopManager.DayState.Morning)
        {
            return true;
        }

        System.Collections.Generic.List<DayPlan.MorningTask> tasks = DayPlans.GetMorningTasks(CurrentDay);
        for (int i = 0; i < tasks.Count; i++)
        {
            if (!tasks[i].gate)
            {
                continue;
            }

            if (tasks[i].id == taskId)
            {
                return true;
            }

            if (TaskProgress(tasks[i].id) < tasks[i].target)
            {
                return false;
            }
        }

        return true;
    }

    private void Awake()
    {
        // Дубль из загруженной сцены не нужен: HUD уже переехал сюда.
        if (persistent != null && persistent != this)
        {
            Destroy(gameObject);
            return;
        }

        persistent = this;
        if (transform.parent == null)
        {
            DontDestroyOnLoad(gameObject);
        }
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoadedInstance;
        SceneManager.sceneLoaded += HandleSceneLoadedInstance;
        SubscribeToManagers();
        RefreshValues();
    }

    private void Start()
    {
        SubscribeToManagers();
        RefreshValues();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoadedInstance;
        UnsubscribeFromManagers();
    }

    /// <summary>После перехода в другую сцену пересобираем ссылки: менеджеры могли пересоздаться.</summary>
    private void HandleSceneLoadedInstance(Scene scene, LoadSceneMode mode)
    {
        SubscribeToManagers();
        RefreshValues();
    }

    private void SubscribeToManagers()
    {
        // Ссылка из инспектора после перехода в другую сцену становится «мёртвой»: падаем на синглтоны.
        if (dayLoopManager == null)
        {
            dayLoopManager = DayLoopManager.Instance;
        }

        if (dayLoopManager != null)
        {
            dayLoopManager.PhaseChanged -= HandlePhaseChanged;
            dayLoopManager.PhaseChanged += HandlePhaseChanged;
            dayLoopManager.DayChanged -= HandleDayChanged;
            dayLoopManager.DayChanged += HandleDayChanged;
        }

        if (heatSystem == null)
        {
            heatSystem = StationHeatSystem.Active != null
                ? StationHeatSystem.Active
                : FindFirstObjectByType<StationHeatSystem>();
        }

        if (heatSystem != null)
        {
            heatSystem.HeatChanged -= HandleHeatChanged;
            heatSystem.HeatChanged += HandleHeatChanged;
        }

        RefreshFromSnapshot();
    }

    private void UnsubscribeFromManagers()
    {
        if (dayLoopManager != null)
        {
            dayLoopManager.PhaseChanged -= HandlePhaseChanged;
            dayLoopManager.DayChanged -= HandleDayChanged;
        }

        if (heatSystem != null)
        {
            heatSystem.HeatChanged -= HandleHeatChanged;
        }
    }

    /// <summary>
    /// В комнате менеджера дня нет: снимок из меню накатывается на кадр позже, чем HUD
    /// успевает прочитать его на загрузке сцены. Подхватываем прогресс, как только он появился,
    /// чтобы задачи и тепло были видны сразу после «Продолжить», а не на улице.
    /// </summary>
    private void Update()
    {
        if (dayLoopManager != null)
        {
            return;
        }

        // После перехода в стартовую сцену менеджер дня появляется на кадр позже
        // sceneLoaded: подписываемся, как только он есть, иначе HUD навсегда
        // остаётся на снимке из комнаты и показывает «посетителей: 0/0».
        if (DayLoopManager.Instance != null)
        {
            SubscribeToManagers();
            RefreshValues();
            return;
        }

        if (SaveService.Pending != shownSnapshot)
        {
            RefreshValues();
        }
    }

    private void RefreshValues()
    {
        if (dayLoopManager != null)
        {
            HandlePhaseChanged(dayLoopManager.CurrentDay, dayLoopManager.CurrentState);
        }
        else
        {
            RefreshFromSnapshot();
        }

        if (heatSystem != null)
        {
            HandleHeatChanged(heatSystem.CurrentHeat, heatSystem.MaxHeat);
        }
    }

    private void HandlePhaseChanged(int day, DayLoopManager.DayState state)
    {
        displayedDay = day;
        phaseLabel = GetPhaseLabel(state);
    }

    private void HandleHeatChanged(float heat, float max)
    {
        displayedHeat = heat;
        maximumHeat = max;
    }

    private void HandleDayChanged(int day)
    {
        displayedDay = day;
    }

    private void OnGUI()
    {
        if (!hud)
        {
            return;
        }

        // HUD переживает смену сцен: пока идёт загрузка, открыта страница блокнота
        // или идёт заставка сна, поверх ничего не рисуем.
        if (SceneLoadingScreen.IsCoveringScreen || MainMenuUI.IsOpen || NotebookUI.IsOpen || IntroCutscene.IsPlaying
            || BedInteractable.IsSleeping)
        {
            return;
        }

        BuildStoryRows();

        float s = UiTheme.Scale;
        float margin = 20f * s;
        float pad = 14f * s;
        float rowHeight = 24f * s;
        float titleHeight = 26f * s;
        float barHeight = 16f * s;
        float markSize = 12f * s;

        GUIStyle title = UiTheme.Label(20f, UiTheme.White, FontStyle.Bold, TextAnchor.MiddleLeft);
        GUIStyle caption = UiTheme.Label(16f, UiTheme.WhiteDim, FontStyle.Bold, TextAnchor.MiddleLeft);
        GUIStyle row = UiTheme.Label(16f, UiTheme.White, FontStyle.Normal, TextAnchor.MiddleLeft);
        GUIStyle rowDone = UiTheme.Label(16f, UiTheme.WhiteFaint, FontStyle.Normal, TextAnchor.MiddleLeft);

        // Ширина панели подстраивается под самую длинную строку.
        float inner = 280f * s;
        if (storyTitle != null)
        {
            inner = Mathf.Max(inner, caption.CalcSize(new GUIContent(storyTitle)).x);
        }

        for (int i = 0; i < storyRows.Count; i++)
        {
            float indent = storyMarks[i] == MarkNone ? 0f : markSize + 8f * s;
            inner = Mathf.Max(inner, row.CalcSize(new GUIContent(storyRows[i])).x + indent);
        }

        float heatIconCell = Mathf.Max(1f, UiTheme.PixelSize * 0.5f);
        float heatIconWidth = HeatStoveShape[0].Length * heatIconCell;
        float heatIconHeight = HeatStoveShape.Length * heatIconCell;
        float heatIconGap = 10f * s;

        inner = Mathf.Min(inner, Screen.width - margin * 2f - pad * 2f);

        float height = pad * 2f + titleHeight + 6f * s + barHeight;
        if (storyTitle != null)
        {
            height += 12f * s + rowHeight * (1 + storyRows.Count);
        }

        Rect panel = new Rect(margin, 72f * s, inner + pad * 2f, height);
        UiTheme.Fill(panel, UiTheme.Scrim);

        float x = panel.x + pad;
        float y = panel.y + pad;

        float normalizedHeat = maximumHeat > 0f ? Mathf.Clamp01(displayedHeat / maximumHeat) : 0f;

        GUI.Label(new Rect(x, y, inner, titleHeight), $"День {displayedDay} · {phaseLabel}", title);
        y += titleHeight + 6f * s;

        // Тепло: печка слева, полоса справа — уровень показывает сама полоса,
        // цифра больше не нужна.
        float lineThickness = Mathf.Max(3f, Mathf.Round(2.5f * s));
        float lineY = Mathf.Round(y + (barHeight - lineThickness) * 0.5f);
        float trackWidth = inner - heatIconWidth - heatIconGap;
        float trackX = x + heatIconWidth + heatIconGap;
        UiTheme.Fill(new Rect(trackX, lineY, trackWidth, lineThickness), new Color(1f, 1f, 1f, 0.22f));
        UiTheme.Fill(new Rect(trackX, lineY, trackWidth * normalizedHeat, lineThickness), UiTheme.White);

        float iconY = Mathf.Round(y + (barHeight - heatIconHeight) * 0.5f);
        DrawHeatStove(new Rect(x, iconY, heatIconWidth, heatIconHeight), 1f);
        y += barHeight;

        if (storyTitle == null)
        {
            return;
        }

        y += 6f * s;
        UiTheme.Fill(new Rect(x, y, inner, Mathf.Max(1f, UiTheme.PixelSize * 0.5f)), new Color(1f, 1f, 1f, 0.18f));
        y += 6f * s;

        GUI.Label(new Rect(x, y, inner, rowHeight), storyTitle, caption);
        y += rowHeight;

        for (int i = 0; i < storyRows.Count; i++)
        {
            float textX = x;
            int mark = storyMarks[i];
            if (mark != MarkNone)
            {
                DrawMark(new Rect(x, y + (rowHeight - markSize) * 0.5f, markSize, markSize), mark == MarkDone);
                textX += markSize + 8f * s;
            }

            GUI.Label(new Rect(textX, y, inner - (textX - x), rowHeight), storyRows[i], mark == MarkDone ? rowDone : row);
            y += rowHeight;
        }
    }

    /// <summary>Счётчик «сделано/нужно» только у задач с несколькими шагами — иначе строка остаётся короткой.</summary>
    private static string WithProgress(string label, int progress, int target)
    {
        return target > 1 ? $"{label} · {Mathf.Min(progress, target)}/{target}" : label;
    }

    /// <summary>Печка из референса, 32×27: стоит слева от полосы тепла.</summary>
    private static readonly string[] HeatStoveShape =
    {
        ".............xxxxx..............",
        ".............xxxxx..............",
        "...........xxxxxxxxxx...........",
        "...........xxxxxxxxxx....xxx....",
        ".........xxxxx....xxxxx..xxx....",
        ".........xxxxx....xxxxx..xxx....",
        ".......xxxxx........xxxxxxxx....",
        ".......xxxxx........xxxxxxxx....",
        ".....xxxx.............xxxxxx....",
        "....xxxxx.............xxxxxx....",
        "..xxxxx..................xxxxx..",
        "..xxxxx..................xxxxx..",
        "xxxxx.....x....xx....x.....xxxxx",
        "xxxxx....xx....xx....xx....xxxxx",
        "...xx...xx...xx....xx......xx...",
        "...xx...xx...xx....xx......xx...",
        "...xx...xx...xx....xx......xx...",
        "...xx....xx...xx....xx.....xx...",
        "...xx.....xx...xxx...xxx...xx...",
        "...xx.....xx....xx....xx...xx...",
        "...xx.....xx....xx....xx...xx...",
        "...xx....x....xx....xx.....xx...",
        "...xx....x....xx....xx.....xx...",
        "...xx......................xx...",
        "...xx......................xx...",
        "...xxxxxxxxxxxxxxxxxxxxxxxxxx...",
        "...xxxxxxxxxxxxxxxxxxxxxxxxxx...",
    };

    private static void DrawHeatStove(Rect area, float alpha)
    {
        float cell = Mathf.Max(1f, UiTheme.PixelSize * 0.5f);
        int columns = HeatStoveShape[0].Length;
        int rows = HeatStoveShape.Length;
        float width = columns * cell;
        float height = rows * cell;
        float originX = Mathf.Round(area.center.x - width * 0.5f);
        float originY = Mathf.Round(area.center.y - height * 0.5f);
        Color color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));

        for (int y = 0; y < rows; y++)
        {
            string line = HeatStoveShape[y];
            for (int x = 0; x < line.Length; x++)
            {
                if (line[x] != 'x')
                {
                    continue;
                }

                UiTheme.Fill(new Rect(originX + x * cell, originY + y * cell, cell, cell), color);
            }
        }
    }

    /// <summary>Пиксельный чекбокс вместо символов «✓/•»: их может не быть в шрифте.</summary>
    private static void DrawMark(Rect rect, bool done)
    {
        float pixel = Mathf.Max(1f, UiTheme.PixelSize);
        if (done)
        {
            // Сделано — сплошной приглушённый белый квадрат.
            UiTheme.Fill(rect, new Color(1f, 1f, 1f, 0.45f));
            return;
        }

        // Не сделано — тонкая белая рамка, внутри просвечивает подложка HUD.
        UiTheme.Fill(rect, new Color(1f, 1f, 1f, 0.32f));
        UiTheme.Fill(new Rect(rect.x + pixel, rect.y + pixel, rect.width - pixel * 2f, rect.height - pixel * 2f), UiTheme.Scrim);
    }

    /// <summary>Утренние задачи (фаза «Утро»), текущий заказ и часы (фаза «Смена»).</summary>
    private void BuildStoryRows()
    {
        storyTitle = null;
        storyRows.Clear();
        storyMarks.Clear();

        if (dayLoopManager == null && !HasSnapshot)
        {
            return;
        }

        if (CurrentPhase == DayLoopManager.DayState.Morning)
        {
            storyTitle = "До смены";
            System.Collections.Generic.List<DayPlan.MorningTask> tasks = DayPlans.GetMorningTasks(CurrentDay);
            for (int i = 0; i < tasks.Count; i++)
            {
                int progress = TaskProgress(tasks[i].id);
                bool done = progress >= tasks[i].target;

                // Закрытые задачи в списке не показываем: игрок видит только то, что уже доступно.
                if (!done && !MorningTaskUnlocked(tasks[i].id))
                {
                    continue;
                }

                storyRows.Add(WithProgress(tasks[i].label, progress, tasks[i].target));
                storyMarks.Add(done ? MarkDone : MarkTodo);
            }
        }
        else if (CurrentPhase == DayLoopManager.DayState.WorkShift)
        {
            // В комнате менеджера дня нет, и смена на улице начнётся заново: часы и
            // счётчик туда не переносятся, поэтому показываем старт смены, а не
            // застрявший в постоянном объекте «SnowpawStory» прошлый заказ.
            ServiceDirector service = dayLoopManager != null ? ServiceDirector.Instance : null;
            string clock = service != null ? service.Clock : "09:00";
            // В комнате менеджера дня нет, и смена на улице начнётся заново:
            // сохранённый счётчик туда не переносится, поэтому и в комнате показываем 0.
            int served = dayLoopManager != null ? dayLoopManager.CarsServed : 0;
            // В комнате менеджера дня нет, но квота идёт из плана дня — иначе HUD
            // показывает «посетителей: 0/0» до выхода на улицу.
            int quota = dayLoopManager != null
                ? dayLoopManager.RegularCarQuota
                : DayPlans.GetRegularCarQuota(CurrentDay);
            storyTitle = $"{clock} · посетителей: {served}/{quota}";

            if (service != null && service.CurrentOrder != null)
            {
                var order = service.CurrentOrder;
                string item = string.IsNullOrEmpty(order.item) ? "" : $" + {Goods.DisplayName(order.item)}";
                string who = order.isGuest ? order.displayName : "посетитель";
                storyRows.Add($"Заказ: {who} — {order.liters:0} л{item}");
                storyMarks.Add(MarkNone);
            }
        }
        else if (CurrentPhase == DayLoopManager.DayState.Evening)
        {
            storyTitle = "18:00 · Вечер";
            KotovVisit kotov = StoryDirector.Instance != null ? StoryDirector.Instance.Kotov : null;
            if (kotov != null && kotov.IsLetterWaiting)
            {
                storyRows.Add("Подобрать открытку");
                storyMarks.Add(MarkTodo);
            }
            else
            {
                storyRows.Add("Визит Котова");
                storyMarks.Add(MarkTodo);
            }
        }
        else if (CurrentPhase == DayLoopManager.DayState.NightTransition)
        {
            storyTitle = "Ночь";
            var nightTasks = DayPlans.GetNightTasks(CurrentDay);
            bool allDone = true;
            for (int i = 0; i < nightTasks.Count; i++)
            {
                int nightProgress = TaskProgress(nightTasks[i].id);
                bool done = nightProgress >= nightTasks[i].target;
                if (!done)
                {
                    allDone = false;
                    storyRows.Add(WithProgress(nightTasks[i].label, nightProgress, nightTasks[i].target));
                    storyMarks.Add(MarkTodo);
                }
            }

            if (allDone)
            {
                storyRows.Add("Лечь спать");
                storyMarks.Add(MarkTodo);
            }
        }
    }

    private static string GetPhaseLabel(DayLoopManager.DayState state)
    {
        switch (state)
        {
            case DayLoopManager.DayState.Morning: return "Утро";
            case DayLoopManager.DayState.WorkShift: return "Смена";
            case DayLoopManager.DayState.Evening: return "Вечер";
            case DayLoopManager.DayState.NightTransition: return "Ночь";
            default: return state.ToString();
        }
    }
}
