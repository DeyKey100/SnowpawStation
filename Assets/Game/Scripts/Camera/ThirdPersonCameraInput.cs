using StarterAssets;
using Unity.Cinemachine;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Орбитальная камера третьего лица (CM3 CinemachineOrbitalFollow, BindingMode = WorldSpace).
/// Читает Look из StarterAssetsInputs и сам крутит оси орбиты:
/// - вращение глушится в паузе, при полном PlayerControlLock, на загрузке, в админке и без залоченного курсора;
/// - в диалоге вращение сильно ограничено: небольшой поворот цели камеры, который подхватывает диалоговая камера;
/// - возврат к центру ограниченного обзора включается только когда персонаж идёт;
/// - чувствительность мыши и инверсия Y берутся из CameraControlSettings (меню паузы).
/// Регистрируется в FirstPersonController как внешняя камера, чтобы ApplyFacing/SetFacingYaw
/// (разворот у Котова, восстановление вида после смены сцены) крутили эту орбиту.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CinemachineCamera))]
[RequireComponent(typeof(CinemachineOrbitalFollow))]
public sealed class ThirdPersonCameraInput : MonoBehaviour, FirstPersonController.IExternalCamera
{
    private const string KeyboardMouseScheme = "KeyboardMouse";
    private const float LookSnapThreshold = 0.005f;

    [Header("Ссылки (пусто — найдутся по тегу Player)")]
    [SerializeField] private FirstPersonController player;
    [SerializeField] private Transform cameraTarget;

    [Header("Скорость вращения")]
    [SerializeField, Tooltip("Градусов орбиты на единицу Look от мыши (Look уже масштабирован ×0.05).")]
    private float mouseDegreesPerUnit = 0.5f;
    [SerializeField, Tooltip("Множитель стика: Look стика ×300, умножается на deltaTime.")]
    private float gamepadScale = 0.5f;
    [SerializeField, Min(0f), Tooltip("Плавность доводки орбиты за мышью/стиком (0 — без сглаживания).")]
    private float smoothing = 12f;

    [Header("Пресеты")]
    [SerializeField, Tooltip("Обязательный базовый пресет сцены (угол, наклон и зум).")]
    private CameraZonePreset defaultPreset = null;

    [Header("Ограничение обзора")]
    [SerializeField, Min(0f), Tooltip("Максимальный поворот влево/вправо от текущего направления камеры.")]
    private float horizontalYawLimit = 22.5f;
    [SerializeField, Min(0f), Tooltip("Максимальный поворот вверх/вниз от исходного наклона камеры.")]
    private float verticalPitchLimit = 5f;

    [Header("Возврат к центру обзора")]
    [SerializeField, Tooltip("Минимальная горизонтальная скорость (м/с), при которой включается recentering.")]
    private float recenterMinSpeed = 0.5f;

    [Header("Диалог: ограниченный обзор")]
    [SerializeField, Range(0f, 1f)] private float dialogueSensitivity = 0.35f;
    [SerializeField, Min(0f)] private float dialogueYawLimit = 20f;
    [SerializeField, Min(0f)] private float dialoguePitchLimit = 8f;
    [SerializeField, Min(0.1f)] private float dialogueReturnSpeed = 4f;

    private CinemachineCamera vcam;
    private CinemachineOrbitalFollow orbit;
    private StarterAssetsInputs input;
    private CharacterController controller;
    private float corridorYawCenter;
    private float pitchCenter;
    private float targetYaw;
    private float targetPitch;
    private bool hasLookTarget;
    private bool hasFocus = true;
    private bool skipNextInput;
    private bool initialized;
    private CameraZonePreset activePreset;
    private float syncedYaw;
    private float syncedPitch;
    private float syncedRadius;
#if ENABLE_INPUT_SYSTEM
    private PlayerInput playerInput;
#endif
    private Vector2 dialogueOffset;

    public float Yaw => orbit != null ? orbit.HorizontalAxis.Value : 0f;
    public float Pitch => orbit != null ? orbit.VerticalAxis.Value : 0f;
    public float OrbitRadius => orbit != null ? orbit.Radius : 0f;
    public bool HasPendingLook => hasLookTarget;
    public CameraZonePreset DefaultPreset => defaultPreset;
    public CameraZonePreset ActivePreset => activePreset;

    public bool IsDefaultPreset(CameraZonePreset preset) =>
        preset == null || ReferenceEquals(preset, defaultPreset);

    private void Awake()
    {
        EnsureInitialized();
    }

    private bool EnsureInitialized()
    {
        if (vcam == null)
        {
            vcam = GetComponent<CinemachineCamera>();
        }

        if (orbit == null)
        {
            orbit = GetComponent<CinemachineOrbitalFollow>();
        }

        if (orbit == null)
        {
            return false;
        }

        if (initialized)
        {
            return true;
        }

        if (defaultPreset == null)
        {
            Debug.LogError($"{nameof(ThirdPersonCameraInput)} on {name} requires {nameof(defaultPreset)}.", this);
            enabled = false;
            return false;
        }

        initialized = true;
        ApplyPreset(defaultPreset, true);
        return true;
    }

    private void SetYawRange(float center)
    {
        InputAxis horizontal = orbit.HorizontalAxis;
        float normalizedCenter = NormalizeAngle(center);
        float yawLimit = Mathf.Max(0f, horizontalYawLimit);
        horizontal.Wrap = false;
        horizontal.Range = new Vector2(normalizedCenter - yawLimit, normalizedCenter + yawLimit);
        horizontal.Center = normalizedCenter;
        horizontal.Value = horizontal.ClampValue(horizontal.Value);
        orbit.HorizontalAxis = horizontal;
    }

    private void SetPitchRange(float center)
    {
        InputAxis vertical = orbit.VerticalAxis;
        float clampedCenter = ClampPitch(center);
        float pitchLimit = Mathf.Max(0f, verticalPitchLimit);
        vertical.Wrap = false;
        vertical.Range = new Vector2(clampedCenter - pitchLimit, clampedCenter + pitchLimit);
        vertical.Center = clampedCenter;
        vertical.Value = vertical.ClampValue(vertical.Value);
        orbit.VerticalAxis = vertical;
    }

    private float AlignToCorridor(float yaw)
    {
        return corridorYawCenter + Mathf.DeltaAngle(corridorYawCenter, yaw);
    }

    private static float ClampPitch(float pitch)
    {
        return Mathf.Clamp(pitch, -85f, 85f);
    }

    private static float NormalizeAngle(float angle)
    {
        angle %= 360f;
        if (angle > 180f) angle -= 360f;
        if (angle < -180f) angle += 360f;
        return angle;
    }

    private void OnEnable()
    {
        hasFocus = Application.isFocused;
        skipNextInput = true;
        CancelLookSmoothing();
        ResolvePlayer();
    }

    private void OnDisable()
    {
        CancelLookSmoothing();
        if (player != null && ReferenceEquals(player.ExternalCamera, this))
        {
            player.ExternalCamera = null;
        }

        dialogueOffset = Vector2.zero;
        ApplyDialogueOffset();
    }

    private void OnApplicationFocus(bool focused)
    {
        hasFocus = focused;
        skipNextInput = true;
        CancelLookSmoothing();
    }

    private void Update()
    {
        SyncActivePresetIfModified();

        if (player == null && !ResolvePlayer())
        {
            return;
        }

        if (DialogueManager.IsActive && !PlayerControlLock.IsLocked)
        {
            CancelLookSmoothing();
            orbit.HorizontalAxis.Recentering.Enabled = false;
            orbit.VerticalAxis.Recentering.Enabled = false;

            if (CanReadLook())
            {
                if (skipNextInput)
                {
                    skipNextInput = false;
                    return;
                }

                Vector2 dialogueDelta = ReadLookDelta();
                dialogueOffset += dialogueDelta * dialogueSensitivity;
                dialogueOffset.x = Mathf.Clamp(dialogueOffset.x, -dialogueYawLimit, dialogueYawLimit);
                dialogueOffset.y = Mathf.Clamp(dialogueOffset.y, -dialoguePitchLimit, dialoguePitchLimit);
                ApplyDialogueOffset();
            }
            else
            {
                skipNextInput = true;
            }

            return;
        }

        ReturnDialogueOffset();

        bool cameraLocked = PlayerControlLock.IsLocked || IsOverriddenByAnotherCamera();
        if (cameraLocked || !CanReadLook())
        {
            CancelLookSmoothing();
            bool recenterAllowed = IsMoving() && !cameraLocked;
            orbit.HorizontalAxis.Recentering.Enabled = recenterAllowed;
            orbit.VerticalAxis.Recentering.Enabled = recenterAllowed;
            skipNextInput = true;
            return;
        }

        if (skipNextInput)
        {
            skipNextInput = false;
        }
        else
        {
            Vector2 delta = ReadLookDelta();
            if (delta.sqrMagnitude >= 1e-6f)
            {
                ApplyLookInput(delta);
            }
        }

        StepLookSmoothing(Time.deltaTime);

        bool allowRecenter = IsMoving() && !hasLookTarget;
        orbit.HorizontalAxis.Recentering.Enabled = allowRecenter;
        orbit.VerticalAxis.Recentering.Enabled = allowRecenter;
    }

    /// <summary>Смещает целевой угол обзора внутри коридора камеры.</summary>
    public void ApplyLookInput(Vector2 delta)
    {
        if (orbit == null)
        {
            return;
        }

        if (!hasLookTarget)
        {
            targetYaw = orbit.HorizontalAxis.Value;
            targetPitch = orbit.VerticalAxis.Value;
        }

        targetYaw = orbit.HorizontalAxis.ClampValue(targetYaw + delta.x);
        targetPitch = orbit.VerticalAxis.ClampValue(targetPitch + delta.y);
        hasLookTarget = true;
        orbit.HorizontalAxis.CancelRecentering();
        orbit.VerticalAxis.CancelRecentering();
    }

    /// <summary>Плавно подтягивает оси орбиты к целевому углу (FPS-независимо).</summary>
    public void StepLookSmoothing(float deltaTime)
    {
        if (orbit == null || !hasLookTarget)
        {
            return;
        }

        float blend;
        if (smoothing <= 0f)
        {
            blend = 1f;
        }
        else if (deltaTime <= 0f)
        {
            return;
        }
        else
        {
            blend = 1f - Mathf.Exp(-smoothing * deltaTime);
        }

        float nextYaw = orbit.HorizontalAxis.ClampValue(
            Mathf.Lerp(orbit.HorizontalAxis.Value, targetYaw, blend));
        float nextPitch = orbit.VerticalAxis.ClampValue(
            Mathf.Lerp(orbit.VerticalAxis.Value, targetPitch, blend));

        if (blend >= 1f ||
            (Mathf.Abs(targetYaw - nextYaw) <= LookSnapThreshold &&
             Mathf.Abs(targetPitch - nextPitch) <= LookSnapThreshold))
        {
            nextYaw = targetYaw;
            nextPitch = targetPitch;
            hasLookTarget = false;
        }

        orbit.HorizontalAxis.Value = nextYaw;
        orbit.VerticalAxis.Value = nextPitch;
    }

    public void SetDefaultPreset(CameraZonePreset preset, bool applyNow = true)
    {
        if (preset == null)
        {
            Debug.LogError($"{nameof(ThirdPersonCameraInput)} on {name} requires {nameof(defaultPreset)}.", this);
            defaultPreset = null;
            enabled = false;
            return;
        }

        bool wasInitialized = initialized;
        bool wasUsingDefault = activePreset == null || ReferenceEquals(activePreset, defaultPreset);
        defaultPreset = preset;
        enabled = true;
        if (!EnsureInitialized())
        {
            return;
        }

        if (wasInitialized && applyNow && wasUsingDefault)
        {
            ResetToDefault(true);
        }
    }

    public void ApplyPreset(CameraZonePreset preset, bool snap)
    {
        if (preset == null)
        {
            ResetToDefault(snap);
            return;
        }

        if (!EnsureInitialized())
        {
            return;
        }

        activePreset = preset;
        RecordPresetSnapshot(preset);
        ApplyCorridor(preset.Yaw, preset.Pitch, preset.OrbitRadius, true, snap);
    }

    public void ResetToDefault(bool snap)
    {
        if (!EnsureInitialized())
        {
            return;
        }

        ApplyPreset(defaultPreset, snap);
    }

    public void Snap()
    {
        if (EnsureInitialized())
        {
            FinishExternalSet(true);
        }
    }

    public void SetView(float yaw, float pitch, bool snap)
    {
        if (orbit == null)
        {
            return;
        }

        orbit.HorizontalAxis.Value = orbit.HorizontalAxis.ClampValue(AlignToCorridor(yaw));
        orbit.VerticalAxis.Value = orbit.VerticalAxis.ClampValue(pitch);
        FinishExternalSet(snap);
    }

    public void SetYaw(float yaw, bool snap)
    {
        if (orbit == null)
        {
            return;
        }

        orbit.HorizontalAxis.Value = orbit.HorizontalAxis.ClampValue(AlignToCorridor(yaw));
        FinishExternalSet(snap);
    }

    public void SetScriptedView(float yaw, float pitch, bool snap)
    {
        if (orbit == null)
        {
            return;
        }

        SetYawRange(yaw);
        orbit.HorizontalAxis.Value = NormalizeAngle(yaw);
        orbit.VerticalAxis.Value = orbit.VerticalAxis.ClampValue(pitch);
        FinishExternalSet(snap);
    }

    public void ResetToCorridor(bool snap)
    {
        if (orbit == null)
        {
            return;
        }

        SetYawRange(corridorYawCenter);
        SetPitchRange(pitchCenter);
        orbit.HorizontalAxis.Value = orbit.HorizontalAxis.ClampValue(corridorYawCenter);
        orbit.VerticalAxis.Value = orbit.VerticalAxis.ClampValue(pitchCenter);
        FinishExternalSet(snap);
    }

    private void ApplyCorridor(
        float yaw,
        float pitch,
        float radius,
        bool resetViewToCenter,
        bool snap)
    {
        corridorYawCenter = NormalizeAngle(yaw);
        pitchCenter = ClampPitch(pitch);

        if (orbit == null)
        {
            return;
        }

        orbit.Radius = Mathf.Max(0.5f, radius);
        SetYawRange(corridorYawCenter);
        SetPitchRange(pitchCenter);

        if (resetViewToCenter)
        {
            orbit.HorizontalAxis.Value = orbit.HorizontalAxis.ClampValue(corridorYawCenter);
            orbit.VerticalAxis.Value = orbit.VerticalAxis.ClampValue(pitchCenter);
        }

        FinishExternalSet(snap);
    }

    private void RecordPresetSnapshot(CameraZonePreset preset)
    {
        syncedYaw = preset.Yaw;
        syncedPitch = preset.Pitch;
        syncedRadius = preset.OrbitRadius;
    }

    private void SyncActivePresetIfModified()
    {
        if (activePreset == null || DialogueManager.IsActive)
        {
            return;
        }

        if (Mathf.Approximately(syncedYaw, activePreset.Yaw) &&
            Mathf.Approximately(syncedPitch, activePreset.Pitch) &&
            Mathf.Approximately(syncedRadius, activePreset.OrbitRadius))
        {
            return;
        }

        // При живой правке пресета в Play Mode сразу сдвигаем ракурс без жёсткого сброса истории камеры.
        ApplyPreset(activePreset, false);
    }

    private void CancelLookSmoothing()
    {
        hasLookTarget = false;
        if (orbit != null)
        {
            targetYaw = orbit.HorizontalAxis.Value;
            targetPitch = orbit.VerticalAxis.Value;
        }
    }

    private void FinishExternalSet(bool snap)
    {
        CancelLookSmoothing();
        orbit.HorizontalAxis.CancelRecentering();
        orbit.VerticalAxis.CancelRecentering();
        if (snap && vcam != null)
        {
            vcam.PreviousStateIsValid = false;
        }
    }

    private bool CanReadLook()
    {
        return hasFocus && !PauseMenu.IsPaused && !SceneLoadingScreen.IsLoading && !AdminPanel.IsOpen &&
               Cursor.lockState == CursorLockMode.Locked;
    }

    private bool IsOverriddenByAnotherCamera()
    {
        if (vcam == null)
        {
            return false;
        }

        CinemachineBrain brain = CinemachineCore.FindPotentialTargetBrain(vcam);
        return brain != null && brain.ActiveVirtualCamera != null &&
               !ReferenceEquals(brain.ActiveVirtualCamera, vcam);
    }

    private Vector2 ReadLookDelta()
    {
        if (input == null)
        {
            return Vector2.zero;
        }

        bool mouse = true;
#if ENABLE_INPUT_SYSTEM
        mouse = playerInput == null || playerInput.currentControlScheme == KeyboardMouseScheme;
#endif
        float scale = mouse
            ? mouseDegreesPerUnit * CameraControlSettings.MouseSensitivity
            : gamepadScale * Time.deltaTime;

        Vector2 delta = input.look * scale;
        if (CameraControlSettings.InvertY)
        {
            delta.y = -delta.y;
        }

        return delta;
    }

    private bool IsMoving()
    {
        if (controller == null)
        {
            return false;
        }

        Vector3 velocity = controller.velocity;
        velocity.y = 0f;
        return velocity.sqrMagnitude > recenterMinSpeed * recenterMinSpeed;
    }

    private void ReturnDialogueOffset()
    {
        if (dialogueOffset == Vector2.zero)
        {
            return;
        }

        float t = 1f - Mathf.Exp(-dialogueReturnSpeed * Time.deltaTime);
        dialogueOffset = Vector2.Lerp(dialogueOffset, Vector2.zero, t);
        if (dialogueOffset.sqrMagnitude < 0.0001f)
        {
            dialogueOffset = Vector2.zero;
        }

        ApplyDialogueOffset();
    }

    /// <summary>Диалоговая камера (3rdPersonFollow) берёт поворот цели — им и ограничиваем обзор.</summary>
    private void ApplyDialogueOffset()
    {
        if (cameraTarget != null)
        {
            cameraTarget.localRotation = Quaternion.Euler(dialogueOffset.y, dialogueOffset.x, 0f);
        }
    }

    private bool ResolvePlayer()
    {
        if (player == null)
        {
            GameObject tagged = GameObject.FindGameObjectWithTag("Player");
            if (tagged == null || !tagged.TryGetComponent(out player))
            {
                return false;
            }
        }

        player.TryGetComponent(out input);
        player.TryGetComponent(out controller);
#if ENABLE_INPUT_SYSTEM
        player.TryGetComponent(out playerInput);
#endif
        if (cameraTarget == null)
        {
            cameraTarget = player.transform.Find("CameraTarget");
        }

        if (isActiveAndEnabled)
        {
            player.ExternalCamera = this;
        }

        return true;
    }
}
