using System;
using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class SnowPileInteractable : MonoBehaviour, IInteractable, IInteractionAvailability
{
    [Header("References")]
    [SerializeField] private Renderer snowRenderer;
    [SerializeField] private Collider snowCollider;
    [SerializeField] private MeshFilter snowMeshFilter;

    [Header("Clearing")]
    [SerializeField, Min(0f)] private float sinkDistance = 0.08f;
    [SerializeField] private AnimationCurve clearingEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField, Range(8, 24)] private int moundSegments = 12;
    [SerializeField, Range(2, 6)] private int moundRings = 4;

    [Header("Minigame")]
    [SerializeField] private SnowClearingGameplaySettings clearingSettings = new SnowClearingGameplaySettings();
    [SerializeField] private SnowClearingCameraSettings cameraSettings = new SnowClearingCameraSettings();

    private Transform visualTransform;
    private Vector3 initialLocalPosition;
    private Vector3 initialLocalScale;
    private Vector3 animationStartLocalPosition;
    private Vector3 animationStartLocalScale;
    private float baseY;
    private bool initialized;
    private bool hasPoseSnapshot;

    private DayLoopManager spawnManager;
    private string assignedTaskId;
    private Action onCleared;

    private float clearedFraction;
    private float visualClearedFraction;
    private float shrinkStartFraction;
    private float shrinkElapsed;
    private bool cleared;
    private bool minigameActive;
    private bool finishingAfterShrink;
    private SnowPileClearingEffects clearingEffects;

    private SnowClearingGameplaySettings Settings => clearingSettings ??= new SnowClearingGameplaySettings();
    private SnowClearingCameraSettings CameraSettings => cameraSettings ??= new SnowClearingCameraSettings();

    public bool IsClearedOrFinishing => cleared || finishingAfterShrink;
    public float RemainingFraction => Mathf.Clamp01(1f - clearedFraction);

    public bool CanInteractNow => Application.IsPlaying(gameObject) && isActiveAndEnabled &&
        !cleared && !minigameActive && !finishingAfterShrink && GameState.HasShovel &&
        CanClearDuringCurrentPhase() && IsUnlocked();

    private void Awake()
    {
        EnsureMoundMesh();
        if (Application.IsPlaying(gameObject))
        {
            EnsureInitialized();
        }
    }

    private void OnValidate()
    {
        EnsureMoundMesh();
    }

    [ContextMenu("Rebuild Snow Mound Mesh")]
    private void RebuildMoundMesh()
    {
        EnsureMoundMesh(forceRebuild: true);
    }

    private void EnsureMoundMesh(bool forceRebuild = false)
    {
        if (snowMeshFilter == null)
        {
            TryGetComponent(out snowMeshFilter);
        }

        SnowMoundMeshBuilder.EnsureMesh(snowMeshFilter, moundSegments, moundRings, forceRebuild);
    }

    private void EnsureInitialized()
    {
        if (initialized)
        {
            return;
        }

        EnsureMoundMesh();
        if (snowRenderer == null)
        {
            TryGetComponent(out snowRenderer);
        }
        if (snowCollider == null)
        {
            TryGetComponent(out snowCollider);
        }

        visualTransform = snowRenderer != null ? snowRenderer.transform : transform;
        initialLocalPosition = visualTransform.localPosition;
        initialLocalScale = visualTransform.localScale;
        initialized = true;
    }

    /// <summary>Configure an inactive pooled pile BEFORE moving it to its spawn point.</summary>
    public void ConfigureSpawn(DayLoopManager manager, string assignedTaskId, Action onCleared)
    {
        if (!Application.IsPlaying(gameObject))
        {
            return;
        }

        spawnManager = manager;
        this.assignedTaskId = assignedTaskId;
        this.onCleared = onCleared;
        PrepareForSpawn();
    }

    /// <summary>Reset to the cached template pose BEFORE positioning/activating a pooled pile.</summary>
    public void PrepareForSpawn()
    {
        if (!Application.IsPlaying(gameObject))
        {
            return;
        }

        EnsureInitialized();
        CancelMinigameIfActive();
        clearingEffects?.Reset();
        cleared = false;
        ResetClearingState(initialLocalPosition, initialLocalScale);
    }

    public string GetInteractPrompt()
    {
        if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled ||
            cleared || minigameActive || finishingAfterShrink || !CanClearDuringCurrentPhase())
        {
            return string.Empty;
        }

        if (!GameState.HasShovel)
        {
            return "Для уборки требуется инструмент - Лопата";
        }

        // Записка остаётся первой задачей утра даже при наличии инструмента.
        return IsUnlocked() ? "[E] Расчистить сугроб" : string.Empty;
    }

    public void Interact()
    {
        if (!CanStartInteraction())
        {
            return;
        }

        EnsureInitialized();
        CapturePoseSnapshotIfNeeded();

        if (SnowClearingMinigame.Begin(this, Settings, CameraSettings))
        {
            minigameActive = true;
        }
    }

    public Bounds GetVisualBounds()
    {
        EnsureInitialized();
        if (snowRenderer != null)
        {
            return snowRenderer.bounds;
        }

        return new Bounds(visualTransform != null ? visualTransform.position : transform.position, Vector3.one * 0.5f);
    }

    public void ApplyThrow(float throwCharge, float throwPileProgress, Vector2 throwDirectionGui)
    {
        if (cleared || finishingAfterShrink || throwPileProgress <= 0f)
        {
            return;
        }

        EnsureClearingEffects();
        CapturePoseSnapshotIfNeeded();

        clearedFraction = Mathf.Clamp01(clearedFraction + throwPileProgress);
        shrinkStartFraction = visualClearedFraction;
        shrinkElapsed = 0f;

        Vector3 worldDir = ResolveWorldThrowDirection(throwDirectionGui);
        clearingEffects.PlayThrow(GetVisualBounds(), worldDir, throwCharge, Time.time);

        if (clearedFraction >= 0.9999f)
        {
            clearedFraction = 1f;
            finishingAfterShrink = true;
        }
    }

    public void NotifyMinigameClosed()
    {
        minigameActive = false;
    }

    internal bool TryClearImmediately()
    {
        if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled ||
            cleared || !GameState.HasShovel || !CanClearDuringCurrentPhase() || !IsUnlocked())
        {
            return false;
        }

        CancelMinigameIfActive();
        finishingAfterShrink = false;
        clearedFraction = 1f;
        visualClearedFraction = 1f;
        FinishClearing();
        return true;
    }

    private void Update()
    {
        if (!Application.IsPlaying(gameObject))
        {
            return;
        }

        clearingEffects?.Advance(Time.time);
        AdvanceClearingAnimation();
    }

    private void AdvanceClearingAnimation()
    {
        if (cleared || !hasPoseSnapshot || visualClearedFraction >= clearedFraction)
        {
            return;
        }

        shrinkElapsed += Time.deltaTime;
        float duration = Mathf.Max(0.02f, Settings.pileShrinkDuration);
        float t = Mathf.Clamp01(shrinkElapsed / duration);
        float eased = clearingEase != null
            ? Mathf.Clamp01(clearingEase.Evaluate(t))
            : Mathf.SmoothStep(0f, 1f, t);

        visualClearedFraction = Mathf.Lerp(shrinkStartFraction, clearedFraction, eased);
        float finalSink = finishingAfterShrink ? Mathf.InverseLerp(0.7f, 1f, visualClearedFraction) : 0f;
        ApplyClearingPose(visualClearedFraction, finalSink);

        if (t < 1f)
        {
            return;
        }

        visualClearedFraction = clearedFraction;
        if (finishingAfterShrink)
        {
            finishingAfterShrink = false;
            ApplyClearingPose(1f, 1f);
            FinishClearing();
        }
    }

    private bool CanStartInteraction()
    {
        if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled ||
            cleared || minigameActive || finishingAfterShrink || !GameState.HasShovel)
        {
            return false;
        }

        if (spawnManager == null)
        {
            Debug.LogError("SnowPileInteractable не назначил DayLoopManager.", this);
            return false;
        }

        if (!CanClearDuringCurrentPhase())
        {
            Debug.Log("Сейчас сугроб нельзя расчищать: дождитесь утренней фазы.", this);
            return false;
        }

        if (!IsUnlocked())
        {
            Debug.Log("[Snowpaw Station] Сугроб пока не считается: сначала записка в доме.", this);
            return false;
        }

        return true;
    }

    private bool CanClearDuringCurrentPhase()
    {
        return spawnManager != null &&
               (spawnManager.CurrentState == DayLoopManager.DayState.Morning ||
                spawnManager.MorningTaskCompleted);
    }

    /// <summary>Записка — первая задача утра: пока её не прочли, сугробы не считаются.</summary>
    private bool IsUnlocked()
    {
        return spawnManager == null || string.IsNullOrEmpty(assignedTaskId) ||
               spawnManager.IsMorningTaskUnlocked(assignedTaskId);
    }

    private void EnsureClearingEffects()
    {
        // Lazy creation avoids cloning runtime FX when the spawner copies its template.
        if (clearingEffects == null)
        {
            clearingEffects = new SnowPileClearingEffects(gameObject,
                snowRenderer != null ? snowRenderer.sharedMaterial : null);
        }
    }

    private void CapturePoseSnapshotIfNeeded()
    {
        if (hasPoseSnapshot)
        {
            return;
        }

        // The root may have moved since PrepareForSpawn; snapshot the un-squashed spawn pose once.
        animationStartLocalPosition = visualTransform.localPosition;
        animationStartLocalScale = visualTransform.localScale;
        baseY = snowMeshFilter != null && snowMeshFilter.sharedMesh != null
            ? snowMeshFilter.sharedMesh.bounds.min.y : -0.5f;
        hasPoseSnapshot = true;
    }

    private Vector3 ResolveWorldThrowDirection(Vector2 throwDirectionGui)
    {
        Camera main = Camera.main;
        if (main == null)
        {
            return visualTransform != null ? visualTransform.forward : transform.forward;
        }

        Vector3 right = main.transform.right;
        right.y = 0f;
        right = right.sqrMagnitude > 0.001f ? right.normalized : Vector3.right;

        Vector3 forward = main.transform.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;

        Vector3 world = right * throwDirectionGui.x + forward * (-throwDirectionGui.y);
        return world.sqrMagnitude > 0.001f ? world.normalized : forward;
    }

    private void ApplyClearingPose(float removed, float finalSink)
    {
        Vector3 scale = animationStartLocalScale;
        scale.y *= Mathf.Lerp(1f, 0.02f, removed);
        // Compensate scaling around the pivot so the mesh base stays on the ground.
        Vector3 baseOffset = visualTransform.localRotation * Vector3.up
            * (baseY * (animationStartLocalScale.y - scale.y));
        visualTransform.localScale = scale;
        visualTransform.localPosition = animationStartLocalPosition + baseOffset
            + Vector3.down * (sinkDistance * finalSink);
    }

    private void CancelMinigameIfActive()
    {
        if (!minigameActive)
        {
            return;
        }

        minigameActive = false;
        SnowClearingMinigame.CancelActive();
    }

    private void ResetClearingState(Vector3 restorePosition, Vector3 restoreScale)
    {
        finishingAfterShrink = false;
        hasPoseSnapshot = false;
        clearedFraction = 0f;
        visualClearedFraction = 0f;
        shrinkStartFraction = 0f;
        shrinkElapsed = 0f;

        if (visualTransform != null)
        {
            visualTransform.localPosition = restorePosition;
            visualTransform.localScale = restoreScale;
        }
        if (snowRenderer != null)
        {
            snowRenderer.enabled = true;
        }
        if (snowCollider != null)
        {
            snowCollider.enabled = true;
        }
    }

    private void FinishClearing()
    {
        clearingEffects?.Reset();
        cleared = true;
        minigameActive = false;
        finishingAfterShrink = false;
        DayLoopManager manager = spawnManager;
        int completedDay = manager != null ? manager.CurrentDay : -1;
        string completedTaskId = assignedTaskId;

        if (snowCollider != null)
        {
            snowCollider.enabled = false;
        }
        if (snowRenderer != null)
        {
            snowRenderer.enabled = false;
        }

        // Snapshot before the callback: returning to the pool may reconfigure this pile.
        Action callback = onCleared;
        onCleared = null;
        try
        {
            callback?.Invoke();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
        }

        if (manager != null && manager.CurrentDay == completedDay &&
            manager.CurrentState == DayLoopManager.DayState.Morning &&
            !string.IsNullOrEmpty(completedTaskId))
        {
            Debug.Log("[Snowpaw Station] Сугроб расчищен.", this);
            manager.NotifyMorningTaskDone(completedTaskId);
        }
    }

    private void OnDestroy()
    {
        clearingEffects?.Dispose();
        clearingEffects = null;
    }

    private void OnDisable()
    {
        clearingEffects?.Reset();
        CancelMinigameIfActive();

        if (!cleared && finishingAfterShrink && hasPoseSnapshot)
        {
            // Interrupted final clearing is not completion: no callback or task progress.
            ResetClearingState(animationStartLocalPosition, animationStartLocalScale);
        }
    }
}
