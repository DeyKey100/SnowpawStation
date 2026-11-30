using UnityEngine;

/// <summary>
/// Заготовленная точка для сугроба в StationMain. Расставляется в сцене руками
/// (стартовый набор создаёт меню Snowpaw/Snow Piles), SnowPileSpawner в начале каждого
/// дня случайно занимает часть точек. Рамка в Scene View показывает габариты сугроба в этой точке.
/// </summary>
[DisallowMultipleComponent]
public sealed class SnowSpawnPoint : MonoBehaviour
{
    [Tooltip("Выключенная точка остаётся в сцене, но в спавне не участвует")]
    [SerializeField] private bool isActive = true;

    private static readonly Vector3 PileGizmoSize = new Vector3(2.0f, 0.5f, 1.5f);

    public bool IsActive => isActive;

    private void OnDrawGizmos()
    {
        Gizmos.color = GizmoColor(1f);
        Vector3 position = transform.position;
        Gizmos.DrawWireCube(position, PileGizmoSize);
        Gizmos.DrawLine(position, position + Vector3.up);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = GizmoColor(0.25f);
        Gizmos.DrawCube(transform.position, PileGizmoSize);
    }

    private Color GizmoColor(float alpha)
    {
        return isActive ? new Color(0.55f, 0.85f, 1f, alpha) : new Color(0.5f, 0.5f, 0.5f, alpha);
    }
}
