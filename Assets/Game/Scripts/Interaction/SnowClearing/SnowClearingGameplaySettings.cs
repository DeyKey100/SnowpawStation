using System;
using UnityEngine;

/// <summary>
/// Параметры мини-игры уборки сугроба. Все числа собраны в одном месте,
/// чтобы баланс (число бросков, тайминги, порог смахивания, ракурс камеры)
/// легко настраивался в инспекторе префаба или в коде.
/// </summary>
[Serializable]
public sealed class SnowClearingGameplaySettings
{
    [Header("Прогресс и заряд круга")]
    [Tooltip("Сколько полных (100%) бросков требуется, чтобы полностью смести сугроб.")]
    [Min(1f)] public float fullThrowsToClear = 5f;

    [Tooltip("Время (сек) полного заполнения круга от 0% до 100% при удержании ЛКМ внутри него.")]
    [Min(0.1f)] public float fillDuration = 1.5f;

    [Tooltip("Время (сек) полного сброса круга от 100% до 0% при отпускании ЛКМ или выходе за круг.")]
    [Min(0.05f)] public float drainDuration = 0.5f;

    [Tooltip("Минимальное заполнение круга (0..1), при котором засчитывается бросок.")]
    [Range(0.01f, 0.5f)] public float minChargeToThrow = 0.08f;

    [Tooltip("Небольшая пауза (сек) после броска перед следующим набором круга.")]
    [Min(0f)] public float postThrowCooldown = 0.12f;

    [Header("Круг и смахивание (доли меньшей стороны экрана)")]
    [Tooltip("Радиус круга в центре экрана как доля от min(width, height).")]
    [Range(0.04f, 0.30f)] public float circleRadiusFraction = 0.11f;

    [Tooltip("Минимальная скорость курсора для смахивания (в долях min(width, height) в секунду).")]
    [Min(0.2f)] public float swipeSpeedFraction = 0.70f;

    [Tooltip("Минимальная дистанция прохода курсора в окне сэмплирования (доля min(width, height)).")]
    [Min(0.01f)] public float swipeMinDistanceFraction = 0.025f;

    [Tooltip("Длительность скользящего окна (сек) для расчёта скорости и направления выхода из круга.")]
    [Range(0.04f, 0.25f)] public float swipeSampleWindow = 0.12f;

    [Header("Анимация сугроба")]
    [Tooltip("Время (сек) плавного оседания сугроба после каждого броска.")]
    [Min(0.02f)] public float pileShrinkDuration = 0.22f;

    public float FillRate => 1f / Mathf.Max(0.01f, fillDuration);
    public float DrainRate => 1f / Mathf.Max(0.01f, drainDuration);

    public float GetCircleRadiusPx(float screenMinDim)
    {
        return Mathf.Max(24f, screenMinDim * Mathf.Clamp(circleRadiusFraction, 0.03f, 0.35f));
    }

    public float GetSwipeMinDistancePx(float screenMinDim)
    {
        return Mathf.Max(12f, screenMinDim * Mathf.Max(0.01f, swipeMinDistanceFraction));
    }

    public float GetSwipeMinSpeedPxPerSec(float screenMinDim)
    {
        return Mathf.Max(60f, screenMinDim * Mathf.Max(0.2f, swipeSpeedFraction));
    }

    /// <summary>
    /// Переводит накопленный заряд круга (0..1) в долю убранного сугроба (0..1).
    /// Выделено в один метод, чтобы при желании легко заменить линейную зависимость на нелинейную.
    /// </summary>
    public float EvaluateThrowProgress(float charge)
    {
        float clamped = Mathf.Clamp01(charge);
        if (clamped < minChargeToThrow)
        {
            return 0f;
        }

        return clamped / Mathf.Max(1f, fullThrowsToClear);
    }
}
