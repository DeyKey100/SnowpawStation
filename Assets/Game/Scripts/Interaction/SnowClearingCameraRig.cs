using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Управляет виртуальной камерой мини-игры уборки снега:
/// плавно отводит взгляд в сторону от линии «игрок — сугроб» и центрирует кадр на сугробе.
/// Весь код камеры изолирован здесь: при смене задумки достаточно изменить только этот класс.
/// </summary>
public sealed class SnowClearingCameraRig
{
    private const int InactivePriority = -10;

    private readonly RaycastHit[] obstacleHits = new RaycastHit[8];
    private GameObject cameraObject;
    private CinemachineCamera virtualCamera;
    private bool active;

    public void BeginFocus(
        Bounds targetBounds,
        Transform viewerTransform,
        Transform pileTransform,
        SnowClearingSettings settings)
    {
        if (settings == null)
        {
            return;
        }

        EnsureCamera();
        Vector3 lookTarget = targetBounds.center + Vector3.up * settings.cameraLookAtYOffset;
        Vector3 cameraPosition = ComputeCameraPosition(targetBounds.center, viewerTransform, pileTransform, settings);
        Vector3 viewDirection = lookTarget - cameraPosition;
        Quaternion rotation = viewDirection.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(viewDirection.normalized, Vector3.up)
            : Quaternion.identity;

        cameraObject.transform.SetPositionAndRotation(cameraPosition, rotation);
        ApplyLens(settings.cameraFieldOfView);

        virtualCamera.Priority = settings.cameraPriority;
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
            Object.Destroy(cameraObject);
            cameraObject = null;
            virtualCamera = null;
        }
    }

    private void EnsureCamera()
    {
        if (virtualCamera != null)
        {
            return;
        }

        cameraObject = new GameObject("SnowClearingCamera (runtime)")
        {
            hideFlags = HideFlags.DontSave
        };
        Object.DontDestroyOnLoad(cameraObject);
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
        Vector3 pileCenter,
        Transform viewerTransform,
        Transform pileTransform,
        SnowClearingSettings settings)
    {
        Vector3 forward = ResolveHorizontalForward(pileCenter, viewerTransform);
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        Vector3 origin = pileCenter + Vector3.up * Mathf.Max(0.25f, settings.cameraLookAtYOffset + 0.25f);

        Vector3 primary = BuildCandidatePosition(pileCenter, forward, right, settings.cameraSideOffset, settings);
        float primaryClearance = MeasureClearance(origin, primary, settings.cameraObstacleRadius, pileTransform, out Vector3 clampedPrimary);
        if (primaryClearance >= 0.999f)
        {
            return primary;
        }

        // Если с основной стороны мешает стена или колонка — пробуем противоположную сторону.
        if (!Mathf.Approximately(settings.cameraSideOffset, 0f))
        {
            Vector3 mirrored = BuildCandidatePosition(pileCenter, forward, right, -settings.cameraSideOffset, settings);
            float mirroredClearance = MeasureClearance(origin, mirrored, settings.cameraObstacleRadius, pileTransform, out Vector3 clampedMirrored);
            if (mirroredClearance > primaryClearance)
            {
                return mirroredClearance >= 0.999f ? mirrored : clampedMirrored;
            }
        }

        return clampedPrimary;
    }

    private static Vector3 ResolveHorizontalForward(Vector3 pileCenter, Transform viewerTransform)
    {
        Vector3 forward = Vector3.zero;
        if (viewerTransform != null)
        {
            forward = pileCenter - viewerTransform.position;
            forward.y = 0f;
        }

        if (forward.sqrMagnitude < 0.001f)
        {
            Camera main = Camera.main;
            if (main != null)
            {
                forward = main.transform.forward;
                forward.y = 0f;
            }
        }

        return forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
    }

    private static Vector3 BuildCandidatePosition(
        Vector3 pileCenter,
        Vector3 forward,
        Vector3 right,
        float sideOffset,
        SnowClearingSettings settings)
    {
        return pileCenter
            - forward * settings.cameraBackDistance
            + right * sideOffset
            + Vector3.up * settings.cameraHeightOffset;
    }

    private float MeasureClearance(
        Vector3 origin,
        Vector3 destination,
        float radius,
        Transform pileTransform,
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
            if (col == null || IsIgnoredCollider(col, pileTransform))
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

        float safeDistance = Mathf.Max(0.45f, closest - radius * 0.5f);
        clampedPosition = origin + direction * safeDistance;
        return safeDistance / distance;
    }

    private static bool IsIgnoredCollider(Collider collider, Transform pileTransform)
    {
        Transform t = collider.transform;
        if (pileTransform != null && (t == pileTransform || t.IsChildOf(pileTransform)))
        {
            return true;
        }

        return t.root != null && t.root.CompareTag("Player");
    }
}
