using UnityEngine;

/// <summary>
/// Чистая логика и конечный автомат мини-игры уборки снега (без зависимостей от UI/сцены).
/// Нажатие и удержание ЛКМ внутри круга заряжает его (0..1 за fillDuration).
/// При отпускании ЛКМ или медленном выходе за круг заряд сбрасывается (за drainDuration).
/// Бросок срабатывает сразу при выходе курсора за пределы круга, если ЛКМ всё ещё зажата,
/// круг хотя бы частично заполнен и скорость движения курсора превышает порог.
/// </summary>
public sealed class SnowClearingMinigameLogic
{
    public enum Phase
    {
        Ready = 0,
        Charging = 1,
        Draining = 2,
        Cooldown = 3
    }

    public readonly struct InputFrame
    {
        public readonly Vector2 CursorGuiPos;
        public readonly bool LeftPressedThisFrame;
        public readonly bool LeftHeld;
        public readonly float UnscaledTime;
        public readonly float DeltaTime;
        public readonly Vector2 CircleCenterGui;
        public readonly float ScreenMinDim;

        public InputFrame(
            Vector2 cursorGuiPos,
            bool leftPressedThisFrame,
            bool leftHeld,
            float unscaledTime,
            float deltaTime,
            Vector2 circleCenterGui,
            float screenMinDim)
        {
            CursorGuiPos = cursorGuiPos;
            LeftPressedThisFrame = leftPressedThisFrame;
            LeftHeld = leftHeld;
            UnscaledTime = unscaledTime;
            DeltaTime = deltaTime;
            CircleCenterGui = circleCenterGui;
            ScreenMinDim = screenMinDim;
        }
    }

    public readonly struct StepResult
    {
        public readonly bool ThrowTriggered;
        public readonly float ThrowCharge;
        public readonly float ThrowPileProgress;
        public readonly Vector2 ThrowDirectionGui;

        public StepResult(bool throwTriggered, float throwCharge, float throwPileProgress, Vector2 throwDirectionGui)
        {
            ThrowTriggered = throwTriggered;
            ThrowCharge = throwCharge;
            ThrowPileProgress = throwPileProgress;
            ThrowDirectionGui = throwDirectionGui;
        }
    }

    private readonly SnowClearingGameplaySettings settings;
    private SwipeDetector swipeDetector;
    private Phase currentPhase;
    private float charge;
    private float cooldownTimer;
    private bool waitingForRelease;
    private bool isCursorInsideCircle;

    public Phase CurrentPhase => currentPhase;
    public float Charge => charge;
    public bool IsCursorInsideCircle => isCursorInsideCircle;

    public SnowClearingMinigameLogic(SnowClearingGameplaySettings settings)
    {
        this.settings = settings ?? new SnowClearingGameplaySettings();
        swipeDetector = new SwipeDetector(32);
        Reset();
    }

    public void Reset()
    {
        currentPhase = Phase.Ready;
        charge = 0f;
        cooldownTimer = 0f;
        waitingForRelease = false;
        isCursorInsideCircle = false;
        swipeDetector.Reset();
    }

    public void ResetSwipeHistory()
    {
        swipeDetector.Reset();
    }

    public StepResult Step(in InputFrame input)
    {
        float dt = Mathf.Max(0f, input.DeltaTime);
        float radius = settings.GetCircleRadiusPx(input.ScreenMinDim);
        isCursorInsideCircle = (input.CursorGuiPos - input.CircleCenterGui).sqrMagnitude <= radius * radius;

        if (waitingForRelease && !input.LeftHeld)
        {
            waitingForRelease = false;
        }

        swipeDetector.Record(input.CursorGuiPos, input.UnscaledTime);

        switch (currentPhase)
        {
            case Phase.Cooldown:
                cooldownTimer = Mathf.Max(0f, cooldownTimer - dt);
                if (cooldownTimer <= 0f)
                {
                    currentPhase = Phase.Ready;
                }
                return default;

            case Phase.Ready:
                charge = 0f;
                if (!waitingForRelease && input.LeftPressedThisFrame && isCursorInsideCircle)
                {
                    BeginCharging(input, dt);
                }
                return default;

            case Phase.Charging:
                return StepCharging(input, dt);

            case Phase.Draining:
                return StepDraining(input, dt);

            default:
                return default;
        }
    }

    private void BeginCharging(in InputFrame input, float dt)
    {
        currentPhase = Phase.Charging;
        swipeDetector.Reset();
        swipeDetector.Record(input.CursorGuiPos, input.UnscaledTime);
        if (input.LeftHeld)
        {
            charge = Mathf.Min(1f, charge + dt * settings.FillRate);
        }
    }

    private StepResult StepCharging(in InputFrame input, float dt)
    {
        if (!input.LeftHeld)
        {
            currentPhase = Phase.Draining;
            DrainStep(dt);
            return default;
        }

        if (isCursorInsideCircle)
        {
            charge = Mathf.Min(1f, charge + dt * settings.FillRate);
            return default;
        }

        if (TryTriggerExitThrow(input, out StepResult throwResult))
        {
            return throwResult;
        }

        currentPhase = Phase.Draining;
        waitingForRelease = true;
        DrainStep(dt);
        return default;
    }

    private StepResult StepDraining(in InputFrame input, float dt)
    {
        if (!waitingForRelease && input.LeftPressedThisFrame && isCursorInsideCircle)
        {
            BeginCharging(input, dt);
            return default;
        }

        DrainStep(dt);
        return default;
    }

    private bool TryTriggerExitThrow(in InputFrame input, out StepResult result)
    {
        result = default;
        if (charge < settings.minChargeToThrow)
        {
            return false;
        }

        float minDistance = settings.GetSwipeMinDistancePx(input.ScreenMinDim);
        float minSpeed = settings.GetSwipeMinSpeedPxPerSec(input.ScreenMinDim);
        if (!swipeDetector.TryDetectFastSwipe(input.UnscaledTime, minDistance, minSpeed,
                settings.swipeSampleWindow, out Vector2 direction))
        {
            return false;
        }

        float throwCharge = charge;
        float progress = settings.EvaluateThrowProgress(throwCharge);
        if (progress <= 0f)
        {
            return false;
        }

        charge = 0f;
        cooldownTimer = settings.postThrowCooldown;
        currentPhase = cooldownTimer > 0f ? Phase.Cooldown : Phase.Ready;
        waitingForRelease = true;
        swipeDetector.Reset();

        result = new StepResult(true, throwCharge, progress, direction);
        return true;
    }

    private void DrainStep(float dt)
    {
        charge = Mathf.Max(0f, charge - dt * settings.DrainRate);
        if (charge <= 0f)
        {
            charge = 0f;
            currentPhase = Phase.Ready;
        }
    }

    /// <summary>Кольцевой буфер позиций курсора без аллокаций памяти.</summary>
    private struct SwipeDetector
    {
        private readonly struct Sample
        {
            public readonly Vector2 Position;
            public readonly float Time;

            public Sample(Vector2 position, float time)
            {
                Position = position;
                Time = time;
            }
        }

        private readonly Sample[] samples;
        private int head;
        private int count;

        public SwipeDetector(int capacity)
        {
            samples = new Sample[Mathf.Max(4, capacity)];
            head = 0;
            count = 0;
        }

        public void Reset()
        {
            head = 0;
            count = 0;
        }

        public void Record(Vector2 position, float time)
        {
            samples[head] = new Sample(position, time);
            head = (head + 1) % samples.Length;
            if (count < samples.Length)
            {
                count++;
            }
        }

        public bool TryDetectFastSwipe(
            float currentTime,
            float minDistancePx,
            float minSpeedPxPerSec,
            float windowSeconds,
            out Vector2 direction)
        {
            direction = Vector2.zero;
            if (count < 2)
            {
                return false;
            }

            int latestIdx = (head - 1 + samples.Length) % samples.Length;
            Sample latest = samples[latestIdx];
            float minDistSq = minDistancePx * minDistancePx;
            float bestDistSq = 0f;
            Vector2 bestDelta = Vector2.zero;

            for (int offset = 1; offset < count; offset++)
            {
                int idx = (latestIdx - offset + samples.Length) % samples.Length;
                Sample past = samples[idx];
                if (currentTime - past.Time > windowSeconds)
                {
                    break;
                }

                float dt = latest.Time - past.Time;
                if (dt < 0.004f)
                {
                    continue;
                }

                Vector2 delta = latest.Position - past.Position;
                float distSq = delta.sqrMagnitude;
                if (distSq < minDistSq)
                {
                    continue;
                }

                float speed = Mathf.Sqrt(distSq) / dt;
                if (speed >= minSpeedPxPerSec && distSq > bestDistSq)
                {
                    bestDistSq = distSq;
                    bestDelta = delta;
                }
            }

            if (bestDistSq <= 0f)
            {
                return false;
            }

            direction = bestDelta / Mathf.Sqrt(bestDistSq);
            return true;
        }
    }
}
