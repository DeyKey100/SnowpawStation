using UnityEngine;

/// <summary>
/// Колода (поленница): E запускает мини-игру колки (ЛКМ/Пробел в зелёной зоне).
/// Полено попадает в лапы (до 3) и идёт в зачёт утренней задачи chop_logs.
/// </summary>
[DisallowMultipleComponent]
public sealed class WoodPileInteractable : MonoBehaviour, IInteractable, IInteractionAvailability
{
    [Header("References")]
    [SerializeField] private FirewoodStorage storage;
    [SerializeField, Tooltip("Необязательная точка фокуса камеры (например, на колоду). Если пусто — центр вычисляется по модели.")]
    private Transform focusPoint = null;

    [Header("Minigame")]
    [SerializeField] private WoodChoppingGameplaySettings choppingSettings = new WoodChoppingGameplaySettings();
    [SerializeField] private MinigameFocusCameraSettings cameraSettings = new MinigameFocusCameraSettings();

    private WoodPileChoppingEffects choppingEffects;
    private bool minigameActive;

    private WoodChoppingGameplaySettings Settings => choppingSettings ??= new WoodChoppingGameplaySettings();
    private MinigameFocusCameraSettings CameraSettings => cameraSettings ??= new MinigameFocusCameraSettings();

    private FirewoodStorage Storage
    {
        get
        {
            if (storage == null)
            {
                // Перезагруженная сцена: сериализованная ссылка указывает на уничтоженный дубль GameSystems.
                storage = FirewoodStorage.Active;
            }

            return storage;
        }
    }

    public bool CanInteractNow
    {
        get
        {
            FirewoodStorage s = Storage;
            return Application.IsPlaying(gameObject) && isActiveAndEnabled &&
                !minigameActive && s != null && s.CanAddFirewood && IsUnlocked();
        }
    }

    private void Awake()
    {
        if (Application.IsPlaying(gameObject))
        {
            EnsureEffects();
        }
    }

    private void OnDisable()
    {
        if (minigameActive)
        {
            minigameActive = false;
            WoodChoppingMinigame.CancelActive(this);
        }
    }

    private void OnDestroy()
    {
        choppingEffects?.Dispose();
        choppingEffects = null;
    }

    public string GetInteractPrompt()
    {
        FirewoodStorage s = Storage;
        if (s == null || !IsUnlocked())
        {
            // Записка — первая задача утра: пока её не прочли, колода просто не предлагает взаимодействие.
            return string.Empty;
        }

        return s.CanAddFirewood ? "колоть полено" : "лапы полны";
    }

    public void Interact()
    {
        if (!IsUnlocked())
        {
            Debug.Log("[Snowpaw Station] Колоть дрова пока рано: сначала записка в доме.");
            return;
        }

        FirewoodStorage s = Storage;
        if (s == null)
        {
            Debug.LogError("WoodPileInteractable: FirewoodStorage не найден.", this);
            return;
        }

        if (!CanInteractNow)
        {
            return;
        }

        if (WoodChoppingMinigame.Begin(this, Settings, CameraSettings))
        {
            minigameActive = true;
        }
    }

    public Bounds GetFocusBounds()
    {
        return MinigameFocusCameraRig.ResolveTargetBounds(transform, focusAnchor: focusPoint);
    }

    public void NotifyChopMiss()
    {
        EnsureEffects().PlayMiss(transform.position);
    }

    public void CompleteChop(bool exactHit)
    {
        Vector3 position = transform.position;
        EnsureEffects().PlayHit(position, exactHit);

        if (AddChoppedLog(Storage))
        {
            EnsureEffects().PlayLogCollected(position);
        }
    }

    public void NotifyMinigameClosed()
    {
        minigameActive = false;
    }

    internal bool TryChopImmediately()
    {
        FirewoodStorage target = Storage;
        return target != null && target.CanAddFirewood && IsUnlocked() && AddChoppedLog(target);
    }

    private WoodPileChoppingEffects EnsureEffects() => choppingEffects ??= new WoodPileChoppingEffects();

    private static bool IsUnlocked()
    {
        DayLoopManager loop = DayLoopManager.Instance;
        return loop == null || loop.IsMorningTaskUnlocked("chop_logs");
    }

    private static bool AddChoppedLog(FirewoodStorage target)
    {
        if (target == null || !target.TryAddFirewood())
        {
            return false;
        }

        DayLoopManager loop = DayLoopManager.Instance;
        if (loop != null && loop.CurrentState == DayLoopManager.DayState.Morning)
        {
            var tasks = DayPlans.GetRawMorningTasks(loop.CurrentDay);
            for (int i = 0; i < tasks.Count; i++)
            {
                if (tasks[i].id == "chop_logs")
                {
                    loop.NotifyMorningTaskDone("chop_logs");
                    break;
                }
            }
        }

        return true;
    }
}
