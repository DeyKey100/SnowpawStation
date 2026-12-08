using UnityEngine;

/// <summary>Лопата на стене магазина: доступна после записки и остаётся у игрока.</summary>
[DisallowMultipleComponent]
public sealed class ShovelInteractable : MonoBehaviour, IInteractable, IInteractionAvailability
{
    public const string HighlightShownEventId = "shovel_highlight_shown";

    private Renderer[] cachedRenderers;
    private ProximityInteractable marker;
    private InteractableHighlight highlight;

    public bool CanInteractNow => isActiveAndEnabled && !GameState.HasShovel &&
        GameState.IsDayEventDone(KeeperNoteInteractable.ReadEventId) &&
        !DialogueManager.IsActive && !InteractionLock.IsLocked &&
        !PauseMenu.IsPaused && !SceneLoadingScreen.IsLoading;

    /// <summary>
    /// День 1: записку дочитали (диалог закрыт), а лопата ещё на стене — один раз запускаем
    /// подсветку, чтобы игрок увидел, где она висит и что её можно взять.
    /// </summary>
    private bool ShouldStartHighlight => !GameState.HasShovel && IsFirstDay &&
        GameState.IsDayEventDone(KeeperNoteInteractable.ReadEventId) &&
        !GameState.IsDayEventDone(HighlightShownEventId) &&
        !DialogueManager.IsActive && !SceneLoadingScreen.IsLoading;

    private static bool IsFirstDay
    {
        get
        {
            DayLoopManager loop = DayLoopManager.Instance;
            return loop == null || loop.CurrentDay == 1;
        }
    }

    private void Awake()
    {
        cachedRenderers = GetComponentsInChildren<Renderer>(true);
        TryGetComponent(out marker);
        if (!TryGetComponent(out highlight))
        {
            highlight = gameObject.AddComponent<InteractableHighlight>();
        }
        // Крюк остаётся на стене и после того, как лопату сняли: его не подсвечиваем.
        highlight.SetExcludedNameParts("Hook");
        highlight.SetMaxCycles(2);
    }

    private void OnEnable()
    {
        GameState.FlagsChanged += RefreshVisibility;
        RefreshVisibility();
    }

    private void OnDisable()
    {
        GameState.FlagsChanged -= RefreshVisibility;
    }

    private void Update()
    {
        if (ShouldStartHighlight)
        {
            GameState.MarkDayEventOnce(HighlightShownEventId);
            highlight.SetHighlighted(true);
        }
        else if (highlight.IsHighlighted && (GameState.HasShovel || SceneLoadingScreen.IsLoading))
        {
            // Лопату взяли или пошла загрузка сцены — контур гасим сразу.
            highlight.SetHighlighted(false, true);
        }
    }

    public string GetInteractPrompt() => CanInteractNow ? "взять лопату" : string.Empty;

    public void Interact()
    {
        if (!CanInteractNow)
        {
            return;
        }

        GameState.TryTakeShovel();
    }

    private void RefreshVisibility()
    {
        // Keep this component active so ResetRun can put the shovel back on the wall.
        bool visible = !GameState.HasShovel;
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] != null)
            {
                cachedRenderers[i].enabled = visible;
            }
        }
        if (marker != null)
        {
            marker.enabled = visible;
        }
        if (!visible && highlight != null)
        {
            highlight.SetHighlighted(false, true);
        }
    }
}
