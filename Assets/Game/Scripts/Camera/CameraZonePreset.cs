using UnityEngine;

/// <summary>
/// Пресет ракурса орбитальной камеры для отдельной зоны или точки входа:
/// задаёт угол (yaw), наклон (pitch) и зум (дистанцию орбиты).
/// </summary>
[CreateAssetMenu(menuName = "Snowpaw/Camera Zone Preset", fileName = "CameraZonePreset")]
public sealed class CameraZonePreset : ScriptableObject
{
    private const float MinOrbitRadius = 0.5f;
    private const float MaxPitchDegrees = 85f;

    [Header("Направление орбиты (градусы)")]
    [Tooltip("Горизонтальный угол центра коридора вокруг игрока (градусы).")]
    [Range(-180f, 180f)]
    [SerializeField] private float yaw = 45f;

    [Tooltip("Вертикальный наклон центра коридора (градусы).")]
    [Range(-85f, 85f)]
    [SerializeField] private float pitch = 34f;

    [Header("Зум (дистанция орбиты)")]
    [Tooltip("Расстояние камеры от цели в метрах (CinemachineOrbitalFollow.Radius).")]
    [Min(MinOrbitRadius)]
    [SerializeField] private float orbitRadius = 5.6f;

    public float Yaw => yaw;
    public float Pitch => Mathf.Clamp(pitch, -MaxPitchDegrees, MaxPitchDegrees);
    public float OrbitRadius => Mathf.Max(MinOrbitRadius, orbitRadius);
    public string ZoneKey => string.IsNullOrEmpty(name) ? nameof(CameraZonePreset) : name;

    public void SetValues(float yaw, float pitch, float orbitRadius)
    {
        this.yaw = yaw;
        this.pitch = Mathf.Clamp(pitch, -MaxPitchDegrees, MaxPitchDegrees);
        this.orbitRadius = Mathf.Max(MinOrbitRadius, orbitRadius);
    }

    private void OnValidate()
    {
        pitch = Mathf.Clamp(pitch, -MaxPitchDegrees, MaxPitchDegrees);
        orbitRadius = Mathf.Max(MinOrbitRadius, orbitRadius);
    }
}
