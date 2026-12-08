#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

public sealed class WoodChoppingMinigameTests
{
    private WoodChoppingGameplaySettings settings;
    private WoodChoppingMinigameLogic logic;

    [SetUp]
    public void SetUp()
    {
        settings = new WoodChoppingGameplaySettings
        {
            baseSpeed = 1.4f,
            speedPerMiss = 0.05f,
            maxSpeed = 1.9f,
            maxStepPerFrame = 0.12f,
            sweetSpotMin = 0.4f,
            sweetSpotMax = 0.6f,
            exactHitMin = 0.45f,
            exactHitMax = 0.55f,
            missGracePadding = 0.035f,
            missGraceDuration = 0.18f,
            hitFeedbackDuration = 0.8f,
            missFeedbackDuration = 0.7f,
            resultDisplayDuration = 0.35f
        };
        logic = new WoodChoppingMinigameLogic(settings);
    }

    private WoodChoppingMinigameLogic.StepResult Step(float dt, bool strike = false, bool cancel = false)
    {
        var input = new WoodChoppingMinigameLogic.InputFrame(dt, strike, cancel);
        return logic.Step(in input);
    }

    private void AdvanceTo(float targetMarker, float stepDt = 0.02f)
    {
        for (int i = 0; i < 200 && logic.Marker < targetMarker; i++)
        {
            Step(stepDt);
        }
    }

    [Test]
    public void MarkerOscillatesBetweenZeroAndOne_AndClampsLargeDeltaTime()
    {
        Step(1.0f); // Should clamp by maxStepPerFrame = 0.12
        Assert.That(logic.Marker, Is.EqualTo(0.12f).Within(0.0001f));

        // Reach right edge and bounce back
        for (int i = 0; i < 12; i++)
        {
            Step(0.1f);
        }

        Assert.That(logic.Marker, Is.LessThan(1f));
        Assert.That(logic.Marker, Is.GreaterThanOrEqualTo(0f));
    }

    [Test]
    public void StrikeInsideCenter_ReportsExactHit_AndEntersResultPhase()
    {
        AdvanceTo(0.49f);
        var hit = Step(0.01f, strike: true);

        Assert.That(hit.HitTriggered, Is.True);
        Assert.That(hit.ExactHit, Is.True);
        Assert.That(hit.SessionFinished, Is.False);
        Assert.That(logic.Succeeded, Is.True);
        Assert.That(logic.FeedbackText, Is.EqualTo("Точно в сучок!"));
        Assert.That(logic.CurrentPhase, Is.EqualTo(WoodChoppingMinigameLogic.Phase.Result));

        // Second strike in Result phase must do nothing
        var ignored = Step(0.1f, strike: true);
        Assert.That(ignored.HitTriggered, Is.False);
        Assert.That(ignored.SessionFinished, Is.False);

        // After remaining resultDisplayDuration (0.35 - 0.1 = 0.25s), finishes cleanly
        var finished = Step(0.3f);
        Assert.That(finished.SessionFinished, Is.True);
        Assert.That(logic.CurrentPhase, Is.EqualTo(WoodChoppingMinigameLogic.Phase.Finished));
    }

    [Test]
    public void StrikeOnEdgeOfSweetSpot_ReportsGoodHit()
    {
        AdvanceTo(0.41f);
        var hit = Step(0.005f, strike: true);

        Assert.That(hit.HitTriggered, Is.True);
        Assert.That(hit.ExactHit, Is.False);
        Assert.That(logic.FeedbackText, Is.EqualTo("Хороший замах!"));
    }

    [Test]
    public void MissLeftAndRight_GiveDirectionalHints_IncreaseSpeedUpToCap_AndResetMarker()
    {
        AdvanceTo(0.20f);
        var leftMiss = Step(0.01f, strike: true);

        Assert.That(leftMiss.MissTriggered, Is.True);
        Assert.That(logic.Misses, Is.EqualTo(1));
        Assert.That(logic.Marker, Is.EqualTo(0f));
        Assert.That(logic.Speed, Is.EqualTo(1.45f).Within(0.0001f));
        Assert.That(logic.FeedbackText, Is.EqualTo("Чуть правее…"));

        AdvanceTo(0.75f);
        var rightMiss = Step(0.01f, strike: true);

        Assert.That(rightMiss.MissTriggered, Is.True);
        Assert.That(logic.Misses, Is.EqualTo(2));
        Assert.That(logic.FeedbackText, Is.EqualTo("Чуть левее…"));

        for (int i = 0; i < 20; i++)
        {
            Step(0.01f, strike: true); // Repeated misses at 0
        }

        Assert.That(logic.Speed, Is.EqualTo(settings.maxSpeed).Within(0.0001f));
    }

    [Test]
    public void GraceWindowAfterMiss_AllowsSlightlyWiderHit_OnlyWhileActive()
    {
        settings.missGraceDuration = 0.30f;
        logic.Reset();

        // Trigger a miss so grace window becomes active
        Step(0.05f, strike: true);
        Assert.That(logic.Misses, Is.EqualTo(1));

        // Reach ~0.378 (within 0.4 - 0.035 = 0.365) while graceTimer is still > 0
        for (int i = 0; i < 13; i++)
        {
            Step(0.02f); // 0.26s elapsed (< 0.30s)
        }

        var graceHit = Step(0.001f, strike: true);
        Assert.That(graceHit.HitTriggered, Is.True);

        // Now repeat with expired grace window at the exact same marker position: must miss
        logic.Reset();
        Step(0.05f, strike: true);
        Assert.That(logic.Misses, Is.EqualTo(1));

        // Let graceTimer (0.30s) expire naturally via a full 0 -> 1 -> 0 cycle (~1.38s)
        for (int i = 0; i < 140; i++)
        {
            Step(0.01f);
        }
        AdvanceTo(0.375f, 0.005f);
        Assert.That(logic.Marker, Is.GreaterThanOrEqualTo(0.365f).And.LessThan(0.4f));

        var expiredHit = Step(0.001f, strike: true);
        Assert.That(expiredHit.HitTriggered, Is.False);
        Assert.That(expiredHit.MissTriggered, Is.True);
    }

    [Test]
    public void CancelPressed_EndsSessionWithoutSuccess()
    {
        AdvanceTo(0.3f);
        var cancelled = Step(0.01f, cancel: true);

        Assert.That(cancelled.Cancelled, Is.True);
        Assert.That(cancelled.SessionFinished, Is.True);
        Assert.That(logic.Succeeded, Is.False);
        Assert.That(logic.CurrentPhase, Is.EqualTo(WoodChoppingMinigameLogic.Phase.Finished));
    }
}
#endif
