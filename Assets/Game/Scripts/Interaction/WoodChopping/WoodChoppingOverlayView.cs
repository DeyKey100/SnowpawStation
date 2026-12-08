using UnityEngine;

/// <summary>
/// Рендерер интерфейса мини-игры колки дров поверх игрового кадра (OnGUI).
/// Не содержит игровой логики и не читает ввод: рисует только переданное состояние.
/// </summary>
public sealed class WoodChoppingOverlayView
{
    private static readonly Color SweetSpotColor = new Color(0.32f, 0.75f, 0.42f, 0.55f);

    public void Draw(WoodChoppingMinigameLogic logic, WoodChoppingGameplaySettings settings)
    {
        if (logic == null || settings == null || logic.CurrentPhase == WoodChoppingMinigameLogic.Phase.Finished)
        {
            return;
        }

        int previousDepth = GUI.depth;
        GUI.depth = -50;
        try
        {
            float scale = UiTheme.Scale;
            float barWidth = Mathf.Min(Screen.width - 32f, 460f * scale);
            float barHeight = 30f * scale;
            Rect panel = new Rect(
                (Screen.width - barWidth - 28f) * 0.5f,
                Screen.height * 0.5f - 56f * scale,
                barWidth + 28f,
                128f * scale);

            UiTheme.Frame(panel, UiTheme.Night, UiTheme.Frost);
            GUI.Label(
                new Rect(panel.x + 14f, panel.y + 10f, panel.width - 28f, 24f * scale),
                "КОЛКА ДРОВ",
                UiTheme.Label(18f, UiTheme.Cream, FontStyle.Bold, TextAnchor.MiddleCenter));

            Rect bar = new Rect(panel.x + 14f, panel.y + 42f * scale, barWidth, barHeight);
            UiTheme.Bar(bar, logic.Marker, UiTheme.Ember);

            float sweetMin = settings.SweetSpotMinNormalized;
            float sweetMax = settings.SweetSpotMaxNormalized;
            Rect sweetSpot = new Rect(
                bar.x + bar.width * sweetMin,
                bar.y,
                bar.width * Mathf.Max(0f, sweetMax - sweetMin),
                barHeight);
            UiTheme.Fill(sweetSpot, SweetSpotColor);

            Rect knob = new Rect(
                bar.x + bar.width * logic.Marker - 4f * scale,
                bar.y - 5f * scale,
                8f * scale,
                barHeight + 10f * scale);
            UiTheme.Fill(knob, UiTheme.Cream);

            GUI.Label(
                new Rect(panel.x + 14f, panel.y + 78f * scale, barWidth, 24f * scale),
                "ЛКМ или ПРОБЕЛ — замах   Q / ESC — выйти",
                UiTheme.Label(15f, UiTheme.Muted, alignment: TextAnchor.MiddleCenter));

            if (logic.FeedbackTimer > 0f && !string.IsNullOrEmpty(logic.FeedbackText))
            {
                GUI.Label(
                    new Rect(panel.x + 14f, panel.y + 101f * scale, barWidth, 22f * scale),
                    logic.FeedbackText,
                    UiTheme.Label(
                        16f,
                        logic.Succeeded ? UiTheme.Ember : UiTheme.Ice,
                        FontStyle.Bold,
                        TextAnchor.MiddleCenter));
            }
        }
        finally
        {
            GUI.depth = previousDepth;
        }
    }
}
