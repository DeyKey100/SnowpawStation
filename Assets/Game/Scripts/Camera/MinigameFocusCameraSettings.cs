using System;
using UnityEngine;

/// <summary>
/// Настройки фокус-камеры мини-игр: дистанция обхода игрока,
/// смещение точки взгляда, угол обзора, приоритет и радиус проверки препятствий.
/// </summary>
[Serializable]
public sealed class MinigameFocusCameraSettings
{
    [Header("Обход игрока и нацеливание")]
    [Tooltip("Половина ширины коридора перед целью (м): если игрок стоит на линии «камера — цель» ближе этого радиуса, камера сдвигается вбок.")]
    [Min(0.1f)] public float playerClearRadius = 0.75f;

    [Tooltip("Дополнительный запас бокового сдвига (м) при обходе игрока.")]
    [Min(0f)] public float sidePadding = 0.35f;

    [Tooltip("Максимальный боковой сдвиг камеры (м) при обходе игрока.")]
    [Min(0.5f)] public float maxSideOffset = 3.5f;

    [Tooltip("Вертикальное смещение точки прицеливания камеры относительно центра цели.")]
    public float lookAtYOffset = 0.05f;

    [Header("Линза и препятствия")]
    [Tooltip("Поле зрения виртуальной камеры (градусы).")]
    [Range(20f, 75f)] public float fieldOfView = 55f;

    [Tooltip("Приоритет виртуальной камеры мини-игры (выше DialogueCamera = 20).")]
    public int priority = 30;

    [Tooltip("Радиус проверки препятствий (стены, здания, машины) для пути камеры и линии обзора.")]
    [Min(0.05f)] public float obstacleRadius = 0.22f;
}
