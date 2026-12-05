using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ночные события. День 1: кресло у печи, радио шипит «Слушай метель...», заметка в блокнот, сон.
/// Дни 2-3 — сюжетные радио/ночи, после сна вызывается NotifyNightCompleted.
/// </summary>
[DisallowMultipleComponent]
public sealed class NightEvents : MonoBehaviour
{
    public static NightEvents Instance { get; private set; }

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }


    private DialogueManager dialogue;
    private bool running;

    /// <summary>Менеджер дня, на который оформлена подписка; null — подписки нет.</summary>
    private DayLoopManager dayLoop;

    public bool IsNightRunning => running;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        dialogue = StoryDirector.Instance != null ? StoryDirector.Instance.Dialogue : null;
        BindDayLoop();
    }

    private void Update()
    {
        if (dayLoop != DayLoopManager.Instance)
        {
            BindDayLoop();
        }
    }

    /// <summary>
    /// GameSystems с DayLoopManager может появиться позже (старт из интерьера):
    /// без подписки ночные события не запускаются.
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

        dayLoop.PhaseChanged += OnPhaseChanged;
        dayLoop.DayStarted += OnDayStarted;
    }

    private void UnbindDayLoop()
    {
        if (dayLoop == null)
        {
            return;
        }

        dayLoop.PhaseChanged -= OnPhaseChanged;
        dayLoop.DayStarted -= OnDayStarted;
        dayLoop = null;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        UnbindDayLoop();
    }

    private void OnDayStarted(int day)
    {
        running = false;
        RadioInteractable.Instance?.StopRadioAudio();
    }

    private void OnPhaseChanged(int day, DayLoopManager.DayState state)
    {
        if (state != DayLoopManager.DayState.NightTransition || running)
        {
            return;
        }

        running = true;
        Debug.Log($"[Snowpaw Station] Ночь дня {day}: эфир готов, ждём взаимодействия с радио/кроватью.");
    }

    /// <summary>Взаимодействие с радиоприёмником в ночную фазу.</summary>
    public void TriggerNightRadio()
    {
        int day = DayLoopManager.Instance != null ? DayLoopManager.Instance.CurrentDay : 1;
        switch (day)
        {
            case 1:
                StartNight1();
                break;
            case 2:
                StartNight2();
                break;
            default:
                DayLoopManager.Instance?.NotifyNightTaskDone("radio");
                break;
        }
    }

    private void StartNight1()
    {
        running = true;
        DialogueScript s = StoryDialogues.Night1Radio();
        if (dialogue != null)
        {
            dialogue.Show(s);
            dialogue.DialogueFinished += OnNight1Finished;
        }
    }

    private void OnNight1Finished(DialogueScript finished)
    {
        if (finished == null || finished.id != "night1_radio")
        {
            return;
        }

        if (dialogue != null)
        {
            dialogue.DialogueFinished -= OnNight1Finished;
        }

        DayLoopManager.Instance?.NotifyNightTaskDone("radio");
        GameState.AddShiftLog(StoryDialogues.NightNote(1));
        Debug.Log("[Snowpaw Station] Ночное радио дня 1 прослушано. Задача 'radio' закрыта.");
    }

    private void StartNight2()
    {
        running = true;
        DialogueScript s = StoryDialogues.Night2Radio();
        if (dialogue != null)
        {
            dialogue.Show(s);
            dialogue.DialogueFinished += OnNight2Finished;
        }
    }

    private void OnNight2Finished(DialogueScript finished)
    {
        if (finished == null || finished.id != "night2_radio")
        {
            return;
        }

        if (dialogue != null)
        {
            dialogue.DialogueFinished -= OnNight2Finished;
        }

        DayLoopManager.Instance?.NotifyNightTaskDone("radio");
        GameState.AddShiftLog(StoryDialogues.NightNote(2));
        Debug.Log("[Snowpaw Station] Ночное радио дня 2 прослушано. Задача 'radio' закрыта.");
    }

    /// <summary>Ночь завершена (сон в кровати) → следующий день.</summary>
    public void FinishNight()
    {
        if (!running && DayLoopManager.Instance != null && DayLoopManager.Instance.CurrentState != DayLoopManager.DayState.NightTransition)
        {
            return;
        }

        running = false;
        if (dialogue != null)
        {
            dialogue.DialogueFinished -= OnNight1Finished;
            dialogue.DialogueFinished -= OnNight2Finished;
        }

        DayLoopManager.Instance?.NotifyNightCompleted();
    }

    internal void CancelForDaySkip()
    {
        running = false;
        RadioInteractable.Instance?.StopRadioAudio();
        if (dialogue != null)
        {
            dialogue.DialogueFinished -= OnNight1Finished;
            dialogue.DialogueFinished -= OnNight2Finished;
        }
    }

    internal void SkipNightTasks(DayLoopManager loop)
    {
        CancelForDaySkip();
        foreach (NightTaskDef task in DayPlans.GetRawNightTasks(loop.CurrentDay))
        {
            int remaining = task.target - loop.GetTaskProgress(task.id);
            if (task.required && remaining > 0)
            {
                loop.NotifyNightTaskDone(task.id, remaining);
            }
        }

        GameState.AddShiftLog(StoryDialogues.NightNote(loop.CurrentDay));
    }

    // Заглушки ночи дня 3 (силуэт/следы/финальная карта) — вне текущего этапа (день 1).
    public void HideSilhouette() { }
    public void GoOutAtNight3() { }
    public void ShowSliceEnd() { }
}
