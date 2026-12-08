using UnityEngine;

/// <summary>
/// Стилизованная светлая заглавная надпись «Snowpaw Station» для вступительного
/// пролёта камеры: мягкое затемнение за буквами, ледяное свечение, плавное
/// высвечивание и пиксельная зимняя звезда с расходящимися линиями.
/// Вызывать только из OnGUI.
/// </summary>
public sealed class IntroTitleOverlay
{
    public readonly struct Sample
    {
        public readonly float Alpha;
        public readonly float Reveal;
        public readonly float Bloom;
        public readonly float Shimmer;

        public Sample(float alpha, float reveal, float bloom, float shimmer)
        {
            Alpha = alpha;
            Reveal = reveal;
            Bloom = bloom;
            Shimmer = shimmer;
        }
    }

    private static readonly Color BackdropColor = new Color(0.03f, 0.05f, 0.10f, 1f);
    private static readonly Color AuraColor = new Color(0.70f, 0.89f, 1.0f, 1f);
    private static readonly Color ShadowColor = new Color(0.02f, 0.03f, 0.07f, 1f);
    private static readonly Color GlowColor = new Color(0.72f, 0.90f, 1.0f, 1f);
    private static readonly Color CoreCool = new Color(0.88f, 0.95f, 1.0f, 1f);
    private static readonly Color CoreWarm = new Color(1.0f, 0.99f, 0.97f, 1f);

    // Пиксельная зимняя звезда 13x13: перекликается с пиксельной графикой HUD и дневника.
    private static readonly string[] StarShape =
    {
        "......x......",
        "......x......",
        "..x...x...x..",
        "...x.xxx.x...",
        "....xxxxx....",
        "..xxxxxxxxx..",
        "xxxxxxxxxxxxx",
        "..xxxxxxxxx..",
        "....xxxxx....",
        "...x.xxx.x...",
        "..x...x...x..",
        "......x......",
        "......x......",
    };

    private Texture2D backdropTexture;
    private Texture2D auraTexture;
    private Texture2D ruleFadeRightTexture;
    private Texture2D ruleFadeLeftTexture;
    private Texture2D starTexture;

    /// <summary>Вычисляет фазу высвечивания надписи по времени от начала пролёта.</summary>
    public static Sample Evaluate(float elapsed, float delay, float fadeIn, float hold, float fadeOut)
    {
        float t = elapsed - Mathf.Max(0f, delay);
        if (t <= 0f)
        {
            return default;
        }

        float inTime = Mathf.Max(0f, fadeIn);
        float holdTime = Mathf.Max(0f, hold);
        float outTime = Mathf.Max(0f, fadeOut);

        if (t < inTime && inTime > 1e-4f)
        {
            float u = Mathf.Clamp01(t / inTime);
            float smooth = SmootherStep(u);
            float alpha = Mathf.Pow(smooth, 1.35f);
            float sin = Mathf.Sin(u * Mathf.PI);
            float bloom = sin * sin;
            return new Sample(alpha, smooth, bloom, 0.5f);
        }

        float afterIn = t - inTime;
        if (afterIn < holdTime)
        {
            float shimmer = 0.5f + 0.5f * Mathf.Sin(afterIn * 1.8f);
            return new Sample(1f, 1f, 0f, shimmer);
        }

        float afterHold = afterIn - holdTime;
        if (outTime > 1e-4f && afterHold < outTime)
        {
            float u = Mathf.Clamp01(afterHold / outTime);
            float smooth = SmootherStep(1f - u);
            float alpha = Mathf.Pow(smooth, 1.35f);
            float shimmer = 0.5f + 0.5f * Mathf.Sin((holdTime + afterHold) * 1.8f);
            return new Sample(alpha, 1f, 0f, shimmer);
        }

        return default;
    }

    private static float SmootherStep(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * t * (t * (t * 6f - 15f) + 10f);
    }

    public void Draw(string title, Sample sample, float envelope, float verticalOffsetNormalized = 0.28f)
    {
        if (string.IsNullOrEmpty(title) || Event.current.type != EventType.Repaint)
        {
            return;
        }

        float alpha = Mathf.Clamp01(sample.Alpha * envelope);
        if (alpha <= 0.001f)
        {
            return;
        }

        EnsureTextures();

        float s = UiTheme.Scale;
        float fontSize = 44f * s;
        GUIStyle style = UiTheme.Label(fontSize, CoreWarm, FontStyle.Bold, TextAnchor.MiddleCenter, false, false);
        Vector2 size = style.CalcSize(new GUIContent(title));

        // На узких экранах пропорционально ужимаем кегль, чтобы название всегда влезло целиком.
        float maxTextWidth = Screen.width * 0.84f;
        if (size.x > maxTextWidth && size.x > 1f)
        {
            float fit = maxTextWidth / size.x;
            style.fontSize = Mathf.Max(18, Mathf.RoundToInt(fontSize * fit));
            size = style.CalcSize(new GUIContent(title));
        }

        float centerX = Screen.width * 0.5f;
        float driftY = (1f - sample.Reveal) * 10f * s;
        float centerY = Mathf.Round(Screen.height * Mathf.Clamp(verticalOffsetNormalized, 0.16f, 0.72f) + driftY);

        Rect textRect = new Rect(
            Mathf.Round(centerX - size.x * 0.5f - 16f * s),
            Mathf.Round(centerY - size.y * 0.5f),
            Mathf.Round(size.x + 32f * s),
            Mathf.Round(size.y));

        Color prevColor = GUI.color;

        // 1. Мягкая тёмная подложка без жёстких границ: держит контраст над снегом и небом.
        float backdropW = Mathf.Max(size.x * 1.65f, 440f * s);
        float backdropH = size.y * 3.1f;
        Rect backdropRect = new Rect(
            centerX - backdropW * 0.5f,
            centerY - backdropH * 0.44f,
            backdropW,
            backdropH);
        float backdropFade = alpha * alpha;
        DrawTinted(backdropTexture, backdropRect, BackdropColor, 0.40f * backdropFade);

        // 2. Мягкое ледяное гало позади надписи — усиливается в момент высвечивания.
        float auraW = size.x * (1.28f + 0.12f * sample.Bloom);
        float auraH = size.y * (1.75f + 0.25f * sample.Bloom);
        Rect auraRect = new Rect(centerX - auraW * 0.5f, centerY - auraH * 0.5f, auraW, auraH);
        float auraAlpha = (0.13f + 0.15f * sample.Bloom + 0.05f * sample.Shimmer) * alpha;
        DrawTinted(auraTexture, auraRect, AuraColor, auraAlpha);

        // 3. Чёткая тень: отделяет светлые глифы от светлого снега и неба.
        float shadowAlpha = 0.72f * backdropFade;
        DrawLabel(Offset(textRect, 0f, 2f * s), title, style, ShadowColor, shadowAlpha);
        DrawLabel(Offset(textRect, 1.5f * s, 2.5f * s), title, style, ShadowColor, shadowAlpha * 0.75f);

        // 4. Ореол свечения по периметру букв.
        float glowAlpha = (0.18f + 0.18f * sample.Bloom + 0.06f * sample.Shimmer) * alpha;
        float glowOffset = Mathf.Max(1f, Mathf.Round(1.5f * s));
        DrawLabel(Offset(textRect, -glowOffset, 0f), title, style, GlowColor, glowAlpha);
        DrawLabel(Offset(textRect, glowOffset, 0f), title, style, GlowColor, glowAlpha);
        DrawLabel(Offset(textRect, 0f, -glowOffset), title, style, GlowColor, glowAlpha);
        DrawLabel(Offset(textRect, 0f, glowOffset), title, style, GlowColor, glowAlpha);

        // 5. Основная светлая надпись: тёплый снежно-белый с лёгким холодным переливом.
        Color mainColor = Color.Lerp(CoreCool, CoreWarm, 0.55f + 0.45f * sample.Shimmer + 0.25f * sample.Bloom);
        DrawLabel(textRect, title, style, mainColor, alpha);

        // 6. Стилизованный разделитель: пиксельная зимняя звезда и расходящиеся морозные линии.
        DrawOrnament(centerX, textRect.yMax + 8f * s, size.x, s, sample, alpha);

        GUI.color = prevColor;
    }

    private void DrawOrnament(float centerX, float y, float textWidth, float s, Sample sample, float alpha)
    {
        float cell = Mathf.Max(1f, Mathf.Round(s * 1.4f));
        float starSize = StarShape.Length * cell;
        float starY = Mathf.Round(y);
        float lineY = Mathf.Round(starY + starSize * 0.5f - cell * 0.5f);
        float lineThickness = Mathf.Max(2f, Mathf.Round(cell));

        // Мягкое свечение под звездой.
        float starGlowSize = starSize * 2.6f;
        DrawTinted(
            auraTexture,
            new Rect(centerX - starGlowSize * 0.5f, starY + starSize * 0.5f - starGlowSize * 0.5f, starGlowSize, starGlowSize),
            AuraColor,
            (0.22f + 0.18f * sample.Bloom) * alpha);

        // Тень и светлое ядро зимней звезды.
        Rect starRect = new Rect(Mathf.Round(centerX - starSize * 0.5f), starY, starSize, starSize);
        DrawTinted(starTexture, Offset(starRect, 0f, cell), ShadowColor, 0.65f * alpha);
        DrawTinted(starTexture, starRect, Color.Lerp(GlowColor, CoreWarm, 0.75f), 0.95f * alpha);

        float lineHalfMax = Mathf.Clamp(textWidth * 0.52f, 110f * s, Screen.width * 0.34f);
        float lineLength = lineHalfMax * Mathf.Clamp01(sample.Reveal);
        if (lineLength <= 2f)
        {
            return;
        }

        float innerGap = starSize * 0.5f + 10f * s;
        float lineAlpha = (0.72f + 0.18f * sample.Bloom) * alpha;
        Color lineColor = Color.Lerp(GlowColor, CoreWarm, 0.45f + 0.35f * sample.Shimmer);

        Rect rightLine = new Rect(Mathf.Round(centerX + innerGap), lineY, Mathf.Round(lineLength), lineThickness);
        Rect leftLine = new Rect(Mathf.Round(centerX - innerGap - lineLength), lineY, Mathf.Round(lineLength), lineThickness);

        // Тонкая тень под линиями + светлые затухающие штрихи.
        DrawTinted(ruleFadeRightTexture, Offset(rightLine, 0f, Mathf.Max(1f, cell * 0.75f)), ShadowColor, 0.45f * alpha);
        DrawTinted(ruleFadeLeftTexture, Offset(leftLine, 0f, Mathf.Max(1f, cell * 0.75f)), ShadowColor, 0.45f * alpha);
        DrawTinted(ruleFadeRightTexture, rightLine, lineColor, lineAlpha);
        DrawTinted(ruleFadeLeftTexture, leftLine, lineColor, lineAlpha);
    }

    public void Dispose()
    {
        DestroyTexture(ref backdropTexture);
        DestroyTexture(ref auraTexture);
        DestroyTexture(ref ruleFadeRightTexture);
        DestroyTexture(ref ruleFadeLeftTexture);
        DestroyTexture(ref starTexture);
    }

    private void EnsureTextures()
    {
        if (backdropTexture == null)
        {
            backdropTexture = BuildRadialTexture(96, 48, 2f);
        }

        if (auraTexture == null)
        {
            auraTexture = BuildRadialTexture(96, 32, 3f);
        }

        if (ruleFadeRightTexture == null)
        {
            ruleFadeRightTexture = BuildRuleFadeTexture(64, rightFadeOut: true);
        }

        if (ruleFadeLeftTexture == null)
        {
            ruleFadeLeftTexture = BuildRuleFadeTexture(64, rightFadeOut: false);
        }

        if (starTexture == null)
        {
            starTexture = BuildStarTexture();
        }
    }

    private static Texture2D BuildRadialTexture(int width, int height, float power)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };

        Color[] pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            float ny = ((y + 0.5f) / height) * 2f - 1f;
            for (int x = 0; x < width; x++)
            {
                float nx = ((x + 0.5f) / width) * 2f - 1f;
                float r2 = nx * nx + ny * ny;
                float a = r2 < 1f ? Mathf.Pow(1f - r2, power) : 0f;
                pixels[y * width + x] = new Color(1f, 1f, 1f, a);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static Texture2D BuildRuleFadeTexture(int width, bool rightFadeOut)
    {
        Texture2D tex = new Texture2D(width, 1, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };

        Color[] pixels = new Color[width];
        for (int x = 0; x < width; x++)
        {
            float u = (x + 0.5f) / width;
            float dist = rightFadeOut ? u : 1f - u;
            float a = Mathf.Pow(Mathf.Clamp01(1f - dist), 1.6f);
            pixels[x] = new Color(1f, 1f, 1f, a);
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static Texture2D BuildStarTexture()
    {
        int size = StarShape.Length;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };

        Color[] pixels = new Color[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            string row = StarShape[size - 1 - y];
            for (int x = 0; x < size; x++)
            {
                if (row[x] != 'x')
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                float d = Mathf.Max(Mathf.Abs(x - half), Mathf.Abs(y - half)) / half;
                float alpha = Mathf.Lerp(1f, 0.72f, d);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static void DrawTinted(Texture2D texture, Rect rect, Color color, float alpha)
    {
        if (texture == null || alpha <= 0.001f)
        {
            return;
        }

        GUI.color = new Color(color.r, color.g, color.b, color.a * alpha);
        GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill);
    }

    private static void DrawLabel(Rect rect, string text, GUIStyle style, Color color, float alpha)
    {
        if (alpha <= 0.001f)
        {
            return;
        }

        GUI.color = new Color(color.r, color.g, color.b, color.a * alpha);
        GUI.Label(rect, text, style);
    }

    private static Rect Offset(Rect rect, float dx, float dy)
    {
        return new Rect(rect.x + dx, rect.y + dy, rect.width, rect.height);
    }

    private static void DestroyTexture(ref Texture2D texture)
    {
        if (texture != null)
        {
            if (Application.isPlaying)
            {
                Object.Destroy(texture);
            }
            else
            {
                Object.DestroyImmediate(texture);
            }

            texture = null;
        }
    }
}
