using UnityEngine;

/// <summary>
/// Чистая логика и конечный автомат мини-игры колки дров (без зависимостей от UI, звука и сцены).
/// Бегунок ходит по шкале 0..1; удар в зелёной зоне завершает замах успехом,
/// промах ускоряет бегунок и на короткое время слегка расширяет зону послабления.
/// </summary>
public sealed class WoodChoppingMinigameLogic
{
    public enum Phase
    {
        Running = 0,
        Result = 1,
        Finished = 2
    }

    public readonly struct InputFrame
    {
        public readonly float DeltaTime;
        public readonly bool StrikePressed;
        public readonly bool CancelPressed;

        public InputFrame(float deltaTime, bool strikePressed, bool cancelPressed)
        {
            DeltaTime = deltaTime;
            StrikePressed = strikePressed;
            CancelPressed = cancelPressed;
        }
    }

    public readonly struct StepResult
    {
        public readonly bool HitTriggered;
        public readonly bool ExactHit;
        public readonly bool MissTriggered;
        public readonly bool Cancelled;
        public readonly bool SessionFinished;

        public StepResult(
            bool hitTriggered,
            bool exactHit,
            bool missTriggered,
            bool cancelled,
            bool sessionFinished)
        {
            HitTriggered = hitTriggered;
            ExactHit = exactHit;
            MissTriggered = missTriggered;
            Cancelled = cancelled;
            SessionFinished = sessionFinished;
        }
    }

    private readonly WoodChoppingGameplaySettings settings;

    private Phase currentPhase;
    private float marker;
    private float direction;
    private float speed;
    private int misses;
    private float feedbackTimer;
    private float graceTimer;
    private float resultTimer;
    private string feedbackText;
    private bool succeeded;

    public Phase CurrentPhase => currentPhase;
    public float Marker => marker;
    public float Speed => speed;
    public int Misses => misses;
    public float FeedbackTimer => feedbackTimer;
    public float ResultTimer => resultTimer;
    public string FeedbackText => feedbackText;
    public bool Succeeded => succeeded;

    public WoodChoppingMinigameLogic(WoodChoppingGameplaySettings settings)
    {
        this.settings = settings ?? new WoodChoppingGameplaySettings();
        Reset();
    }

    public void Reset()
    {
        currentPhase = Phase.Running;
        marker = 0f;
        direction = 1f;
        speed = Mathf.Max(0.1f, settings.baseSpeed);
        misses = 0;
        feedbackTimer = 0f;
        graceTimer = 0f;
        resultTimer = 0f;
        feedbackText = string.Empty;
        succeeded = false;
    }

    public StepResult Step(in InputFrame input)
    {
        if (currentPhase == Phase.Finished)
        {
            return new StepResult(false, false, false, false, true);
        }

        float dt = Mathf.Max(0f, input.DeltaTime);
        feedbackTimer = Mathf.Max(0f, feedbackTimer - dt);
        graceTimer = Mathf.Max(0f, graceTimer - dt);

        if (currentPhase == Phase.Result)
        {
            return StepResultPhase(dt, input.CancelPressed);
        }

        if (input.CancelPressed)
        {
            currentPhase = Phase.Finished;
            succeeded = false;
            return new StepResult(false, false, false, true, true);
        }

        AdvanceMarker(dt);

        if (!input.StrikePressed)
        {
            return default;
        }

        return EvaluateStrike();
    }

    private StepResult StepResultPhase(float dt, bool cancelPressed)
    {
        if (cancelPressed)
        {
            resultTimer = 0f;
            currentPhase = Phase.Finished;
            return new StepResult(false, false, false, false, true);
        }

        resultTimer = Mathf.Max(0f, resultTimer - dt);
        if (resultTimer <= 0f)
        {
            currentPhase = Phase.Finished;
            return new StepResult(false, false, false, false, true);
        }

        return default;
    }

    private void AdvanceMarker(float dt)
    {
        // Ограничиваем шаг за кадр: при просадке FPS бегунок не должен перепрыгивать полосу.
        float step = Mathf.Clamp(speed * dt, 0f, Mathf.Max(0.001f, settings.maxStepPerFrame));
        marker += direction * step;

        if (marker >= 1f)
        {
            marker = 1f;
            direction = -1f;
        }
        else if (marker <= 0f)
        {
            marker = 0f;
            direction = 1f;
        }
    }

    private StepResult EvaluateStrike()
    {
        float sweetMin = settings.SweetSpotMinNormalized;
        float sweetMax = settings.SweetSpotMaxNormalized;
        float forgiveness = graceTimer > 0f ? Mathf.Max(0f, settings.missGracePadding) : 0f;

        if (marker >= sweetMin - forgiveness && marker <= sweetMax + forgiveness)
        {
            bool exact = marker >= settings.ExactHitMinNormalized && marker <= settings.ExactHitMaxNormalized;
            succeeded = true;
            feedbackText = exact ? "Точно в сучок!" : "Хороший замах!";
            feedbackTimer = Mathf.Max(0f, settings.hitFeedbackDuration);
            resultTimer = Mathf.Max(0f, settings.resultDisplayDuration);

            bool finishedNow = resultTimer <= 0f;
            currentPhase = finishedNow ? Phase.Finished : Phase.Result;
            return new StepResult(true, exact, false, false, finishedNow);
        }

        bool wasLeft = marker < sweetMin;
        misses++;
        speed = Mathf.Min(
            Mathf.Max(0.1f, settings.baseSpeed) + Mathf.Max(0f, settings.speedPerMiss) * misses,
            settings.EffectiveMaxSpeed);
        marker = 0f;
        direction = 1f;
        graceTimer = Mathf.Max(0f, settings.missGraceDuration);
        feedbackText = wasLeft ? "Чуть правее…" : "Чуть левее…";
        feedbackTimer = Mathf.Max(0f, settings.missFeedbackDuration);
        return new StepResult(false, false, true, false, false);
    }
}
