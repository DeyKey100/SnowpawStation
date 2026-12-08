using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Координатор мини-игры колки дров: управляет жизненным циклом сессии,
/// блокировками (InteractionLock / PlayerControlLock), камерой (MinigameFocusCameraRig),
/// вводом и связывает WoodChoppingMinigameLogic, WoodChoppingOverlayView и WoodPileInteractable.
/// </summary>
[DisallowMultipleComponent]
public sealed class WoodChoppingMinigame : MonoBehaviour
{
    private const string LockId = "chopping";

    private static WoodChoppingMinigame instance;

    private WoodChoppingGameplaySettings settings;
    private WoodChoppingMinigameLogic logic;
    private WoodChoppingOverlayView overlayView;
    private MinigameFocusCameraRig cameraRig;

    private WoodPileInteractable activePile;
    private DayLoopManager boundDayManager;

    private bool active;
    private bool rewardGranted;
    private int closedFrame = -1;

    public static bool IsActive => instance != null && instance.active;

    /// <summary>Пока идёт мини-игра (или в кадр её закрытия по Esc), меню паузы не открывается.</summary>
    public static bool BlocksPauseInput => IsActive || (instance != null && instance.closedFrame == Time.frameCount);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    public static bool Begin(
        WoodPileInteractable pile,
        WoodChoppingGameplaySettings settings,
        MinigameFocusCameraSettings cameraSettings = null)
    {
        if (pile == null || !pile.isActiveAndEnabled)
        {
            return false;
        }

        return EnsureInstance().StartSession(pile, settings, cameraSettings);
    }

    public static void CancelActive(WoodPileInteractable owner = null)
    {
        if (instance == null || !instance.active)
        {
            return;
        }

        if (owner != null && instance.activePile != owner)
        {
            return;
        }

        instance.CloseSession();
    }

    private static WoodChoppingMinigame EnsureInstance()
    {
        if (instance != null)
        {
            return instance;
        }

        WoodChoppingMinigame found = FindFirstObjectByType<WoodChoppingMinigame>(FindObjectsInactive.Include);
        if (found != null)
        {
            instance = found;
            return found;
        }

        GameObject go = new GameObject("WoodChoppingMinigame");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<WoodChoppingMinigame>();
        return instance;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        if (transform.parent == null)
        {
            DontDestroyOnLoad(gameObject);
        }

        overlayView = new WoodChoppingOverlayView();
        cameraRig = new MinigameFocusCameraRig("WoodChoppingCamera (runtime)");
    }

    private void OnDisable()
    {
        if (active)
        {
            CloseSession();
        }
    }

    private void OnDestroy()
    {
        if (active)
        {
            CloseSession();
        }

        overlayView = null;
        cameraRig?.Dispose();
        cameraRig = null;

        if (instance == this)
        {
            instance = null;
        }
    }

    private bool StartSession(
        WoodPileInteractable pile,
        WoodChoppingGameplaySettings sessionSettings,
        MinigameFocusCameraSettings cameraSettings)
    {
        if (active || pile == null || !pile.CanInteractNow ||
            PauseMenu.IsPaused || AdminPanel.IsOpen || SceneLoadingScreen.IsLoading ||
            DialogueManager.IsActive || InteractionLock.IsLocked || PlayerControlLock.IsLocked)
        {
            return false;
        }

        settings = sessionSettings ?? new WoodChoppingGameplaySettings();
        logic = new WoodChoppingMinigameLogic(settings);
        overlayView ??= new WoodChoppingOverlayView();
        cameraRig ??= new MinigameFocusCameraRig("WoodChoppingCamera (runtime)");

        activePile = pile;
        active = true;
        rewardGranted = false;

        InteractionLock.Add(LockId);
        PlayerControlLock.AddMoveOnly(LockId);
        SubscribeDayManager();

        cameraRig.BeginFocus(
            pile.GetFocusBounds(),
            pile.transform,
            cameraSettings ?? new MinigameFocusCameraSettings());
        return true;
    }

    private void CloseSession()
    {
        if (!active)
        {
            return;
        }

        active = false;
        closedFrame = Time.frameCount;

        UnsubscribeDayManager();
        cameraRig?.EndFocus();
        InteractionLock.Remove(LockId);
        PlayerControlLock.RemoveMoveOnly(LockId);

        WoodPileInteractable pile = activePile;
        activePile = null;
        logic = null;
        pile?.NotifyMinigameClosed();
    }

    private void Update()
    {
        if (!active)
        {
            return;
        }

        if (activePile == null || !activePile.isActiveAndEnabled ||
            PauseMenu.IsPaused || AdminPanel.IsOpen || SceneLoadingScreen.IsLoading ||
            DialogueManager.IsActive || !PlayerControlLock.IsHeldBy(LockId))
        {
            CloseSession();
            return;
        }

        ReadInput(out bool strikePressed, out bool cancelPressed);
        var input = new WoodChoppingMinigameLogic.InputFrame(Time.deltaTime, strikePressed, cancelPressed);
        WoodChoppingMinigameLogic.StepResult result = logic.Step(in input);

        if (result.HitTriggered && !rewardGranted)
        {
            rewardGranted = true;
            activePile.CompleteChop(result.ExactHit);
        }
        else if (result.MissTriggered)
        {
            activePile.NotifyChopMiss();
        }

        if (result.SessionFinished)
        {
            CloseSession();
        }
    }

    private void OnGUI()
    {
        if (!active || activePile == null || logic == null ||
            PauseMenu.IsPaused || AdminPanel.IsOpen ||
            SceneLoadingScreen.IsLoading || DialogueManager.IsActive)
        {
            return;
        }

        overlayView?.Draw(logic, settings);
    }

    private static void ReadInput(out bool strikePressed, out bool cancelPressed)
    {
#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;
        strikePressed = (mouse != null && mouse.leftButton.wasPressedThisFrame) ||
            (keyboard != null && keyboard.spaceKey.wasPressedThisFrame);
        cancelPressed = keyboard != null &&
            (keyboard.qKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame);
#else
        strikePressed = Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space);
        cancelPressed = Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    private void SubscribeDayManager()
    {
        UnsubscribeDayManager();
        boundDayManager = DayLoopManager.Instance;
        if (boundDayManager != null)
        {
            boundDayManager.DayStarted += HandleDayStarted;
        }
    }

    private void UnsubscribeDayManager()
    {
        if (boundDayManager != null)
        {
            boundDayManager.DayStarted -= HandleDayStarted;
            boundDayManager = null;
        }
    }

    private void HandleDayStarted(int day)
    {
        CloseSession();
    }
}
