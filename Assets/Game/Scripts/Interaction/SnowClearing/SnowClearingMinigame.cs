using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Координатор мини-игры уборки сугроба: управляет курсором, блокировками игрока,
/// камерой (SnowClearingCameraRig), логикой (SnowClearingMinigameLogic) и UI (SnowClearingOverlayView).
/// </summary>
[DisallowMultipleComponent]
public sealed class SnowClearingMinigame : MonoBehaviour
{
    private const string LockId = "snow_clearing";

    private static SnowClearingMinigame instance;

    private SnowClearingGameplaySettings settings;
    private SnowClearingMinigameLogic logic;
    private SnowClearingOverlayView overlayView;
    private SnowClearingCameraRig cameraRig;

    private SnowPileInteractable activePile;
    private DayLoopManager boundDayManager;

    private StarterAssetsInputs playerInputs;
    private FirstPersonController firstPersonController;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;
    private bool previousInputCursorLocked;
    private bool previousInputLook;
    private bool previousExternalCameraControl;

    private bool active;
    private int closedFrame = -1;
    private int skipSwipeFrames;

    public static bool IsActive => instance != null && instance.active;

    /// <summary>Пока идёт мини-игра (или в кадр её закрытия по Esc), пауза не открывается.</summary>
    public static bool BlocksPauseInput => IsActive || (instance != null && instance.closedFrame == Time.frameCount);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    public static bool Begin(
        SnowPileInteractable pile,
        SnowClearingGameplaySettings settings,
        SnowClearingCameraSettings cameraSettings)
    {
        if (pile == null || !pile.isActiveAndEnabled)
        {
            return false;
        }

        SnowClearingMinigame game = EnsureInstance();
        return game.StartSession(pile, settings, cameraSettings);
    }

    public static void CancelActive()
    {
        if (instance != null && instance.active)
        {
            instance.CloseSession();
        }
    }

    private static SnowClearingMinigame EnsureInstance()
    {
        if (instance != null)
        {
            return instance;
        }

        SnowClearingMinigame found = FindFirstObjectByType<SnowClearingMinigame>(FindObjectsInactive.Include);
        if (found != null)
        {
            instance = found;
            return found;
        }

        GameObject go = new GameObject("SnowClearingMinigame");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<SnowClearingMinigame>();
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

        overlayView = new SnowClearingOverlayView();
        cameraRig = new SnowClearingCameraRig();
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

        overlayView?.Dispose();
        overlayView = null;
        cameraRig?.Dispose();
        cameraRig = null;

        if (instance == this)
        {
            instance = null;
        }
    }

    private bool StartSession(
        SnowPileInteractable pile,
        SnowClearingGameplaySettings sessionSettings,
        SnowClearingCameraSettings cameraSettings)
    {
        if (active || PauseMenu.IsPaused || AdminPanel.IsOpen || SceneLoadingScreen.IsLoading ||
            DialogueManager.IsActive || InteractionLock.IsLocked || PlayerControlLock.IsLocked)
        {
            return false;
        }

        settings = sessionSettings ?? new SnowClearingGameplaySettings();
        logic = new SnowClearingMinigameLogic(settings);
        overlayView ??= new SnowClearingOverlayView();
        cameraRig ??= new SnowClearingCameraRig();

        activePile = pile;
        active = true;
        skipSwipeFrames = 2;

        overlayView.Reset();
        InteractionLock.Add(LockId);
        PlayerControlLock.AddMoveOnly(LockId);
        LockAndCenterCursor();
        SubscribeDayManager();

        Transform viewerTransform = playerInputs != null ? playerInputs.transform : null;
        cameraRig.BeginFocus(
            pile.GetVisualBounds(),
            viewerTransform,
            pile.transform,
            cameraSettings ?? new SnowClearingCameraSettings());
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
        RestoreCursorAndLook();
        InteractionLock.Remove(LockId);
        PlayerControlLock.RemoveMoveOnly(LockId);

        SnowPileInteractable pile = activePile;
        activePile = null;
        pile?.NotifyMinigameClosed();
    }

    private void Update()
    {
        if (!active)
        {
            return;
        }

        if (activePile == null || !activePile.isActiveAndEnabled || activePile.IsClearedOrFinishing ||
            PauseMenu.IsPaused || SceneLoadingScreen.IsLoading || DialogueManager.IsActive ||
            !PlayerControlLock.IsHeldBy(LockId))
        {
            CloseSession();
            return;
        }

        EnsureCursorUnlocked();

        ReadInput(out Vector2 cursorGuiPos, out bool leftDown, out bool leftHeld, out bool cancelPressed);
        if (cancelPressed)
        {
            CloseSession();
            return;
        }

        if (skipSwipeFrames > 0)
        {
            skipSwipeFrames--;
            logic.ResetSwipeHistory();
        }

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float screenMin = Mathf.Min(Screen.width, Screen.height);
        Vector2 centerGui = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        SnowClearingMinigameLogic.InputFrame frame = new SnowClearingMinigameLogic.InputFrame(
            cursorGuiPos,
            leftDown,
            leftHeld,
            Time.unscaledTime,
            dt,
            centerGui,
            screenMin);

        SnowClearingMinigameLogic.StepResult result = logic.Step(in frame);
        overlayView.Tick(Time.unscaledDeltaTime);

        if (result.ThrowTriggered)
        {
            overlayView.TriggerThrowFeedback();
            activePile.ApplyThrow(result.ThrowCharge, result.ThrowPileProgress, result.ThrowDirectionGui);
            if (activePile.IsClearedOrFinishing)
            {
                CloseSession();
            }
        }
    }

    private void OnGUI()
    {
        if (!active || activePile == null || PauseMenu.IsPaused || AdminPanel.IsOpen ||
            SceneLoadingScreen.IsLoading || DialogueManager.IsActive)
        {
            return;
        }

        overlayView?.Draw(logic, settings, activePile.RemainingFraction);
    }

    private void LockAndCenterCursor()
    {
        playerInputs = FindFirstObjectByType<StarterAssetsInputs>();
        firstPersonController = playerInputs != null
            ? playerInputs.GetComponent<FirstPersonController>()
            : FindFirstObjectByType<FirstPersonController>();

        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;

        if (playerInputs != null)
        {
            previousInputCursorLocked = playerInputs.cursorLocked;
            previousInputLook = playerInputs.cursorInputForLook;
            playerInputs.cursorLocked = false;
            playerInputs.cursorInputForLook = false;
            ClearPlayerInputs();
        }

        if (firstPersonController != null)
        {
            previousExternalCameraControl = firstPersonController.UseExternalCameraControl;
            firstPersonController.UseExternalCameraControl = true;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        WarpCursorToCenter();
    }

    private void RestoreCursorAndLook()
    {
        if (firstPersonController != null)
        {
            firstPersonController.UseExternalCameraControl = previousExternalCameraControl;
            firstPersonController = null;
        }

        if (playerInputs != null)
        {
            playerInputs.cursorLocked = previousInputCursorLocked;
            playerInputs.cursorInputForLook = previousInputLook;
            ClearPlayerInputs();
            playerInputs = null;
        }

        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
    }

    private void ClearPlayerInputs()
    {
        playerInputs.LookInput(Vector2.zero);
        playerInputs.MoveInput(Vector2.zero);
        playerInputs.JumpInput(false);
        playerInputs.SprintInput(false);
    }

    private static void EnsureCursorUnlocked()
    {
        if (Cursor.lockState != CursorLockMode.None)
        {
            Cursor.lockState = CursorLockMode.None;
        }

        if (!Cursor.visible)
        {
            Cursor.visible = true;
        }
    }

    private static void WarpCursorToCenter()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            Mouse.current.WarpCursorPosition(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
        }
#endif
    }

    private static void ReadInput(
        out Vector2 cursorGuiPos,
        out bool leftDown,
        out bool leftHeld,
        out bool cancelPressed)
    {
#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;
        Vector2 screenPos = mouse != null ? mouse.position.ReadValue() : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        leftDown = mouse != null && mouse.leftButton.wasPressedThisFrame;
        leftHeld = mouse != null && mouse.leftButton.isPressed;
        cancelPressed = keyboard != null &&
            (keyboard.escapeKey.wasPressedThisFrame || keyboard.qKey.wasPressedThisFrame);
#else
        Vector2 screenPos = Input.mousePosition;
        leftDown = Input.GetMouseButtonDown(0);
        leftHeld = Input.GetMouseButton(0);
        cancelPressed = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Q);
#endif
        cursorGuiPos = new Vector2(screenPos.x, Screen.height - screenPos.y);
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
