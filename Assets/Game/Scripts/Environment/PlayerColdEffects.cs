using UnityEngine;

/// <summary>Плавная визуальная и звуковая индикация низкого тепла станции.</summary>
[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public sealed class PlayerColdEffects : MonoBehaviour
{
    private const float FadeSeconds = 1.5f;
    private const float MaxWindVolume = 0.18f;

    private float effect;
    private AudioSource wind;
    private AudioClip windClip;

    private void Update()
    {
        StationHeatSystem heat = StationHeatSystem.Active;
        bool cold = heat != null && heat.IsCold;
        effect = Mathf.MoveTowards(effect, cold ? 1f : 0f, Time.deltaTime / FadeSeconds);

        if (effect > 0f && wind == null)
        {
            windClip = CreateWindClip();
            wind = gameObject.AddComponent<AudioSource>();
            wind.playOnAwake = false;
            wind.loop = true;
            wind.clip = windClip;
        }

        if (wind == null)
        {
            return;
        }

        AudioManager audio = AudioManager.Instance;
        float sfxVolume = audio != null ? audio.SfxVolume : 1f;
        wind.volume = PauseMenu.IsPaused || SceneLoadingScreen.IsLoading
            ? 0f
            : MaxWindVolume * sfxVolume * effect;
        if (wind.volume > 0f && !wind.isPlaying)
        {
            wind.Play();
        }
        else if (effect <= 0f && wind.isPlaying)
        {
            wind.Stop();
        }
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || effect <= 0f ||
            SceneLoadingScreen.IsLoading || MainMenuBook.IsOpenAnywhere)
        {
            return;
        }

        // Заливка остаётся и в паузе: игра на паузе всё ещё холодная. Рисуем последней,
        // чтобы скрим паузы не перекрывал её.
        Color previousColor = GUI.color;
        GUI.color = new Color(0.35f, 0.58f, 0.88f, 0.16f * effect);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);

        // Надпись под панелью паузы не нужна: там она только мешает.
        if (!PauseMenu.IsPaused)
        {
            GUI.color = new Color(1f, 1f, 1f, effect);
            float scale = Mathf.Clamp(Screen.height / 720f, 0.8f, 1.5f);
            Rect notice = new Rect(0f, Screen.height * 0.75f, Screen.width, 32f * scale);
            GUI.Label(notice, "Мало тепла. Подбросьте полено в печь.",
                UiTheme.Label(19f * scale, UiTheme.Ice, FontStyle.Bold, TextAnchor.MiddleCenter));
        }

        GUI.color = previousColor;
    }

    private static AudioClip CreateWindClip()
    {
        const int sampleRate = 22050;
        float[] samples = new float[sampleRate * 4];
        for (int i = 0; i < samples.Length; i++)
        {
            // Круговая выборка шума даёт порывы без щелчка на стыке цикла.
            float angle = 2f * Mathf.PI * i / samples.Length;
            float x = Mathf.Cos(angle);
            float y = Mathf.Sin(angle);
            float gust = Mathf.PerlinNoise(5f + x, 5f + y);
            float rustle = Mathf.PerlinNoise(300f + 150f * x, 300f + 150f * y);
            samples[i] = (rustle * 2f - 1f) * gust;
        }

        AudioClip clip = AudioClip.Create("ColdWind", samples.Length, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void OnDisable()
    {
        effect = 0f;
        if (wind != null)
        {
            wind.Stop();
        }
    }

    private void OnDestroy()
    {
        if (wind != null)
        {
            Destroy(wind);
        }

        if (windClip != null)
        {
            Destroy(windClip);
        }
    }
}
