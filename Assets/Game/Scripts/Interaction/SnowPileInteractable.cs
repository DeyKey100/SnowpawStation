using System.Collections;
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
    [SerializeField, Min(0.1f)] private float clearingDuration = 1.25f;
    [SerializeField, Min(0f)] private float sinkDistance = 0.08f;
    [SerializeField] private AnimationCurve clearingEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField, Range(8, 24)] private int moundSegments = 12;
    [SerializeField, Range(2, 6)] private int moundRings = 4;

    private Transform visualTransform;
    private Vector3 initialLocalPosition;
    private Vector3 initialLocalScale;
    private Coroutine clearingRoutine;
    private bool cleared;
    private bool initialized;
    private DayLoopManager spawnManager;
    private string assignedTaskId;
    private System.Action onCleared;
    private Vector3 animationStartLocalPosition;
    private Vector3 animationStartLocalScale;
    private SnowPileClearingEffects clearingEffects;
    private const int ClearingStrokeCount = 3;

    public bool CanInteractNow => Application.IsPlaying(gameObject) && isActiveAndEnabled &&
        !cleared && clearingRoutine == null && GameState.HasShovel &&
        CanClearDuringCurrentPhase() && IsUnlocked();

    private void Awake()
    {
        EnsureMoundMesh();
        if (!Application.IsPlaying(gameObject))
        {
            return;
        }

        EnsureInitialized();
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
    public void ConfigureSpawn(DayLoopManager manager, string assignedTaskId, System.Action onCleared)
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
        if (clearingRoutine != null)
        {
            StopCoroutine(clearingRoutine);
            clearingRoutine = null;
        }

        clearingEffects?.Reset();
        cleared = false;
        visualTransform.localPosition = initialLocalPosition;
        visualTransform.localScale = initialLocalScale;

        if (snowRenderer != null)
        {
            snowRenderer.enabled = true;
        }
        if (snowCollider != null)
        {
            snowCollider.enabled = true;
        }
    }

    private void OnValidate()
    {
        EnsureMoundMesh();
    }

    private const string MoundMeshName = "SnowPile_Mound_v3";

    private void EnsureMoundMesh()
    {
        if (snowMeshFilter == null)
        {
            snowMeshFilter = GetComponent<MeshFilter>();
        }

        if (snowMeshFilter == null)
        {
            return;
        }

        Mesh moundMesh = snowMeshFilter.sharedMesh;
        if (moundMesh != null && moundMesh.name == MoundMeshName)
        {
            return;
        }

        moundMesh = CreateMoundMesh();
        moundMesh.name = MoundMeshName;
        snowMeshFilter.sharedMesh = moundMesh;
    }

    [ContextMenu("Rebuild Snow Mound Mesh")]
    private void RebuildMoundMesh()
    {
        if (snowMeshFilter == null)
        {
            snowMeshFilter = GetComponent<MeshFilter>();
        }

        if (snowMeshFilter == null)
        {
            return;
        }

        snowMeshFilter.sharedMesh = null;
        EnsureMoundMesh();
    }

    private Mesh CreateMoundMesh()
    {
        int segments = Mathf.Clamp(moundSegments, 8, 24);
        int rings = Mathf.Clamp(moundRings, 2, 6);
        int vertexCount = rings * segments + 2;
        Vector3[] vertices = new Vector3[vertexCount];
        Vector2[] uv = new Vector2[vertexCount];
        int[] triangles = new int[rings * segments * 6];

        int vertexIndex = 0;
        for (int ring = 0; ring < rings; ring++)
        {
            float normalizedHeight = (float)ring / rings;
            float domeHeight = Mathf.Sin(normalizedHeight * Mathf.PI * 0.5f);
            float height = Mathf.Lerp(-0.5f, 0.5f, domeHeight);
            float radius = 0.5f * Mathf.Sqrt(Mathf.Max(0f, 1f - domeHeight * domeHeight));

            for (int segment = 0; segment < segments; segment++)
            {
                float angle = segment * Mathf.PI * 2f / segments;
                float irregularity = 1f + 0.035f * Mathf.Sin(segment * 3.17f + ring * 1.41f);
                vertices[vertexIndex] = new Vector3(
                    Mathf.Cos(angle) * radius * irregularity,
                    height,
                    Mathf.Sin(angle) * radius * irregularity);
                uv[vertexIndex] = new Vector2(segment / (float)segments, domeHeight);
                vertexIndex++;
            }
        }

        int topIndex = rings * segments;
        vertices[topIndex] = new Vector3(0f, 0.5f, 0f);
        uv[topIndex] = new Vector2(0.5f, 1f);

        int bottomCenterIndex = topIndex + 1;
        vertices[bottomCenterIndex] = new Vector3(0f, -0.5f, 0f);
        uv[bottomCenterIndex] = new Vector2(0.5f, 0f);

        int triangleIndex = 0;

        // Боковые грани: обход даёт нормали наружу.
        for (int ring = 0; ring < rings - 1; ring++)
        {
            int currentRingStart = ring * segments;
            int nextRingStart = (ring + 1) * segments;
            for (int segment = 0; segment < segments; segment++)
            {
                int nextSegment = (segment + 1) % segments;
                triangles[triangleIndex++] = currentRingStart + segment;
                triangles[triangleIndex++] = nextRingStart + segment;
                triangles[triangleIndex++] = nextRingStart + nextSegment;
                triangles[triangleIndex++] = currentRingStart + segment;
                triangles[triangleIndex++] = nextRingStart + nextSegment;
                triangles[triangleIndex++] = currentRingStart + nextSegment;
            }
        }

        // Верхняя крышка: полюс -> следующий сегмент -> текущий, нормали смотрят вверх (+Y).
        int topRingStart = (rings - 1) * segments;
        for (int segment = 0; segment < segments; segment++)
        {
            int nextSegment = (segment + 1) % segments;
            triangles[triangleIndex++] = topIndex;
            triangles[triangleIndex++] = topRingStart + nextSegment;
            triangles[triangleIndex++] = topRingStart + segment;
        }

        // Нижняя крышка: нормали смотрят вниз (-Y), чтобы меш был замкнутым.
        for (int segment = 0; segment < segments; segment++)
        {
            int nextSegment = (segment + 1) % segments;
            triangles[triangleIndex++] = bottomCenterIndex;
            triangles[triangleIndex++] = segment;
            triangles[triangleIndex++] = nextSegment;
        }

        Mesh mesh = new Mesh
        {
            vertices = vertices,
            triangles = triangles,
            uv = uv
        };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    public string GetInteractPrompt()
    {
        if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled)
        {
            return string.Empty;
        }

        if (cleared)
        {
            return string.Empty;
        }

        if (clearingRoutine != null)
        {
            return "Расчищаем сугроб...";
        }

        if (!CanClearDuringCurrentPhase())
        {
            return string.Empty;
        }

        if (!GameState.HasShovel)
        {
            return "Для уборки требуется инструмент - Лопата";
        }

        // Записка остаётся первой задачей утра даже при наличии инструмента.
        if (!IsUnlocked())
        {
            return string.Empty;
        }

        return "[E] Расчистить сугроб";
    }

    /// <summary>Записка — первая задача утра: пока её не прочли, сугробы не считаются.</summary>
    private bool IsUnlocked()
    {
        return spawnManager == null || string.IsNullOrEmpty(assignedTaskId) ||
               spawnManager.IsMorningTaskUnlocked(assignedTaskId);
    }

    public void Interact()
    {
        if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled)
        {
            return;
        }

        if (cleared || clearingRoutine != null || !GameState.HasShovel)
        {
            return;
        }

        if (spawnManager == null)
        {
            Debug.LogError("SnowPileInteractable не назначил DayLoopManager.", this);
            return;
        }

        if (!CanClearDuringCurrentPhase())
        {
            Debug.Log("Сейчас сугроб нельзя расчищать: дождитесь утренней фазы.", this);
            return;
        }

        if (!IsUnlocked())
        {
            Debug.Log("[Snowpaw Station] Сугроб пока не считается: сначала записка в доме.", this);
            return;
        }

        clearingRoutine = StartCoroutine(ClearSnowRoutine());
    }

    private bool CanClearDuringCurrentPhase()
    {
        return spawnManager != null &&
               (spawnManager.CurrentState == DayLoopManager.DayState.Morning ||
                spawnManager.MorningTaskCompleted);
    }

    private IEnumerator ClearSnowRoutine()
    {
        EnsureInitialized();
        // Lazy creation avoids cloning runtime FX when the spawner copies its template.
        if (clearingEffects == null)
        {
            clearingEffects = new SnowPileClearingEffects(gameObject,
                snowRenderer != null ? snowRenderer.sharedMaterial : null);
        }
        clearingEffects.Reset();
        // The root may have moved since PrepareForSpawn; animate from its spawn pose.
        animationStartLocalPosition = visualTransform.localPosition;
        animationStartLocalScale = visualTransform.localScale;
        float baseY = snowMeshFilter != null && snowMeshFilter.sharedMesh != null
            ? snowMeshFilter.sharedMesh.bounds.min.y : -0.5f;
        if (snowCollider != null)
        {
            snowCollider.enabled = false;
        }

        const float extraStrokePause = 0.2f;
        float strokeDuration = Mathf.Max(0.1f, clearingDuration) / ClearingStrokeCount;
        float interval = strokeDuration + extraStrokePause;
        float duration = strokeDuration * ClearingStrokeCount
            + extraStrokePause * (ClearingStrokeCount - 1);
        float elapsed = 0f;
        int lastStroke = -1;
        while (elapsed < duration)
        {
            float strokeTime = elapsed / interval;
            int stroke = Mathf.Min((int)strokeTime, ClearingStrokeCount - 1);
            if (stroke != lastStroke)
            {
                // Threshold crossing, not a frame equality. A hitch skips stale FX rather
                // than playing several scrapes on the same frame.
                Bounds bounds = snowRenderer != null ? snowRenderer.bounds
                    : new Bounds(visualTransform.position, Vector3.one * 0.5f);
                clearingEffects.PlayStroke(bounds, visualTransform.forward, stroke, elapsed, strokeDuration);
                lastStroke = stroke;
            }
            // Keep the original stroke speed; only the gaps between strokes are longer.
            float strokeProgress = Mathf.Clamp01((elapsed - stroke * interval) / (strokeDuration * 0.72f));
            float eased = clearingEase != null
                ? Mathf.Clamp01(clearingEase.Evaluate(strokeProgress))
                : Mathf.SmoothStep(0f, 1f, strokeProgress);
            ApplyClearingPose(baseY, (stroke + eased) / ClearingStrokeCount,
                stroke == ClearingStrokeCount - 1 ? eased : 0f);
            clearingEffects.Advance(elapsed);
            yield return null;
            elapsed += Time.deltaTime;
        }

        ApplyClearingPose(baseY, 1f, 1f);
        FinishClearing();
    }

    private void ApplyClearingPose(float baseY, float removed, float finalSink)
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

    internal bool TryClearImmediately()
    {
        if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled)
        {
            return false;
        }

        if (cleared || !GameState.HasShovel || !CanClearDuringCurrentPhase() || !IsUnlocked())
        {
            return false;
        }

        if (clearingRoutine != null)
        {
            StopCoroutine(clearingRoutine);
        }

        FinishClearing();
        return true;
    }

    private void FinishClearing()
    {
        clearingEffects?.Reset();
        cleared = true;
        DayLoopManager manager = spawnManager;
        int completedDay = manager != null ? manager.CurrentDay : -1;
        string completedTaskId = assignedTaskId;
        clearingRoutine = null;

        if (snowCollider != null)
        {
            snowCollider.enabled = false;
        }
        if (snowRenderer != null)
        {
            snowRenderer.enabled = false;
        }

        // Snapshot before the callback: returning to the pool may reconfigure this pile.
        System.Action callback = onCleared;
        onCleared = null;
        try
        {
            callback?.Invoke();
        }
        catch (System.Exception exception)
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
        if (clearingRoutine == null)
        {
            return;
        }

        StopCoroutine(clearingRoutine);
        clearingRoutine = null;
        if (visualTransform != null)
        {
            visualTransform.localPosition = animationStartLocalPosition;
            visualTransform.localScale = animationStartLocalScale;
        }
        if (snowRenderer != null)
        {
            snowRenderer.enabled = true;
        }
        if (snowCollider != null)
        {
            snowCollider.enabled = true;
        }
        // Interrupted clearing is not completion: no callback or task progress.
    }
}
