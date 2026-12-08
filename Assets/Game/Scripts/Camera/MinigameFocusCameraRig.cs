using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Управляет временной виртуальной камерой мини-игры:
/// берёт текущую позицию камеры и нацеливает её на объект с минимумом лишних движений.
/// Если на линии «камера — цель» стоит игрок, сдвигает камеру в ближайшую свободную сторону
/// (влево или вправо) с проверкой стен/моделей по пути камеры и на линии обзора.
/// </summary>
public sealed class MinigameFocusCameraRig
{
    private const int InactivePriority = -10;
    private const string DefaultCameraName = "MinigameFocusCamera (runtime)";

    private readonly string cameraObjectName;
    private readonly RaycastHit[] obstacleHits = new RaycastHit[8];
    private GameObject cameraObject;
    private CinemachineCamera virtualCamera;
    private bool active;

    public MinigameFocusCameraRig(string cameraObjectName = DefaultCameraName)
    {
        this.cameraObjectName = string.IsNullOrWhiteSpace(cameraObjectName)
            ? DefaultCameraName
            : cameraObjectName;
    }

    public void BeginFocus(
        Bounds targetBounds,
        Transform targetTransform,
        MinigameFocusCameraSettings settings,
        Transform viewerTransform = null)
    {
        if (settings == null)
        {
            return;
        }

        EnsureCamera();
        Transform resolvedViewer = ResolveViewerTransform(viewerTransform);
        Vector3 lookTarget = targetBounds.center + Vector3.up * settings.lookAtYOffset;
        Vector3 cameraPosition = ComputeCameraPosition(lookTarget, resolvedViewer, targetTransform, settings);
        Vector3 viewDirection = lookTarget - cameraPosition;
        Quaternion rotation = viewDirection.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(viewDirection.normalized, Vector3.up)
            : Quaternion.identity;

        cameraObject.transform.SetPositionAndRotation(cameraPosition, rotation);
        ApplyLens(settings.fieldOfView);

        virtualCamera.Priority = settings.priority;
        cameraObject.SetActive(true);
        active = true;
    }

    public void EndFocus()
    {
        if (!active)
        {
            return;
        }

        active = false;
        if (virtualCamera != null)
        {
            virtualCamera.Priority = InactivePriority;
        }
    }

    public void Dispose()
    {
        active = false;
        if (cameraObject != null)
        {
            if (Application.isPlaying)
            {
                Object.Destroy(cameraObject);
            }
            else
            {
                Object.DestroyImmediate(cameraObject);
            }

            cameraObject = null;
            virtualCamera = null;
        }
    }

    /// <summary>
    /// Вычисляет мировые габариты объекта для наведения камеры: явный якорь → основной рендерер →
    /// объединённые рендереры детей → коллайдеры → позиция корня.
    /// </summary>
    public static Bounds ResolveTargetBounds(
        Transform root,
        Renderer primaryRenderer = null,
        Transform focusAnchor = null)
    {
        if (focusAnchor != null)
        {
            return new Bounds(focusAnchor.position, Vector3.zero);
        }

        if (primaryRenderer != null)
        {
            return primaryRenderer.bounds;
        }

        if (root == null)
        {
            return default;
        }

        Bounds bounds = default;
        bool hasBounds = false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer != null && renderer.enabled)
            {
                EncapsulateValidBounds(ref bounds, ref hasBounds, renderer.bounds);
            }
        }

        if (hasBounds)
        {
            return bounds;
        }

        Collider[] colliders = root.GetComponentsInChildren<Collider>(false);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            if (collider != null && collider.enabled && !collider.isTrigger)
            {
                EncapsulateValidBounds(ref bounds, ref hasBounds, collider.bounds);
            }
        }

        return hasBounds ? bounds : new Bounds(root.position, Vector3.one * 0.5f);
    }

    private static void EncapsulateValidBounds(ref Bounds combined, ref bool hasBounds, Bounds next)
    {
        if (next.size.sqrMagnitude <= 1e-6f)
        {
            return;
        }

        if (hasBounds)
        {
            combined.Encapsulate(next);
        }
        else
        {
            combined = next;
            hasBounds = true;
        }
    }

    private static Transform ResolveViewerTransform(Transform viewerTransform)
    {
        if (viewerTransform != null)
        {
            return viewerTransform;
        }

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        return player != null ? player.transform : null;
    }

    private void EnsureCamera()
    {
        if (virtualCamera != null)
        {
            return;
        }

        cameraObject = new GameObject(cameraObjectName)
        {
            hideFlags = HideFlags.DontSave
        };
        if (Application.isPlaying)
        {
            Object.DontDestroyOnLoad(cameraObject);
        }
        virtualCamera = cameraObject.AddComponent<CinemachineCamera>();
        virtualCamera.Priority = InactivePriority;
    }

    private void ApplyLens(float fieldOfView)
    {
        LensSettings lens = virtualCamera.Lens;
        Camera main = Camera.main;
        if (main != null)
        {
            lens.NearClipPlane = main.nearClipPlane;
            lens.FarClipPlane = main.farClipPlane;
        }

        lens.FieldOfView = Mathf.Clamp(fieldOfView, 15f, 90f);
        virtualCamera.Lens = lens;
    }

    private Vector3 ComputeCameraPosition(
        Vector3 lookTarget,
        Transform viewerTransform,
        Transform targetTransform,
        MinigameFocusCameraSettings settings)
    {
        Camera main = Camera.main;
        Vector3 currentPos = main != null
            ? main.transform.position
            : viewerTransform != null
                ? viewerTransform.position + Vector3.up * 1.5f
                : lookTarget - Vector3.forward * 2.5f + Vector3.up * 1.5f;

        if (viewerTransform == null)
        {
            return currentPos;
        }

        Vector3 toTargetXZ = new Vector3(lookTarget.x - currentPos.x, 0f, lookTarget.z - currentPos.z);
        float distXZ = toTargetXZ.magnitude;
        if (distXZ < 0.001f)
        {
            return currentPos;
        }

        Vector3 dirXZ = toTargetXZ / distXZ;
        Vector3 rightXZ = Vector3.Cross(Vector3.up, dirXZ);
        Vector3 playerPos = viewerTransform.position;
        Vector3 toPlayerXZ = new Vector3(playerPos.x - currentPos.x, 0f, playerPos.z - currentPos.z);

        float along = Vector3.Dot(toPlayerXZ, dirXZ);
        if (along <= 0.1f || along >= distXZ - 0.1f)
        {
            return currentPos;
        }

        float signedSide = Vector3.Dot(toPlayerXZ, rightXZ);
        float absSide = Mathf.Abs(signedSide);
        float clearRadius = Mathf.Max(0.1f, settings.playerClearRadius);
        if (absSide >= clearRadius)
        {
            return currentPos;
        }

        // Игрок правее луча -> ближе сместить камеру влево (-rightXZ), и наоборот.
        Vector3 preferredDir = signedSide >= 0f ? -rightXZ : rightXZ;
        float remainFactor = Mathf.Max(0.2f, 1f - along / distXZ);
        float preferredShift = Mathf.Clamp(
            (clearRadius - absSide) / remainFactor + settings.sidePadding,
            0.4f,
            settings.maxSideOffset);
        float alternateShift = Mathf.Clamp(
            (clearRadius + absSide) / remainFactor + settings.sidePadding,
            0.4f,
            settings.maxSideOffset);

        Vector3 sightOrigin = lookTarget + Vector3.up * 0.25f;
        Vector3 preferredCandidate = currentPos + preferredDir * preferredShift;
        float preferredScore = EvaluateCandidate(
            currentPos,
            sightOrigin,
            preferredCandidate,
            settings.obstacleRadius,
            viewerTransform,
            targetTransform,
            out Vector3 preferredSafePos);

        if (preferredScore >= 0.999f)
        {
            return preferredCandidate;
        }

        Vector3 alternateCandidate = currentPos - preferredDir * alternateShift;
        float alternateScore = EvaluateCandidate(
            currentPos,
            sightOrigin,
            alternateCandidate,
            settings.obstacleRadius,
            viewerTransform,
            targetTransform,
            out Vector3 alternateSafePos);

        if (alternateScore >= 0.999f)
        {
            return alternateCandidate;
        }

        return alternateScore > preferredScore ? alternateSafePos : preferredSafePos;
    }

    private float EvaluateCandidate(
        Vector3 camStart,
        Vector3 sightOrigin,
        Vector3 candidate,
        float radius,
        Transform viewerTransform,
        Transform targetTransform,
        out Vector3 safePosition)
    {
        float pathClearance = MeasureClearance(camStart, candidate, radius, viewerTransform, targetTransform, out Vector3 clampedPath);
        float sightClearance = MeasureClearance(sightOrigin, candidate, radius, viewerTransform, targetTransform, out Vector3 clampedSight);

        if (pathClearance >= 0.999f && sightClearance >= 0.999f)
        {
            safePosition = candidate;
            return 1f;
        }

        if (sightClearance < pathClearance)
        {
            safePosition = clampedSight;
            return sightClearance;
        }

        safePosition = clampedPath;
        return pathClearance;
    }

    private float MeasureClearance(
        Vector3 origin,
        Vector3 destination,
        float radius,
        Transform viewerTransform,
        Transform targetTransform,
        out Vector3 clampedPosition)
    {
        Vector3 delta = destination - origin;
        float distance = delta.magnitude;
        if (distance <= 0.05f)
        {
            clampedPosition = destination;
            return 1f;
        }

        Vector3 direction = delta / distance;
        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            Mathf.Max(0.05f, radius),
            direction,
            obstacleHits,
            distance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        float closest = distance;
        for (int i = 0; i < hitCount; i++)
        {
            Collider col = obstacleHits[i].collider;
            if (col == null || IsIgnoredCollider(col, viewerTransform, targetTransform))
            {
                continue;
            }

            if (obstacleHits[i].distance < closest)
            {
                closest = obstacleHits[i].distance;
            }
        }

        if (closest >= distance)
        {
            clampedPosition = destination;
            return 1f;
        }

        float safeDistance = Mathf.Max(0.35f, closest - radius * 0.5f);
        clampedPosition = origin + direction * safeDistance;
        return safeDistance / distance;
    }

    private static bool IsIgnoredCollider(Collider collider, Transform viewerTransform, Transform targetTransform)
    {
        Transform t = collider.transform;
        if (targetTransform != null && (t == targetTransform || t.IsChildOf(targetTransform)))
        {
            return true;
        }

        if (viewerTransform != null && (t == viewerTransform || t.IsChildOf(viewerTransform)))
        {
            return true;
        }

        return t.root != null && t.root.CompareTag("Player");
    }
}
