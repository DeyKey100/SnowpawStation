#if UNITY_INCLUDE_TESTS
using NUnit.Framework;

public sealed class IntroTitleOverlayTests
{
    private const float Delay = 1.7f;
    private const float FadeIn = 2.5f;
    private const float Hold = 3.0f;
    private const float FadeOut = 2.5f;

    [Test]
    public void Evaluate_BeforeAndDuringDelay_IsInvisible()
    {
        var before = IntroTitleOverlay.Evaluate(0f, Delay, FadeIn, Hold, FadeOut);
        var atDelay = IntroTitleOverlay.Evaluate(Delay, Delay, FadeIn, Hold, FadeOut);

        Assert.That(before.Alpha, Is.EqualTo(0f));
        Assert.That(atDelay.Alpha, Is.EqualTo(0f));
        Assert.That(atDelay.Reveal, Is.EqualTo(0f));
    }

    [Test]
    public void Evaluate_FadeIn_GrowsSmoothlyWithBloomPeak()
    {
        var early = IntroTitleOverlay.Evaluate(Delay + FadeIn * 0.25f, Delay, FadeIn, Hold, FadeOut);
        var mid = IntroTitleOverlay.Evaluate(Delay + FadeIn * 0.5f, Delay, FadeIn, Hold, FadeOut);

        Assert.That(early.Alpha, Is.GreaterThan(0f).And.LessThan(0.15f));
        Assert.That(mid.Alpha, Is.GreaterThan(early.Alpha).And.LessThan(0.5f));
        Assert.That(mid.Reveal, Is.EqualTo(0.5f).Within(0.001f));
        Assert.That(mid.Bloom, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void Evaluate_Hold_IsFullyVisibleAndRevealed()
    {
        var hold = IntroTitleOverlay.Evaluate(Delay + FadeIn + 1.5f, Delay, FadeIn, Hold, FadeOut);

        Assert.That(hold.Alpha, Is.EqualTo(1f));
        Assert.That(hold.Reveal, Is.EqualTo(1f));
        Assert.That(hold.Bloom, Is.EqualTo(0f));
    }

    [Test]
    public void Evaluate_FadeOutAndAfter_ReturnsToZeroSmoothly()
    {
        var midOut = IntroTitleOverlay.Evaluate(Delay + FadeIn + Hold + FadeOut * 0.5f, Delay, FadeIn, Hold, FadeOut);
        var lateOut = IntroTitleOverlay.Evaluate(Delay + FadeIn + Hold + FadeOut * 0.75f, Delay, FadeIn, Hold, FadeOut);
        var after = IntroTitleOverlay.Evaluate(Delay + FadeIn + Hold + FadeOut + 0.1f, Delay, FadeIn, Hold, FadeOut);

        Assert.That(midOut.Alpha, Is.GreaterThan(0f).And.LessThan(0.5f));
        Assert.That(lateOut.Alpha, Is.GreaterThan(0f).And.LessThan(midOut.Alpha));
        Assert.That(midOut.Reveal, Is.EqualTo(1f));
        Assert.That(after.Alpha, Is.EqualTo(0f));
    }
}
#endif
