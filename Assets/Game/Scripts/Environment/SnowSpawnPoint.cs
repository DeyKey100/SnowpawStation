using UnityEngine;

/// <summary>
/// Заготовленная точка для сугроба в StationMain. Расставляется в сцене руками
/// (стартовый набор создаёт меню Snowpaw/Snow Piles), SnowPileSpawner в начале каждого
/// дня случайно занимает часть точек. Рамка в Scene View — зона, которая должна быть
/// свободна от стен, машин и пропов, иначе точка в этот день пропускается.
/// </summary>
[DisallowMultipleComponent]
public sealed class SnowSpawnPoint : MonoBehaviour
{
    [Tooltip("Выключенная точка остаётся в сцене, но в спавне не участвует")]
    [SerializeField] private bool isActive = true;

    [Tooltip("Точка вплотную к стене или двери: проверять только сам сугроб, без запаса на обход игроком")]
    [SerializeField] private bool tightCheck;

    public bool IsActive => isActive;

    public bool TightCheck
    {
        get => tightCheck;
        internal set => tightCheck = value;
    }

    private Vector3 CheckSize =>
        (tightCheck ? SnowPileSpawner.TightCheckHalfExtents : SnowPileSpawner.CheckHalfExtents) * 2f;

    private void OnDrawGizmos()
    {
        Gizmos.color = GizmoColor(1f);
        Vector3 position = transform.position;
        Gizmos.DrawWireCube(CheckCenter(position), CheckSize);
        Gizmos.DrawLine(position, position + Vector3.up);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = GizmoColor(0.25f);
        Gizmos.DrawCube(CheckCenter(transform.position), CheckSize);
    }

    private Color GizmoColor(float alpha)
    {
        return isActive ? new Color(0.55f, 0.85f, 1f, alpha) : new Color(0.5f, 0.5f, 0.5f, alpha);
    }

    private static Vector3 CheckCenter(Vector3 position)
    {
        // Та же зона, что проверяет спавнер (Terrain в игре может приподнять её).
        return position + Vector3.up * 0.01f;
    }
}
