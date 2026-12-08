using System;
using UnityEngine;

/// <summary>
/// Параметры мини-игры колки дров. Все числа собраны в одном месте,
/// чтобы баланс настраивался в инспекторе поленницы или подменялся в тестах.
/// </summary>
[Serializable]
public sealed class WoodChoppingGameplaySettings
{
    [Header("Движение бегунка")]
    [Tooltip("Стартовая скорость бегунка (доля полоски в секунду).")]
    [Min(0.1f)] public float baseSpeed = 1.4f;

    [Tooltip("Ускорение бегунка за каждый промах.")]
    [Min(0f)] public float speedPerMiss = 0.05f;

    [Tooltip("Максимальная скорость бегунка, чтобы полоса оставалась читаемой.")]
    [Min(0.1f)] public float maxSpeed = 1.9f;

    [Tooltip("Предел сдвига бегунка за кадр при просадке FPS.")]
    [Range(0.01f, 0.5f)] public float maxStepPerFrame = 0.12f;

    [Header("Зона удара (0..1)")]
    [Tooltip("Левая граница зелёной зоны попадания.")]
    [Range(0f, 1f)] public float sweetSpotMin = 0.4f;

    [Tooltip("Правая граница зелёной зоны попадания.")]
    [Range(0f, 1f)] public float sweetSpotMax = 0.6f;

    [Tooltip("Левая граница центра точного удара («Точно в сучок!»).")]
    [Range(0f, 1f)] public float exactHitMin = 0.45f;

    [Tooltip("Правая граница центра точного удара («Точно в сучок!»).")]
    [Range(0f, 1f)] public float exactHitMax = 0.55f;

    [Header("Послабление и тайминги")]
    [Tooltip("Расширение зоны удара с каждой стороны в окне послабления после промаха.")]
    [Range(0f, 0.2f)] public float missGracePadding = 0.035f;

    [Tooltip("Длительность (сек) окна послабления после промаха.")]
    [Min(0f)] public float missGraceDuration = 0.18f;

    [Tooltip("Сколько секунд показывать сообщение при попадании.")]
    [Min(0f)] public float hitFeedbackDuration = 0.8f;

    [Tooltip("Сколько секунд показывать подсказку после промаха.")]
    [Min(0f)] public float missFeedbackDuration = 0.7f;

    [Tooltip("Сколько секунд держать результат после удачного удара перед закрытием.")]
    [Min(0f)] public float resultDisplayDuration = 0.35f;

    public float SweetSpotMinNormalized => Mathf.Clamp01(Mathf.Min(sweetSpotMin, sweetSpotMax));
    public float SweetSpotMaxNormalized => Mathf.Clamp01(Mathf.Max(sweetSpotMin, sweetSpotMax));
    public float ExactHitMinNormalized => Mathf.Clamp(Mathf.Min(exactHitMin, exactHitMax), SweetSpotMinNormalized, SweetSpotMaxNormalized);
    public float ExactHitMaxNormalized => Mathf.Clamp(Mathf.Max(exactHitMin, exactHitMax), SweetSpotMinNormalized, SweetSpotMaxNormalized);
    public float EffectiveMaxSpeed => Mathf.Max(baseSpeed, maxSpeed);
}
