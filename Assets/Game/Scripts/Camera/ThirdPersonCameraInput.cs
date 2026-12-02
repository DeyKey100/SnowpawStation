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

    [Header("Ссылки (пусто — найдутся по тегу Player)")]
    [SerializeField] private FirstPersonController player;
    [SerializeField] private Transform cameraTarget;

    [Header("Скорость вращения")]
    [SerializeField, Tooltip("Градусов орбиты на единицу Look от мыши (Look уже масштабирован ×0.05).")]
    private float mouseDegreesPerUnit = 0.5f;
    [SerializeField, Tooltip("Множитель стика: Look стика ×300, умножается на deltaTime.")]
    private float gamepadScale = 0.5f;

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
#if ENABLE_INPUT_SYSTEM
    private PlayerInput playerInput;
#endif
    private Vector2 dialogueOffset;

    public float Yaw => orbit != null ? orbit.HorizontalAxis.Value : 0f;
    public float Pitch => orbit != null ? orbit.VerticalAxis.Value : 0f;

    private void Awake()
    {
        vcam = GetComponent<CinemachineCamera>();
        orbit = GetComponent<CinemachineOrbitalFollow>();
        InitializeAxisLimits();
    }

    private void InitializeAxisLimits()
    {
        corridorYawCenter = NormalizeAngle(orbit.HorizontalAxis.Center);
        SetYawRange(corridorYawCenter);

        InputAxis vertical = orbit.VerticalAxis;
        pitchCenter = vertical.Value;
        vertical.Wrap = false;
        vertical.Range = new Vector2(pitchCenter - verticalPitchLimit, pitchCenter + verticalPitchLimit);
        vertical.Center = pitchCenter;
        vertical.Value = vertical.ClampValue(vertical.Value);
        orbit.VerticalAxis = vertical;
    }

    private void SetYawRange(float center)
    {
        InputAxis horizontal = orbit.HorizontalAxis;
        float normalizedCenter = NormalizeAngle(center);
        horizontal.Wrap = false;
        horizontal.Range = new Vector2(normalizedCenter - horizontalYawLimit, normalizedCenter + horizontalYawLimit);
        horizontal.Center = normalizedCenter;
        horizontal.Value = horizontal.ClampValue(horizontal.Value);
        orbit.HorizontalAxis = horizontal;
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
        ResolvePlayer();
    }

    private void OnDisable()
    {
        if (player != null && ReferenceEquals(player.ExternalCamera, this))
        {
            player.ExternalCamera = null;
        }

        dialogueOffset = Vector2.zero;
        ApplyDialogueOffset();
    }

    private void Update()
    {
        if (player == null && !ResolvePlayer())
        {
            return;
        }

        bool moving = IsMoving();
        orbit.HorizontalAxis.Recentering.Enabled = moving;
        orbit.VerticalAxis.Recentering.Enabled = moving;

        Vector2 delta = ReadLookDelta();

        if (DialogueManager.IsActive && !PlayerControlLock.IsLocked)
        {
            if (CanReadLook())
            {
                dialogueOffset += delta * dialogueSensitivity;
                dialogueOffset.x = Mathf.Clamp(dialogueOffset.x, -dialogueYawLimit, dialogueYawLimit);
                dialogueOffset.y = Mathf.Clamp(dialogueOffset.y, -dialoguePitchLimit, dialoguePitchLimit);
                ApplyDialogueOffset();
            }

            return;
        }

        ReturnDialogueOffset();

        if (PlayerControlLock.IsLocked || !CanReadLook() || delta.sqrMagnitude < 1e-6f)
        {
            return;
        }

        orbit.HorizontalAxis.Value = orbit.HorizontalAxis.ClampValue(orbit.HorizontalAxis.Value + delta.x);
        orbit.VerticalAxis.Value = orbit.VerticalAxis.ClampValue(orbit.VerticalAxis.Value + delta.y);
    }

    public void SetView(float yaw, float pitch, bool snap)
    {
        if (orbit == null)
        {
            return;
        }

        orbit.HorizontalAxis.Value = orbit.HorizontalAxis.ClampValue(yaw);
        orbit.VerticalAxis.Value = orbit.VerticalAxis.ClampValue(pitch);
        FinishExternalSet(snap);
    }

    public void SetYaw(float yaw, bool snap)
    {
        if (orbit == null)
        {
            return;
        }

        orbit.HorizontalAxis.Value = orbit.HorizontalAxis.ClampValue(yaw);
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
        orbit.HorizontalAxis.Value = orbit.HorizontalAxis.ClampValue(corridorYawCenter);
        orbit.VerticalAxis.Value = orbit.VerticalAxis.ClampValue(pitchCenter);
        FinishExternalSet(snap);
    }

    private void FinishExternalSet(bool snap)
    {
        orbit.HorizontalAxis.CancelRecentering();
        orbit.VerticalAxis.CancelRecentering();
        if (snap && vcam != null)
        {
            vcam.PreviousStateIsValid = false;
        }
    }

    private bool CanReadLook()
    {
        return !PauseMenu.IsPaused && !SceneLoadingScreen.IsLoading && !AdminPanel.IsOpen &&
               Cursor.lockState == CursorLockMode.Locked;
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
