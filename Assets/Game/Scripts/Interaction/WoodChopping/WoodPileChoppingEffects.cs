using UnityEngine;

/// <summary>
/// Звуковые и будущие визуальные эффекты рубки на поленнице.
/// Владеет временными процедурными клипами и освобождает их в Dispose().
/// </summary>
internal sealed class WoodPileChoppingEffects
{
    private const string LogDropSfxPath = "WAV/Fireside/log_drop_01.wav";

    private AudioManager audioManager;
    private AudioClip chopClip;
    private AudioClip missClip;

    public WoodPileChoppingEffects()
    {
        audioManager = AudioManager.EnsureInstance();
    }

    public void PlayHit(Vector3 worldPosition, bool exact)
    {
        chopClip ??= CreateCue("WoodChop_Cozy", 0.24f, true);
        float pitch = exact
            ? Random.Range(0.99f, 1.05f)
            : Random.Range(0.95f, 1.02f);
        PlayWorldSfx(chopClip, worldPosition, 0.72f, pitch);
    }

    public void PlayMiss(Vector3 worldPosition)
    {
        missClip ??= CreateCue("WoodChop_Swish", 0.18f, false);
        PlayWorldSfx(missClip, worldPosition, 0.38f, Random.Range(0.92f, 1.02f));
    }

    public void PlayLogCollected(Vector3 worldPosition)
    {
        AudioClip logDrop = AudioLibrary.FindSfx(LogDropSfxPath);
        PlayWorldSfx(logDrop, worldPosition, 0.35f, 0.96f);
    }

    public void Dispose()
    {
        if (chopClip != null)
        {
            Object.Destroy(chopClip);
            chopClip = null;
        }

        if (missClip != null)
        {
            Object.Destroy(missClip);
            missClip = null;
        }
    }

    private void PlayWorldSfx(AudioClip clip, Vector3 worldPosition, float volume, float pitch)
    {
        if (clip == null)
        {
            return;
        }

        if (audioManager == null)
        {
            audioManager = AudioManager.EnsureInstance();
        }

        if (audioManager == null)
        {
            return;
        }

        audioManager.PlaySfx(clip, worldPosition, volume, 1f, pitch, false, 1.2f, 10f);
    }

    private static AudioClip CreateCue(string clipName, float seconds, bool impact)
    {
        const int sampleRate = 22050;
        int sampleCount = Mathf.CeilToInt(sampleRate * seconds);
        float[] samples = new float[sampleCount];
        System.Random random = new System.Random(clipName.GetHashCode());

        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleRate;
            float envelope = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / seconds));
            float noise = (float)(random.NextDouble() * 2.0 - 1.0);
            float tone = Mathf.Sin(2f * Mathf.PI * (impact ? 155f : 500f) * t);
            float body = impact ? tone * Mathf.Exp(-12f * t) : 0f;
            float raw = noise * (impact ? 0.16f : 0.07f) + body * (impact ? 0.30f : 0.04f);
            samples[i] = Mathf.Clamp(raw * envelope, -0.8f, 0.8f);
        }

        AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        clip.hideFlags = HideFlags.HideAndDontSave;
        return clip;
    }
}
