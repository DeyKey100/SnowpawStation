using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class AdminPanel : MonoBehaviour
{
    private const string LockId = "admin_panel";
    private const float PanelWidth = 660f;
    private const float PanelHeight = 548f;
    private const float ContentWidth = PanelWidth - 40f;
    private const float HalfWidth = (ContentWidth - 8f) / 2f;
    private const float RightColumn = 20f + HalfWidth + 8f;

    public static bool IsOpen { get; private set; }
    internal static bool BlocksPauseInput => IsOpen || closedFrame == Time.frameCount;
    private static int closedFrame = -1;

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsOpen = false;
        closedFrame = -1;
    }


    private bool open;
    private float previousTimeScale;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;
    private StarterAssetsInputs playerInputs;
    private bool previousInputCursorLock;
    private bool previousInputLook;
    private string message;
    private bool showTools;

    private GUIStyle titleStyle;
    private GUIStyle labelStyle;
    private GUIStyle taskStyle;
    private GUIStyle messageStyle;
    private GUIStyle buttonStyle;

    private void Update()
    {
        if (open && (SceneLoadingScreen.IsLoading || EscapePressed()))
        {
            Close();
            return;
        }

        if (!TogglePressed())
        {
            return;
        }

        if (open)
        {
            Close();
        }
        else if (!PauseMenu.IsPaused && !SceneLoadingScreen.IsLoading &&
                 !PlayerControlLock.IsHeldBy("chopping") && !FuelingMinigame.IsActive &&
                 !SnowClearingMinigame.IsActive)
        {
            // DayLoopManager живёт в уличной сцене и в интерьере, запущенном
            // напрямую, его нет — панель всё равно должна открываться.
            Open();
        }
    }

    private static bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    private static bool TogglePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.backquoteKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.BackQuote);
#endif
    }

    private void Open()
    {
        open = IsOpen = true;
        message = string.Empty;
        previousTimeScale = Time.timeScale;
        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        playerInputs = FindFirstObjectByType<StarterAssetsInputs>();
        if (playerInputs != null)
        {
            previousInputCursorLock = playerInputs.cursorLocked;
            previousInputLook = playerInputs.cursorInputForLook;
            playerInputs.cursorLocked = false;
            playerInputs.cursorInputForLook = false;
            playerInputs.LookInput(Vector2.zero);
            playerInputs.JumpInput(false);
        }

        InteractionLock.Add(LockId);
        PlayerControlLock.Add(LockId);
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Close()
    {
        if (!open)
        {
            return;
        }

        open = IsOpen = false;
        closedFrame = Time.frameCount;
        InteractionLock.Remove(LockId);
        PlayerControlLock.Remove(LockId);
        Time.timeScale = previousTimeScale;
        if (playerInputs != null)
        {
            playerInputs.cursorLocked = previousInputCursorLock;
            playerInputs.cursorInputForLook = previousInputLook;
            playerInputs.LookInput(Vector2.zero);
        }

        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
    }

    private void OnDisable() => Close();

    private void OnGUI()
    {
        if (!open || SceneLoadingScreen.IsCoveringScreen)
        {
            return;
        }

        EnsureStyles();
        int previousDepth = GUI.depth;
        GUI.depth = -100;
        Matrix4x4 previousMatrix = GUI.matrix;
        UiTheme.Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f));
        float scale = Mathf.Min(1f, Mathf.Min(Screen.width / (PanelWidth + 24f), Screen.height / (PanelHeight + 24f)));
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - PanelWidth * scale) * 0.5f,
            (Screen.height - PanelHeight * scale) * 0.5f, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));

        DayLoopManager loop = DayLoopManager.Instance;
        StationHeatSystem heat = StationHeatSystem.Active;
        StoryDirector story = StoryDirector.Instance;

        UiTheme.Frame(new Rect(0f, 0f, PanelWidth, PanelHeight), UiTheme.Night, UiTheme.Frost);
        GUI.Label(new Rect(20f, 14f, ContentWidth, 32f), "Чит-меню  [~]", titleStyle);
        string progress = loop != null
            ? $"День {loop.CurrentDay}/{DayPlans.DayCount} · {PhaseName(loop)}"
            : "Дневной цикл недоступен";
        string heatText = heat != null ? $"{heat.CurrentHeat:0.#}%" : "—";
        GUI.Label(new Rect(20f, 48f, ContentWidth, 26f), $"{progress}   |   Тепло: {heatText}", labelStyle);

        if (Button(new Rect(20f, 82f, HalfWidth, 34f), "Дни и задачи", showTools))
        {
            showTools = false;
            message = string.Empty;
        }
        if (Button(new Rect(RightColumn, 82f, HalfWidth, 34f), "Инструменты", !showTools))
        {
            showTools = true;
            message = string.Empty;
        }

        if (showTools)
        {
            DrawTools(heat);
        }
        else if (loop != null && story != null)
        {
            DrawDayControls(loop, story);
        }
        else
        {
            GUI.Label(new Rect(20f, 136f, ContentWidth, 52f),
                "Для тестирования дней запустите игру из сцены StationMain.", taskStyle);
        }

        GUI.Label(new Rect(20f, 444f, ContentWidth, 48f), message, messageStyle);
        if (Button(496f, "Закрыть  [Esc / ~]"))
        {
            Close();
        }

        GUI.matrix = previousMatrix;
        GUI.depth = previousDepth;
    }

    private static string PhaseName(DayLoopManager loop)
    {
        if (loop.IsSliceCompleted)
        {
            return "Финал";
        }

        return loop.CurrentState switch
        {
            DayLoopManager.DayState.Morning => "Утро",
            DayLoopManager.DayState.WorkShift => "Смена",
            DayLoopManager.DayState.Evening => "Вечер",
            _ => "Ночь",
        };
    }

    private void DrawDayControls(DayLoopManager loop, StoryDirector story)
    {
        float dayWidth = (ContentWidth + 8f) / DayPlans.DayCount;
        for (int day = 1; day <= DayPlans.DayCount; day++)
        {
            string text = day == loop.CurrentDay ? $"День {day} заново" : $"Запустить день {day}";
            if (Button(new Rect(20f + (day - 1) * dayWidth, 130f, dayWidth - 8f, 34f), text))
            {
                StartTestDay(loop, story, day, resetRun: true);
                return;
            }
        }

        GUI.Label(new Rect(20f, 170f, ContentWidth, 24f),
            "Запуск дня сбрасывает письма, журнал и запасы.", messageStyle);
        if (Button(198f, "Следующий день (сохранить прогресс)", loop.CurrentDay < DayPlans.DayCount))
        {
            StartTestDay(loop, story, loop.CurrentDay + 1, resetRun: false);
            return;
        }

        switch (loop.CurrentState)
        {
            case DayLoopManager.DayState.Morning:
                DrawMorning(loop, story);
                break;
            case DayLoopManager.DayState.WorkShift:
                DrawShift(loop, story);
                break;
            case DayLoopManager.DayState.Evening:
                bool letterWaiting = story.Kotov.IsLetterWaiting;
                if (Button(254f, letterWaiting ? "Подобрать открытку → ночь" : "Пропустить визит и получить письмо"))
                {
                    story.Dialogue.DiscardForDaySkip();
                    story.Kotov.SkipVisit(loop.CurrentDay);
                    message = "Письмо получено.";
                }
                break;
            case DayLoopManager.DayState.NightTransition:
                DrawNight(loop, story);
                break;
        }
    }

    private void DrawMorning(DayLoopManager loop, StoryDirector story)
    {
        const float actionWidth = 160f;
        const float rowHeight = 42f;
        float y = 236f;
        foreach (MorningTaskDef task in DayPlans.GetRawMorningTasks(loop.CurrentDay))
        {
            int progress = loop.GetTaskProgress(task.id);
            bool done = progress >= task.target;
            bool unlocked = loop.IsMorningTaskUnlocked(task.id);
            string prefix = task.required ? $"{progress}/{task.target}  " : "";
            GUI.Label(new Rect(20f, y, ContentWidth - actionWidth - 12f, rowHeight), prefix + task.label, taskStyle);
            string action = !task.required ? "—" : done ? "Готово" : unlocked ? "Пропустить" : "Закрыто";
            if (Button(new Rect(PanelWidth - 20f - actionWidth, y + 4f, actionWidth, 34f), action,
                    task.required && !done && unlocked))
            {
                FinishReadingNote(story.Dialogue);
                SkipMorningTask(loop, story, task);
                message = $"Засчитано: {task.label}.";
                return;
            }

            y += rowHeight;
        }

        if (Button(y, "Пропустить утро → смена"))
        {
            FinishReadingNote(story.Dialogue);
            foreach (MorningTaskDef task in DayPlans.GetRawMorningTasks(loop.CurrentDay))
            {
                if (task.required && loop.GetTaskProgress(task.id) < task.target)
                {
                    SkipMorningTask(loop, story, task);
                }
            }
            message = "Обязательные задачи утра засчитаны.";
        }
    }

    private static void FinishReadingNote(DialogueManager dialogue)
    {
        if (dialogue.Current?.id == "keeper_note")
        {
            dialogue.Abort();
        }
    }

    private static void SkipMorningTask(DayLoopManager loop, StoryDirector story, MorningTaskDef task)
    {
        switch (task.id)
        {
            case "note_read":
                KeeperNoteInteractable.SkipReading();
                return;
            case "stove_lit":
                if (!loop.StoveFueledToday)
                {
                    StationHeatSystem.Active?.FeedStove();
                    loop.NotifyStoveFueled();
                }
                break;
            case "woodshed_6":
                story.AddToWoodShed(StoryDirector.MaxWoodShed - story.WoodShedCount);
                break;
            default:
                if (task.id.StartsWith("snow", System.StringComparison.Ordinal))
                {
                    story.GetComponent<SnowPileSpawner>()?.SkipTask(task.id);
                }
                break;
        }

        int remaining = task.target - loop.GetTaskProgress(task.id);
        if (remaining > 0)
        {
            loop.NotifyMorningTaskDone(task.id, remaining);
        }
    }

    private void DrawShift(DayLoopManager loop, StoryDirector story)
    {
        ServiceDirector service = story.Service;
        ServiceDirector.Order order = service.CurrentOrder;
        string guests = loop.AreAllGuestsServed ? "гости обслужены" : "есть сюжетные гости";
        GUI.Label(new Rect(20f, 236f, ContentWidth, 28f),
            $"Машины: {loop.CarsServed}/{loop.RegularCarQuota} · {guests}", taskStyle);
        string orderText = order != null ? $"{order.displayName} · {order.liters:0} л" : "Нет активного заказа";
        if (order != null && !string.IsNullOrEmpty(order.item))
        {
            orderText += $" + {Goods.DisplayName(order.item)}";
        }
        GUI.Label(new Rect(20f, 264f, ContentWidth, 36f), orderText, taskStyle);
        if (Button(302f, "Пропустить текущий заказ", service.CanSkipCurrentOrder) && service.TrySkipCurrentOrder())
        {
            message = "Очередь заказов продвинулась.";
        }
        if (Button(346f, "Пропустить оставшиеся заказы → вечер"))
        {
            service.SkipRemainingShift(loop);
            message = "Смена завершена.";
        }
    }

    private void DrawNight(DayLoopManager loop, StoryDirector story)
    {
        if (loop.IsSliceCompleted)
        {
            GUI.Label(new Rect(20f, 236f, ContentWidth, 44f), "Все дни завершены. Выберите день для нового теста.", taskStyle);
            return;
        }

        float y = 236f;
        foreach (NightTaskDef task in DayPlans.GetRawNightTasks(loop.CurrentDay))
        {
            GUI.Label(new Rect(20f, y, ContentWidth, 34f),
                $"{loop.GetTaskProgress(task.id)}/{task.target}  {task.label}", labelStyle);
            y += 34f;
        }
        if (Button(y, "Засчитать ночные задачи", !loop.NightTasksCompleted))
        {
            story.Dialogue.DiscardForDaySkip();
            story.Night.SkipNightTasks(loop);
            message = "Ночные задачи засчитаны. Теперь можно лечь спать.";
        }

        string next = loop.CurrentDay < DayPlans.DayCount ? "следующий день" : "финал";
        if (Button(y + 40f, $"Пропустить ночь → {next}"))
        {
            Close();
            FindAnyObjectByType<BedInteractable>()?.CancelSleep();
            story.Dialogue.DiscardForDaySkip();
            story.Night.SkipNightTasks(loop);
            loop.NotifyNightCompleted();
        }
    }

    private void StartTestDay(DayLoopManager loop, StoryDirector story, int day, bool resetRun)
    {
        Close();
        FindAnyObjectByType<BedInteractable>()?.CancelSleep();
        story.Night.CancelForDaySkip();
        FinishReadingNote(story.Dialogue);
        story.Dialogue.DiscardForDaySkip();
        if (resetRun)
        {
            story.ResetForDayTest();
        }

        loop.StartDay(day);
        if (day > 1 && !GameState.HasShovel)
        {
            if (!GameState.IsDayEventDone(KeeperNoteInteractable.ReadEventId))
            {
                KeeperNoteInteractable.SkipReading();
            }
            GameState.TryTakeShovel();
        }
    }

    private void DrawTools(StationHeatSystem heat)
    {
        if (Button(132f, "Быстро расчистить снег"))
        {
            SnowPileSpawner spawner = FindAnyObjectByType<SnowPileSpawner>();
            int count = spawner != null ? spawner.ClearActivePilesImmediately() : 0;
            message = count > 0 ? $"Расчищено сугробов: {count}." : "Нет доступных сугробов. Проверьте задачи утра или выйдите во двор.";
        }
        else if (Button(172f, "Быстро нарубить одно полено"))
        {
            WoodPileInteractable woodPile = FindAnyObjectByType<WoodPileInteractable>();
            message = woodPile != null && woodPile.TryChopImmediately()
                ? "Полено добавлено в запас." : "Колода недоступна, лапы полны или нужно прочитать записку.";
        }

        if (heat != null)
        {
            if (Button(new Rect(20f, 212f, HalfWidth, 34f), "Тепло −10"))
            {
                heat.ResetHeat(heat.CurrentHeat - 10f);
                message = "Тепло уменьшено.";
            }
            if (Button(new Rect(RightColumn, 212f, HalfWidth, 34f), "Тепло +10"))
            {
                heat.ResetHeat(heat.CurrentHeat + 10f);
                message = "Тепло увеличено.";
            }
        }

        // Bayer Dither включён в PC_Renderer.asset; старый PS1-переключатель удалён.
        PsxLowResolution psx = PsxLowResolution.Instance;
        if (psx != null)
        {
            string psxLabel = PsxLowResolution.IsActive
                ? $"PS1-эффект: вкл ({psx.TargetHeight}p)  [F9]"
                : "PS1-эффект: выкл  [F9]";
            if (Button(252f, psxLabel))
            {
                psx.SetEnabled(!PsxLowResolution.IsActive);
                message = PsxLowResolution.IsActive ? "Эффект включён." : "Эффект выключен.";
            }

            if (Button(292f, "Сменить разрешение кадра"))
            {
                psx.SetTargetHeight(NextPsxHeight(psx.TargetHeight));
                message = $"Кадр: {psx.TargetHeight} строк.";
            }

            string aspectLabel = psx.CurrentAspectMode == PsxLowResolution.AspectMode.Pillarbox
                ? "Кадр: 4:3 с полями"
                : "Кадр: во весь экран";
            if (Button(332f, aspectLabel))
            {
                psx.SetAspectMode(psx.CurrentAspectMode == PsxLowResolution.AspectMode.Pillarbox
                    ? PsxLowResolution.AspectMode.FollowScreen
                    : PsxLowResolution.AspectMode.Pillarbox);
                message = "Формат кадра изменён.";
            }
        }

        if (Button(372f, "Открыть Дневник"))
        {
            // Сначала снимаем блокировку чит-меню, иначе TryOpen отклонит открытие.
            Close();
            if (!NotebookUI.TryOpen())
            {
                Open();
                message = "Дневник недоступен: завершите диалог или другое взаимодействие.";
            }
        }

        if (Button(412f, "Удалить сохранения"))
        {
            Close();
            SaveService.DeleteProgress();
            MenuBootstrap.ReturnToMenu();
        }
    }

    private bool Button(float y, string text, bool enabled = true) =>
        Button(new Rect(20f, y, ContentWidth, 34f), text, enabled);

    private bool Button(Rect rect, string text, bool enabled = true)
    {
        bool previousEnabled = GUI.enabled;
        GUI.enabled = previousEnabled && enabled;
        bool pressed = GUI.Button(rect, text, buttonStyle);
        GUI.enabled = previousEnabled;
        return pressed;
    }

    /// <summary>Следующая ступень разрешения кадра по кругу: от самого грубого к 240.</summary>
    private static int NextPsxHeight(int current)
    {
        switch (current)
        {
            case 96: return 120;
            case 120: return 144;
            case 144: return 180;
            case 180: return 240;
            default: return 96;
        }
    }

    private void EnsureStyles()
    {
        if (titleStyle != null)
        {
            return;
        }

        titleStyle = UiTheme.Label(24f, UiTheme.Text, FontStyle.Bold, scaleWithScreen: false);
        labelStyle = UiTheme.Label(17f, UiTheme.Ice, scaleWithScreen: false);
        taskStyle = UiTheme.Label(16f, UiTheme.Text, alignment: TextAnchor.MiddleLeft, wordWrap: true, scaleWithScreen: false);
        messageStyle = UiTheme.Label(16f, UiTheme.Cream, wordWrap: true, scaleWithScreen: false);
        buttonStyle = new GUIStyle(GUI.skin.button)
        {
            font = UiTheme.Font,
            fontSize = 16,
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(10, 10, 4, 4),
        };
    }
}
