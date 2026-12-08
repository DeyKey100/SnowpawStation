using Unity.Cinemachine;
using UnityEngine;

public sealed class CameraZoneTrigger : MonoBehaviour
{
    [Header("Runtime camera")]
    [SerializeField] private GameObject zoneCameraPrefab;
    [SerializeField] private CinemachineVirtualCameraBase zoneCamera;
    [SerializeField] private CinemachineVirtualCameraBase defaultCamera;
    [SerializeField] private int activePriority = 20;
    [SerializeField] private int inactivePriority = 0;
    [SerializeField] private int fallbackDefaultPriority = 10;
    [SerializeField] private bool restoreOnExit = true;
    [SerializeField] private bool activateFromTrigger;
    [SerializeField] private string playerTag = "Player";

    [Header("Zoom instead of close-up")]
    [Tooltip("Во время диалогов и мини-игр не переключать камеру крупным планом, а только слегка приблизить объектив.")]
    [SerializeField] private bool zoomInsteadOfCut = true;
    [Tooltip("Во сколько раз сузить поле зрения основной камеры в момент взаимодействия.")]
    [SerializeField, Range(0.5f, 1f)] private float zoomFactor = 0.75f;
    [Tooltip("Скорость изменения поля зрения, градусов в секунду.")]
    [SerializeField] private float zoomSpeed = 18f;

    [Tooltip("Камера, которой даётся лёгкий зум. Пусто — играющая камера от третьего лица.")]
    [SerializeField] private CinemachineCamera zoomCamera;

    private static CameraZoneTrigger zoomOwner;
    private CinemachineCamera defaultCinemachine;
    private CinemachineCamera zoomCinemachine;
    private float baseFieldOfView = 40f;
    private bool baseFieldOfViewKnown;
    private bool zoomRequested;

    private Collider triggerCollider;
    private int defaultCameraPriority;
    private int zoneCameraPriority;
    private bool dialogueSubscribed;
    private bool triggerActive;
    private bool stateActive = true;
    private CinemachineComposer dialogueAimComposer;
    private bool dialogueAimEnabledByDefault;

    private void Awake()
    {
        triggerCollider = GetComponent<Collider>();
        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }

        if (GetComponent<Camera>() == null && zoneCamera == null)
        {
            enabled = false;
            return;
        }

        if (defaultCamera == null)
        {
            defaultCamera = FindDefaultCamera();
        }

        if (zoneCamera == null)
        {
            zoneCamera = FindZoneCamera();
        }

        if (defaultCamera == zoneCamera)
        {
            defaultCamera = FindDefaultCamera(zoneCamera);
        }

        if (zoneCamera == null && zoneCameraPrefab != null)
        {
            GameObject cameraObject = Instantiate(zoneCameraPrefab);
            cameraObject.name = zoneCameraPrefab.name;
            zoneCamera = cameraObject.GetComponent<CinemachineVirtualCameraBase>();
        }

        if (zoneCamera == null || defaultCamera == null)
        {
            Debug.LogError($"{nameof(CameraZoneTrigger)} on {name} requires both camera references.", this);
            enabled = false;
            return;
        }

        dialogueAimComposer = zoneCamera.GetComponentInChildren<CinemachineComposer>(true);
        dialogueAimEnabledByDefault = dialogueAimComposer != null && dialogueAimComposer.enabled;
        zoneCamera.Follow = defaultCamera.Follow;
        zoneCamera.LookAt = defaultCamera.LookAt;
        defaultCameraPriority = defaultCamera.Priority.Value;
        if (defaultCameraPriority <= inactivePriority)
        {
            defaultCameraPriority = fallbackDefaultPriority;
        }

        zoneCameraPriority = zoneCamera.Priority.Value;
        defaultCinemachine = defaultCamera as CinemachineCamera;
        float knownFieldOfView = defaultCinemachine != null
            ? defaultCinemachine.Lens.FieldOfView
            : (GetComponent<Camera>() != null ? GetComponent<Camera>().fieldOfView : 0f);
        if (knownFieldOfView > 1f)
        {
            baseFieldOfView = knownFieldOfView;
        }

        SetCameraActive(false);
    }

    private void OnEnable()
    {
        PlayerControlLock.LockStateChanged += OnControlLockChanged;
    }

    private void Update()
    {
        RefreshState();
        ApplyZoom();

        if (!dialogueSubscribed && DialogueManager.Instance != null)
        {
            DialogueManager.Instance.DialogueStarted += OnDialogueStarted;
            DialogueManager.Instance.DialogueFinished += OnDialogueFinished;
            dialogueSubscribed = true;
            RefreshState();
        }
    }

    private void OnDialogueStarted(DialogueScript script)
    {
        RefreshState();
    }

    private void OnDialogueFinished(DialogueScript script)
    {
        RefreshState();
    }

    /// <summary>Переопределяет цель взгляда диалоговой камеры, не меняя основную камеру.</summary>
    public bool SetLookAtOverride(Transform target)
    {
        if (zoneCamera == null || defaultCamera == null)
        {
            return false;
        }

        if (dialogueAimComposer == null)
        {
            dialogueAimComposer = zoneCamera.GetComponentInChildren<CinemachineComposer>(true);
            dialogueAimEnabledByDefault = dialogueAimComposer != null && dialogueAimComposer.enabled;
        }

        zoneCamera.LookAt = target != null ? target : defaultCamera.LookAt;
        if (dialogueAimComposer != null)
        {
            dialogueAimComposer.enabled = target != null || dialogueAimEnabledByDefault;
            if (zoneCamera is CinemachineVirtualCamera legacyCamera)
            {
                legacyCamera.InvalidateComponentPipeline();
            }
        }

        return true;
    }

    private void OnControlLockChanged(bool locked)
    {
        RefreshState();
    }

    private void RefreshState()
    {
        bool interaction = DialogueManager.IsActive || PlayerControlLock.IsLocked;
        bool active = interaction || (activateFromTrigger && triggerActive);
        // Диалоги и мини-игры вместо крупного плана дают только лёгкий зум основной камеры.
        bool zoom = zoomInsteadOfCut && interaction;
        SetZoomTarget(zoom);
        SetCameraActive(active && !zoom);
    }

    /// <summary>Запоминает, что камера должна остаться на месте и только подзумиться.</summary>
    private void SetZoomTarget(bool request)
    {
        if (!zoomInsteadOfCut)
        {
            return;
        }

        if (!request)
        {
            if (!zoomRequested)
            {
                return;
            }

            zoomRequested = false;
            if (zoomOwner == this)
            {
                zoomOwner = null;
            }

            return;
        }

        if (zoomOwner == null || zoomOwner == this)
        {
            zoomOwner = this;
            zoomRequested = true;
        }
    }

    private void ApplyZoom()
    {
        if (!zoomInsteadOfCut)
        {
            return;
        }

        CinemachineCamera lensCamera = ResolveZoomCamera();
        if (lensCamera == null)
        {
            return;
        }

        // Поле зрения в покое запоминаем один раз: если снимать его в момент
        // повторного зума, камера «залипает» всё ближе с каждым взаимодействием.
        if (!baseFieldOfViewKnown)
        {
            baseFieldOfView = lensCamera.Lens.FieldOfView;
            baseFieldOfViewKnown = true;
        }

        bool owned = zoomOwner == this || zoomOwner == null;
        LensSettings lens = lensCamera.Lens;
        float step = Mathf.Max(1f, zoomSpeed) * Time.unscaledDeltaTime;
        if (!(zoomRequested && owned))
        {
            // Отпускаем зум плавно, возвращаясь к полю зрения, которое было до него.
            if (Mathf.Approximately(lens.FieldOfView, baseFieldOfView))
            {
                return;
            }

            lens.FieldOfView = Mathf.MoveTowards(lens.FieldOfView, baseFieldOfView, step);
            lensCamera.Lens = lens;
            return;
        }

        float target = Mathf.Clamp(baseFieldOfView * Mathf.Clamp01(zoomFactor), 15f, 90f);
        if (Mathf.Approximately(lens.FieldOfView, target))
        {
            return;
        }

        lens.FieldOfView = Mathf.MoveTowards(lens.FieldOfView, target, step);
        lensCamera.Lens = lens;
    }

    /// <summary>Камера, которой даётся лёгкий зум: назначенная, основная или играющая от третьего лица.</summary>
    private CinemachineCamera ResolveZoomCamera()
    {
        if (zoomCamera != null)
        {
            return zoomCamera;
        }

        if (zoomCinemachine != null)
        {
            return zoomCinemachine;
        }

        GameObject thirdPerson = GameObject.Find("PlayerCamera_ThirdPerson");
        if (thirdPerson != null && thirdPerson.TryGetComponent(out CinemachineCamera thirdPersonCamera))
        {
            return zoomCinemachine = thirdPersonCamera;
        }

        if (defaultCinemachine != null)
        {
            return zoomCinemachine = defaultCinemachine;
        }

        CinemachineCamera best = null;
        foreach (CinemachineCamera candidate in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
        {
            if (candidate == null || !candidate.isActiveAndEnabled)
            {
                continue;
            }

            if (zoneCamera != null && candidate.gameObject == zoneCamera.gameObject)
            {
                continue;
            }

            if (best == null || candidate.Priority.Value > best.Priority.Value)
            {
                best = candidate;
            }
        }

        return zoomCinemachine = best;
    }

    private void OnDisable()
    {
        PlayerControlLock.LockStateChanged -= OnControlLockChanged;
        UnsubscribeDialogue();
        ReleaseZoom();
    }

    private void OnDestroy()
    {
        UnsubscribeDialogue();
        ReleaseZoom();
    }

    /// <summary>Возвращает основной камере привычное поле зрения, если этот триггер держал зум.</summary>
    private void ReleaseZoom()
    {
        if (zoomOwner != this)
        {
            return;
        }

        zoomRequested = false;
        zoomOwner = null;
        CinemachineCamera lensCamera = zoomCamera != null ? zoomCamera : zoomCinemachine;
        if (lensCamera == null)
        {
            return;
        }

        LensSettings lens = lensCamera.Lens;
        lens.FieldOfView = baseFieldOfView;
        lensCamera.Lens = lens;
    }

    private void SetCameraActive(bool active)
    {
        if (zoneCamera == null || defaultCamera == null || stateActive == active)
        {
            return;
        }

        stateActive = active;
        defaultCamera.Priority = new PrioritySettings
        {
            Value = active ? inactivePriority : defaultCameraPriority
        };
        zoneCamera.Priority = new PrioritySettings
        {
            Value = active ? activePriority : zoneCameraPriority
        };
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!enabled || !other.CompareTag(playerTag))
        {
            return;
        }

        triggerActive = true;
        RefreshState();
    }

    private void OnTriggerExit(Collider other)
    {
        if (!enabled || !restoreOnExit || !other.CompareTag(playerTag))
        {
            return;
        }

        triggerActive = false;
        RefreshState();
    }

    private void UnsubscribeDialogue()
    {
        if (!dialogueSubscribed || DialogueManager.Instance == null)
        {
            dialogueSubscribed = false;
            return;
        }

        DialogueManager.Instance.DialogueStarted -= OnDialogueStarted;
        DialogueManager.Instance.DialogueFinished -= OnDialogueFinished;
        dialogueSubscribed = false;
    }

    private static CinemachineVirtualCameraBase FindDefaultCamera(
        CinemachineVirtualCameraBase excluded = null)
    {
        CinemachineVirtualCameraBase[] cameras = FindObjectsByType<CinemachineVirtualCameraBase>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        CinemachineVirtualCameraBase result = null;
        for (int i = 0; i < cameras.Length; i++)
        {
            CinemachineVirtualCameraBase candidate = cameras[i];
            if (candidate == null || candidate == excluded ||
                candidate.GetComponent<CameraZoneTrigger>() != null ||
                candidate.name.Contains("Dialogue"))
            {
                continue;
            }

            if (result == null || IsBetterDefault(candidate, result))
            {
                result = candidate;
            }
        }

        return result;
    }

    private static bool IsBetterDefault(CinemachineVirtualCameraBase candidate, CinemachineVirtualCameraBase current)
    {
        bool candidateActive = candidate.isActiveAndEnabled;
        bool currentActive = current.isActiveAndEnabled;
        if (candidateActive != currentActive)
        {
            return candidateActive;
        }

        return candidate.Priority.Value > current.Priority.Value;
    }

    private static CinemachineVirtualCameraBase FindZoneCamera()
    {
        CinemachineVirtualCameraBase[] cameras = FindObjectsByType<CinemachineVirtualCameraBase>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            CinemachineVirtualCameraBase candidate = cameras[i];
            if (candidate != null && candidate.name.Contains("Dialogue"))
            {
                return candidate;
            }
        }

        return null;
    }
}
