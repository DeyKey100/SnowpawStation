#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

public sealed class SnowClearingMinigameTests
{
    private const float ScreenMin = 1000f;
    private static readonly Vector2 Center = new Vector2(500f, 500f);

    private SnowClearingGameplaySettings settings;
    private SnowClearingMinigameLogic logic;
    private float time;

    [SetUp]
    public void SetUp()
    {
        settings = new SnowClearingGameplaySettings
        {
            fullThrowsToClear = 5f,
            fillDuration = 1.5f,
            drainDuration = 0.5f,
            minChargeToThrow = 0.08f,
            postThrowCooldown = 0.1f,
            circleRadiusFraction = 0.10f,      // 100 px
            swipeSpeedFraction = 0.70f,         // 700 px/s
            swipeMinDistanceFraction = 0.025f, // 25 px
            swipeSampleWindow = 0.12f
        };
        logic = new SnowClearingMinigameLogic(settings);
        time = 0f;
    }

    private SnowClearingMinigameLogic.StepResult Step(Vector2 pos, bool pressed, bool held, float dt = 0.02f)
    {
        time += dt;
        var input = new SnowClearingMinigameLogic.InputFrame(
            pos,
            pressed,
            held,
            time,
            dt,
            Center,
            ScreenMin);
        return logic.Step(in input);
    }

    private void HoldInsideFor(float seconds, float dt = 0.02f)
    {
        int steps = Mathf.RoundToInt(seconds / dt);
        for (int i = 0; i < steps; i++)
        {
            Step(Center, i == 0 && logic.CurrentPhase == SnowClearingMinigameLogic.Phase.Ready, true, dt);
        }
    }

    [Test]
    public void HoldingInsideCircle_FillsCompletelyInOneAndHalfSeconds()
    {
        HoldInsideFor(0.75f);
        Assert.That(logic.Charge, Is.EqualTo(0.5f).Within(0.03f));

        HoldInsideFor(0.75f);
        Assert.That(logic.Charge, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void ClickingOutsideCircle_DoesNotStartCharging()
    {
        Vector2 outside = Center + new Vector2(150f, 0f);
        Step(outside, true, true);
        Step(outside, false, true, 0.5f);

        Assert.That(logic.CurrentPhase, Is.EqualTo(SnowClearingMinigameLogic.Phase.Ready));
        Assert.That(logic.Charge, Is.EqualTo(0f));
    }

    [Test]
    public void ReleasingMouse_DrainsCompletelyInHalfSecond_WithoutThrowing()
    {
        HoldInsideFor(1.5f);
        Assert.That(logic.Charge, Is.EqualTo(1f).Within(0.001f));

        for (int i = 0; i < 12; i++)
        {
            var res = Step(Center, false, false, 0.02f);
            Assert.That(res.ThrowTriggered, Is.False);
        }
        Assert.That(logic.Charge, Is.LessThan(0.6f).And.GreaterThan(0.4f));

        for (int i = 0; i < 14; i++)
        {
            var res = Step(Center, false, false, 0.02f);
            Assert.That(res.ThrowTriggered, Is.False);
        }
        Assert.That(logic.Charge, Is.EqualTo(0f));
        Assert.That(logic.CurrentPhase, Is.EqualTo(SnowClearingMinigameLogic.Phase.Ready));
    }

    [Test]
    public void SwipingOutWithEmptyCircle_DoesNotTriggerThrow()
    {
        Step(Center, true, true, 0.002f);
        var result = Step(Center + new Vector2(150f, 0f), false, true, 0.02f);

        Assert.That(result.ThrowTriggered, Is.False);
    }

    [Test]
    public void FastExitWhileHoldingLmb_TriggersThrow_AndFiveFullThrowsClearPile()
    {
        float clearedTotal = 0f;
        Vector2[] dirs =
        {
            new Vector2(1f, 0f),
            new Vector2(-1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(0f, -1f),
            new Vector2(0.707f, 0.707f)
        };

        for (int i = 0; i < 5; i++)
        {
            HoldInsideFor(1.5f);
            Step(Center + dirs[i] * 60f, false, true, 0.02f);
            var result = Step(Center + dirs[i] * 120f, false, true, 0.02f);

            Assert.That(result.ThrowTriggered, Is.True, $"Throw #{i + 1} should trigger immediately on exit");
            Assert.That(result.ThrowCharge, Is.EqualTo(1f).Within(0.001f));
            clearedTotal += result.ThrowPileProgress;

            // Отпускаем ЛКМ и ждём окончания postThrowCooldown
            Step(Center, false, false, 0.15f);
        }

        Assert.That(clearedTotal, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void FastExitWithPartialCharge_ClearsProportionallyLess()
    {
        HoldInsideFor(0.75f); // 50%
        Step(Center + new Vector2(60f, 0f), false, true, 0.02f);
        var result = Step(Center + new Vector2(120f, 0f), false, true, 0.02f);

        Assert.That(result.ThrowTriggered, Is.True);
        Assert.That(result.ThrowPileProgress, Is.EqualTo(0.1f).Within(0.01f));
    }

    [Test]
    public void SlowExitWhileHoldingLmb_DoesNotTriggerThrow_AndDrains()
    {
        HoldInsideFor(1.5f);

        // Медленно выводим курсор за пределы круга (~250 px/s < 700 px/s)
        for (int i = 1; i <= 22; i++)
        {
            var res = Step(Center + new Vector2(i * 5f, 0f), false, true, 0.02f);
            Assert.That(res.ThrowTriggered, Is.False);
        }

        Assert.That(logic.CurrentPhase, Is.EqualTo(SnowClearingMinigameLogic.Phase.Draining));
        Assert.That(logic.Charge, Is.LessThan(1f));
    }

    [Test]
    public void FastMovementAfterReleasingLmb_DoesNotTriggerThrow()
    {
        HoldInsideFor(1.5f);
        Step(Center, false, false, 0.02f);
        var result = Step(Center + new Vector2(180f, 0f), false, false, 0.02f);

        Assert.That(result.ThrowTriggered, Is.False);
    }

    [Test]
    public void FastMovementAfterSlowExitWhileStillHolding_DoesNotTriggerThrow()
    {
        HoldInsideFor(1.5f);

        for (int i = 1; i <= 22; i++)
        {
            Step(Center + new Vector2(i * 5f, 0f), false, true, 0.02f);
        }

        var fastOutside = Step(Center + new Vector2(260f, 0f), false, true, 0.02f);
        Assert.That(fastOutside.ThrowTriggered, Is.False);
    }

    [Test]
    public void StillInsideCircle_FastMovementDoesNotThrowUntilExit()
    {
        HoldInsideFor(1.5f);
        var insideFast = Step(Center + new Vector2(85f, 0f), false, true, 0.02f);

        Assert.That(insideFast.ThrowTriggered, Is.False);
        Assert.That(logic.CurrentPhase, Is.EqualTo(SnowClearingMinigameLogic.Phase.Charging));

        var exitFast = Step(Center + new Vector2(125f, 0f), false, true, 0.02f);
        Assert.That(exitFast.ThrowTriggered, Is.True);
    }
}
#endif
