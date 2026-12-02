using UnityEngine;

/// <summary>
/// Рендерер интерфейса мини-игры уборки снега поверх игрового кадра (OnGUI).
/// Не содержит игровой логики: рисует только переданное состояние.
/// </summary>
public sealed class SnowClearingOverlayView
{
    private const int TextureSize = 128;
    private const float DiscRadiusNormalized = 0.96f;
    private const float RingOutlineInnerNormalized = 0.83f;
    private const float RingInnerNormalized = 0.86f;
    private const float RingOuterNormalized = 0.95f;
    private const float RingOutlineOuterNormalized = 0.99f;
    private const float MaxFillDiameterRatio = RingOutlineInnerNormalized / DiscRadiusNormalized;
    private const float FullChargeThreshold = 0.995f;

    private Texture2D discTexture;
    private Texture2D ringTexture;
    private Texture2D ringOutlineTexture;
    private float throwFlash;

    public void TriggerThrowFeedback()
    {
        throwFlash = 1f;
    }

    public void Reset()
    {
        throwFlash = 0f;
    }

    public void Tick(float deltaTime)
    {
        if (throwFlash > 0f)
        {
            throwFlash = Mathf.Max(0f, throwFlash - deltaTime * 5f);
        }
    }

    public void Draw(
        SnowClearingMinigameLogic logic,
        SnowClearingGameplaySettings settings,
        float pileRemainingFraction)
    {
        if (logic == null || settings == null)
        {
            return;
        }

        EnsureTextures();

        float screenMin = Mathf.Min(Screen.width, Screen.height);
        float radius = settings.GetCircleRadiusPx(screenMin);
        float diameter = radius * 2f;
        Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        int previousDepth = GUI.depth;
        GUI.depth = -50;
        try
        {
            DrawCircle(center, diameter, logic, settings);
            DrawPileProgress(center, radius, pileRemainingFraction);
            DrawHints(center, radius, logic, settings);
        }
        finally
        {
            GUI.depth = previousDepth;
        }
    }

    public void Dispose()
    {
        DestroyTexture(ref discTexture);
        DestroyTexture(ref ringTexture);
        DestroyTexture(ref ringOutlineTexture);
    }

    private void DrawCircle(
        Vector2 center,
        float diameter,
        SnowClearingMinigameLogic logic,
        SnowClearingGameplaySettings settings)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        float pulse = throwFlash > 0f ? 1f + throwFlash * 0.08f : 1f;
        float ringSize = diameter * pulse;
        Rect outerRect = CenteredRect(center, ringSize);

        // Полупрозрачная подложка, чтобы сугроб в центре оставался хорошо виден.
        Color backdropColor = logic.IsCursorInsideCircle
            ? new Color(0.07f, 0.11f, 0.18f, 0.50f)
            : new Color(0.05f, 0.07f, 0.12f, 0.38f);
        DrawTinted(outerRect, discTexture, backdropColor);

        float charge = Mathf.Clamp01(logic.Charge);
        if (charge > 0.002f)
        {
            float maxFillDiameter = diameter * MaxFillDiameterRatio;
            float fillDiameter = Mathf.Min(maxFillDiameter, Mathf.Max(4f, maxFillDiameter * charge));
            Rect fillRect = CenteredRect(center, fillDiameter);
            Color fillColor = EvaluateChargeColor(charge, settings.minChargeToThrow);
            DrawTinted(fillRect, discTexture, fillColor);
        }

        // Обводка и ободок кольца.
        DrawTinted(outerRect, ringOutlineTexture, UiTheme.Outline);

        Color ringColor;
        if (throwFlash > 0.15f)
        {
            ringColor = UiTheme.Ember;
        }
        else if (logic.CurrentPhase == SnowClearingMinigameLogic.Phase.Charging)
        {
            ringColor = charge >= FullChargeThreshold ? UiTheme.Ember : UiTheme.Cream;
        }
        else if (logic.IsCursorInsideCircle)
        {
            ringColor = UiTheme.Ice;
        }
        else
        {
            ringColor = UiTheme.Frost;
        }

        DrawTinted(outerRect, ringTexture, ringColor);
    }

    private static void DrawPileProgress(Vector2 center, float radius, float pileRemainingFraction)
    {
        float scale = UiTheme.Scale;
        float barWidth = Mathf.Clamp(radius * 2.2f, 150f * scale, Screen.width - 40f);
        float barHeight = 16f * scale;
        float barY = Mathf.Max(18f, center.y - radius - 34f * scale);
        Rect barRect = new Rect(center.x - barWidth * 0.5f, barY, barWidth, barHeight);

        UiTheme.Bar(barRect, Mathf.Clamp01(pileRemainingFraction), UiTheme.Ice);

        string labelText = $"СУГРОБ: {Mathf.CeilToInt(Mathf.Clamp01(pileRemainingFraction) * 100f)}%";
        GUIStyle labelStyle = UiTheme.Label(14f, UiTheme.Text, FontStyle.Bold, TextAnchor.LowerCenter);
        Rect labelRect = new Rect(barRect.x - 20f, barRect.y - 24f * scale, barWidth + 40f, 22f * scale);
        DrawOutlinedLabel(labelRect, labelText, labelStyle, UiTheme.Outline);
    }

    private static void DrawHints(
        Vector2 center,
        float radius,
        SnowClearingMinigameLogic logic,
        SnowClearingGameplaySettings settings)
    {
        float scale = UiTheme.Scale;
        float width = Mathf.Min(Screen.width - 32f, 520f * scale);
        float topY = Mathf.Min(Screen.height - 64f * scale, center.y + radius + 16f * scale);

        string primaryHint = ResolvePrimaryHint(logic, settings);
        Color hintColor = ResolvePrimaryHintColor(logic, settings);
        GUIStyle mainStyle = UiTheme.Label(17f, hintColor, FontStyle.Bold, TextAnchor.UpperCenter);
        DrawOutlinedLabel(new Rect(center.x - width * 0.5f, topY, width, 28f * scale), primaryHint, mainStyle, UiTheme.Outline);

        GUIStyle cancelStyle = UiTheme.Label(14f, UiTheme.Muted, alignment: TextAnchor.UpperCenter);
        DrawOutlinedLabel(new Rect(center.x - width * 0.5f, topY + 26f * scale, width, 22f * scale),
            "Esc или Q — отойти от сугроба", cancelStyle, UiTheme.Outline);
    }

    private static void DrawOutlinedLabel(Rect rect, string text, GUIStyle style, Color outlineColor)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text))
        {
            return;
        }

        float d = Mathf.Max(1f, Mathf.Round(UiTheme.Scale));
        Color textColor = style.normal.textColor;
        style.normal.textColor = outlineColor;

        for (int ox = -1; ox <= 1; ox++)
        {
            for (int oy = -1; oy <= 1; oy++)
            {
                if (ox == 0 && oy == 0)
                {
                    continue;
                }

                GUI.Label(new Rect(rect.x + ox * d, rect.y + oy * d, rect.width, rect.height), text, style);
            }
        }

        style.normal.textColor = textColor;
        GUI.Label(rect, text, style);
    }

    private static string ResolvePrimaryHint(SnowClearingMinigameLogic logic, SnowClearingGameplaySettings settings)
    {
        if (logic.CurrentPhase != SnowClearingMinigameLogic.Phase.Charging || logic.Charge < settings.minChargeToThrow)
            return "Зажмите и держите ЛКМ внутри круга";
        else
            return "Удерживайте ЛКМ. Резко выведите за круг для броска";
    } 

    private static Color ResolvePrimaryHintColor(SnowClearingMinigameLogic logic, SnowClearingGameplaySettings settings)
    {
        if (logic.CurrentPhase != SnowClearingMinigameLogic.Phase.Charging || logic.Charge < settings.minChargeToThrow)
            return UiTheme.Text;
        else
            return UiTheme.Cream;
    }

    private static Color EvaluateChargeColor(float charge, float minCharge)
    {
        if (charge >= FullChargeThreshold)
        {
            return new Color(UiTheme.Ember.r, UiTheme.Ember.g, UiTheme.Ember.b, 0.85f);
        }

        if (charge < minCharge)
        {
            return new Color(UiTheme.Frost.r, UiTheme.Frost.g, UiTheme.Frost.b, 0.55f);
        }

        float t = Mathf.InverseLerp(minCharge, 1f, charge);
        Color blended = Color.Lerp(UiTheme.Ice, UiTheme.Cream, t);
        blended.a = Mathf.Lerp(0.58f, 0.82f, t);
        return blended;
    }

    private static Rect CenteredRect(Vector2 center, float size)
    {
        return new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size);
    }

    private static void DrawTinted(Rect rect, Texture2D texture, Color color)
    {
        Color prev = GUI.color;
        GUI.color = new Color(color.r, color.g, color.b, color.a * prev.a);
        GUI.DrawTexture(rect, texture);
        GUI.color = prev;
    }

    private void EnsureTextures()
    {
        if (discTexture != null && ringTexture != null && ringOutlineTexture != null)
        {
            return;
        }

        discTexture = BuildAnnulusTexture("SnowMinigameDisc", TextureSize, 0f, DiscRadiusNormalized);
        ringTexture = BuildAnnulusTexture("SnowMinigameRing", TextureSize, RingInnerNormalized, RingOuterNormalized);
        ringOutlineTexture = BuildAnnulusTexture("SnowMinigameRingOutline", TextureSize, RingOutlineInnerNormalized, RingOutlineOuterNormalized);
    }

    private static Texture2D BuildAnnulusTexture(string name, int size, float innerNormalized, float outerNormalized)
    {
        Texture2D tex = CreatePixelTexture(name, size);
        Color32[] pixels = new Color32[size * size];
        float center = (size - 1) * 0.5f;
        float half = size * 0.5f;
        float innerSq = innerNormalized > 0f ? (half * innerNormalized) * (half * innerNormalized) : -1f;
        float outerSq = (half * outerNormalized) * (half * outerNormalized);
        Color32 white = new Color32(255, 255, 255, 255);
        Color32 clear = new Color32(0, 0, 0, 0);

        for (int y = 0; y < size; y++)
        {
            float dy = y - center;
            int row = y * size;
            for (int x = 0; x < size; x++)
            {
                float dx = x - center;
                float distSq = dx * dx + dy * dy;
                pixels[row + x] = distSq >= innerSq && distSq <= outerSq ? white : clear;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }

    private static Texture2D CreatePixelTexture(string name, int size)
    {
        return new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = name,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
    }

    private static void DestroyTexture(ref Texture2D tex)
    {
        if (tex != null)
        {
            Object.Destroy(tex);
            tex = null;
        }
    }
}
