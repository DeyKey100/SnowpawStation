using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Процедурная пиксель-арт графика для дневника Рыжикова: разворот книги с твёрдой обложкой,
/// текстура старой бумаги, закладки-вкладки, клейкая лента, канцелярские кнопки, иней и
/// чернильные наброски в духе PS1/OpenJournal.
/// Вызывать только из OnGUI.
/// </summary>
internal static class NotebookArt
{
    public const int BookTexWidth = 410;
    public const int BookTexHeight = 272; // 0..259 — книга, 260..271 — выступающий хвост закладки-ленты.
    public const int BookCoverHeightTex = 260;

    public const float BookWidth = 820f;
    public const float BookHeight = 520f;
    public const float BookTextureDrawHeight = 544f;

    // Координаты полей страниц в логических пикселях внутри книги 820x520 (масштаб 2x от texels).
    public static readonly Rect LeftPageArea = new Rect(48f, 34f, 336f, 444f);
    public static readonly Rect RightPageArea = new Rect(436f, 34f, 336f, 444f);

    // Палитра дневника (согласована с journal_left.png, journal_right.png и MainMenuBook).
    public static readonly Color BackdropScrim = new Color(0.035f, 0.045f, 0.075f, 0.78f);
    public static readonly Color BookShadow = new Color(0.02f, 0.02f, 0.03f, 0.56f);

    public static readonly Color InkDark = new Color(0.145f, 0.192f, 0.176f, 1f);
    public static readonly Color InkMain = new Color(0.231f, 0.290f, 0.271f, 1f);
    public static readonly Color InkMuted = new Color(0.45f, 0.43f, 0.37f, 1f);
    public static readonly Color AccentRust = new Color(0.659f, 0.251f, 0.180f, 1f);
    public static readonly Color PostalSlate = new Color(0.25f, 0.38f, 0.43f, 1f);
    public static readonly Color PineGreen = new Color(0.23f, 0.36f, 0.29f, 1f);

    public static readonly Color PaperCream = new Color(0.894f, 0.847f, 0.737f, 1f);
    public static readonly Color PaperFrame = new Color(0.76f, 0.70f, 0.57f, 1f);
    public static readonly Color PaperRule = new Color(0.80f, 0.75f, 0.63f, 1f);

    public static readonly Color NoteBorder = new Color(0.71f, 0.64f, 0.50f, 1f);
    public static readonly Color NoteShadow = new Color(0.16f, 0.12f, 0.08f, 0.22f);
    public static readonly Color[] NoteTints =
    {
        new Color(0.949f, 0.902f, 0.714f, 1f), // Тёплая жёлтая записка
        new Color(0.949f, 0.925f, 0.855f, 1f), // Светлый кремовый листок
        new Color(0.894f, 0.906f, 0.820f, 1f), // Бледно-шалфейная заметка
    };

    public static readonly Color[] LetterPaperTints =
    {
        new Color(0.957f, 0.929f, 0.851f, 1f), // Письмо №1: плотная открытка
        new Color(0.945f, 0.914f, 0.827f, 1f), // Письмо №2: почтовый лист
        new Color(0.882f, 0.898f, 0.894f, 1f), // Письмо №3: сухой серый конверт/лист
    };

    public static readonly Color FrostFill = new Color(0.76f, 0.88f, 0.94f, 0.92f);
    public static readonly Color FrostBorder = new Color(0.43f, 0.62f, 0.72f, 1f);
    public static readonly Color FrostInk = new Color(0.18f, 0.36f, 0.47f, 1f);

    private static readonly Color32 OutlineDark = new Color32(18, 13, 11, 255);
    private static readonly Color32 CoverDark = new Color32(43, 33, 28, 255);
    private static readonly Color32 CoverLight = new Color32(56, 43, 36, 255);
    private static readonly Color32 CoverStitch = new Color32(107, 84, 66, 255);
    private static readonly Color32 BrassBase = new Color32(138, 104, 56, 255);
    private static readonly Color32 BrassHi = new Color32(196, 158, 94, 255);
    private static readonly Color32 BrassShade = new Color32(82, 59, 29, 255);
    private static readonly Color32 RibbonBase = new Color32(154, 50, 36, 255);
    private static readonly Color32 RibbonDark = new Color32(110, 32, 22, 255);
    private static readonly Color32 RibbonHi = new Color32(192, 74, 56, 255);

    private static Texture2D bookSpreadTex;
    private static Texture2D lampGlowTex;
    private static Texture2D tapeTex;
    private static Texture2D pinTex;
    private static Texture2D frostTex;

    private static Texture2D iconStove;
    private static Texture2D iconPencil;
    private static Texture2D iconEnvelope;
    private static Texture2D iconPine;

    private static Texture2D sketchMitten;
    private static Texture2D sketchCassette;
    private static Texture2D sketchEnvelope;
    private static Texture2D sketchPostmark;
    private static Texture2D sketchSnowpass;

    private static readonly List<Texture2D> AllTextures = new List<Texture2D>(16);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        for (int i = 0; i < AllTextures.Count; i++)
        {
            if (AllTextures[i] != null)
            {
                Object.Destroy(AllTextures[i]);
            }
        }

        AllTextures.Clear();
        bookSpreadTex = null;
        lampGlowTex = null;
        tapeTex = null;
        pinTex = null;
        frostTex = null;
        iconStove = null;
        iconPencil = null;
        iconEnvelope = null;
        iconPine = null;
        sketchMitten = null;
        sketchCassette = null;
        sketchEnvelope = null;
        sketchPostmark = null;
        sketchSnowpass = null;
    }

    public static Texture2D BookSpreadTexture
    {
        get
        {
            if (bookSpreadTex == null) bookSpreadTex = BuildBookSpreadTexture();
            return bookSpreadTex;
        }
    }

    public static Texture2D LampGlowTexture
    {
        get
        {
            if (lampGlowTex == null) lampGlowTex = BuildLampGlowTexture();
            return lampGlowTex;
        }
    }

    public static Texture2D TapeTexture
    {
        get
        {
            if (tapeTex == null) tapeTex = BuildTapeTexture();
            return tapeTex;
        }
    }

    public static Texture2D PinTexture
    {
        get
        {
            if (pinTex == null) pinTex = BuildPinTexture();
            return pinTex;
        }
    }

    public static Texture2D FrostTexture
    {
        get
        {
            if (frostTex == null) frostTex = BuildFrostTexture();
            return frostTex;
        }
    }

    public static Texture2D IconStove => iconStove != null ? iconStove : (iconStove = BuildGridTexture(IconStoveGrid));
    public static Texture2D IconPencil => iconPencil != null ? iconPencil : (iconPencil = BuildGridTexture(IconPencilGrid));
    public static Texture2D IconEnvelope => iconEnvelope != null ? iconEnvelope : (iconEnvelope = BuildGridTexture(IconEnvelopeGrid));
    public static Texture2D IconPine => iconPine != null ? iconPine : (iconPine = BuildGridTexture(IconPineGrid));

    public static Texture2D SketchMitten => sketchMitten != null ? sketchMitten : (sketchMitten = BuildGridTexture(SketchMittenGrid));
    public static Texture2D SketchCassette => sketchCassette != null ? sketchCassette : (sketchCassette = BuildGridTexture(SketchCassetteGrid));
    public static Texture2D SketchEnvelope => sketchEnvelope != null ? sketchEnvelope : (sketchEnvelope = BuildGridTexture(SketchEnvelopeGrid));
    public static Texture2D SketchPostmark => sketchPostmark != null ? sketchPostmark : (sketchPostmark = BuildGridTexture(SketchPostmarkGrid));
    public static Texture2D SketchSnowpass => sketchSnowpass != null ? sketchSnowpass : (sketchSnowpass = BuildSnowpassTexture());

    // ================= РИСОВАНИЕ В OnGUI =================

    public static void DrawTexture(Rect rect, Texture2D texture, float alpha = 1f)
    {
        if (texture == null || Event.current.type != EventType.Repaint || alpha <= 0.001f)
        {
            return;
        }

        Color prev = GUI.color;
        GUI.color = new Color(prev.r, prev.g, prev.b, prev.a * alpha);
        GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill);
        GUI.color = prev;
    }

    public static void DrawDashedRect(Rect rect, Color color, float dash = 6f, float gap = 4f, float thickness = 2f)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        float step = dash + gap;
        for (float x = rect.x; x < rect.xMax; x += step)
        {
            float w = Mathf.Min(dash, rect.xMax - x);
            UiTheme.Fill(new Rect(x, rect.y, w, thickness), color);
            UiTheme.Fill(new Rect(x, rect.yMax - thickness, w, thickness), color);
        }

        for (float y = rect.y; y < rect.yMax; y += step)
        {
            float h = Mathf.Min(dash, rect.yMax - y);
            UiTheme.Fill(new Rect(rect.x, y, thickness, h), color);
            UiTheme.Fill(new Rect(rect.xMax - thickness, y, thickness, h), color);
        }
    }

    public static void DrawOutlineRect(Rect rect, Color border, float thickness = 2f)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        UiTheme.Fill(new Rect(rect.x, rect.y, rect.width, thickness), border);
        UiTheme.Fill(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), border);
        UiTheme.Fill(new Rect(rect.x, rect.y, thickness, rect.height), border);
        UiTheme.Fill(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), border);
    }

    public static void DrawInkDivider(Rect rect, Color color, bool withDiamond = true)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        float y = Mathf.Round(rect.center.y);
        UiTheme.Fill(new Rect(rect.x, y, rect.width, 2f), color);
        if (withDiamond && rect.width >= 32f)
        {
            float cx = Mathf.Round(rect.center.x);
            UiTheme.Fill(new Rect(cx - 3f, y - 1f, 6f, 4f), color);
            UiTheme.Fill(new Rect(cx - 1f, y - 3f, 2f, 8f), color);
        }
    }

    public static void DrawBookmarkTab(Rect rect, string text, Color clothColor, Texture2D icon,
        bool active, bool hovered, bool hasBadge, GUIStyle style, float contentOffsetLeft = 8f)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        Color fill = active
            ? new Color(0.92f, 0.87f, 0.75f, 1f)
            : hovered
                ? new Color(0.87f, 0.82f, 0.69f, 1f)
                : new Color(0.76f, 0.71f, 0.59f, 1f);

        Color border = active ? new Color(0.24f, 0.18f, 0.14f, 1f) : new Color(0.32f, 0.27f, 0.22f, 1f);
        float clothW = 10f;

        // Тень под выступающей вкладкой.
        UiTheme.Fill(new Rect(rect.x + 2f, rect.y + 3f, rect.width, rect.height), new Color(0.03f, 0.03f, 0.04f, 0.35f));

        // Тёмная рамка и бумага ярлыка.
        UiTheme.Fill(rect, border);
        Rect inner = new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f);
        UiTheme.Fill(inner, fill);

        // Верхний светлый кант и нижняя тень на картонке.
        UiTheme.Fill(new Rect(inner.x, inner.y, inner.width - clothW, 2f), new Color(1f, 1f, 1f, active ? 0.35f : 0.16f));
        UiTheme.Fill(new Rect(inner.x, inner.yMax - 2f, inner.width - clothW, 2f), new Color(0f, 0f, 0f, 0.12f));

        // Цветная тканевая полоска на правом корешке закладки.
        Rect clothRect = new Rect(inner.xMax - clothW, inner.y, clothW, inner.height);
        UiTheme.Fill(clothRect, clothColor);
        UiTheme.Fill(new Rect(clothRect.x, clothRect.y, 2f, clothRect.height), new Color(0f, 0f, 0f, 0.25f));

        float xCursor = inner.x + contentOffsetLeft;
        if (icon != null)
        {
            float iconSize = 14f;
            DrawTexture(new Rect(xCursor, Mathf.Round(inner.center.y - iconSize * 0.5f), iconSize, iconSize),
                icon, active || hovered ? 0.95f : 0.72f);
            xCursor += iconSize + 6f;
        }

        if (hasBadge)
        {
            UiTheme.Fill(new Rect(clothRect.x - 10f, Mathf.Round(inner.center.y - 3f), 6f, 6f), AccentRust);
        }

        Rect labelRect = new Rect(xCursor, inner.y, clothRect.x - xCursor - 4f, inner.height);
        GUI.Label(labelRect, text, style);
    }

    public static void DrawTapedNoteCard(Rect rect, int variantIndex, bool usePin)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        Color tint = NoteTints[Mathf.Abs(variantIndex) % NoteTints.Length];
        UiTheme.Fill(new Rect(rect.x + 3f, rect.y + 3f, rect.width, rect.height), NoteShadow);
        UiTheme.Fill(rect, NoteBorder);
        Rect inner = new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f);
        UiTheme.Fill(inner, tint);
        // Лёгкий светлый срез сверху и тень загнутого нижнего правого уголка.
        UiTheme.Fill(new Rect(inner.x, inner.y, inner.width, 2f), new Color(1f, 1f, 1f, 0.35f));
        UiTheme.Fill(new Rect(inner.xMax - 10f, inner.yMax - 4f, 10f, 4f), new Color(0.55f, 0.48f, 0.36f, 0.25f));
        UiTheme.Fill(new Rect(inner.xMax - 6f, inner.yMax - 8f, 6f, 4f), new Color(0.55f, 0.48f, 0.36f, 0.20f));

        if (usePin)
        {
            DrawTexture(new Rect(Mathf.Round(rect.center.x - 7f), rect.y - 5f, 14f, 14f), PinTexture);
        }
        else
        {
            DrawTexture(new Rect(Mathf.Round(rect.center.x - 26f), rect.y - 5f, 52f, 12f), TapeTexture, 0.92f);
        }
    }

    public static void DrawPhotoCorners(Rect rect, Color cornerColor)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        const int leg = 12;
        const int step = 2;

        for (int i = 0; i < leg; i += step)
        {
            int w = leg - i;
            // Верхний левый
            UiTheme.Fill(new Rect(rect.x - 2f, rect.y - 2f + i, w, step), cornerColor);
            // Верхний правый
            UiTheme.Fill(new Rect(rect.xMax + 2f - w, rect.y - 2f + i, w, step), cornerColor);
            // Нижний левый
            UiTheme.Fill(new Rect(rect.x - 2f, rect.yMax + 2f - i - step, w, step), cornerColor);
            // Нижний правый
            UiTheme.Fill(new Rect(rect.xMax + 2f - w, rect.yMax + 2f - i - step, w, step), cornerColor);
        }
    }

    public static void DrawFrostPatch(Rect rect)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        UiTheme.Fill(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), new Color(0.32f, 0.46f, 0.54f, 0.20f));
        DrawTexture(rect, FrostTexture, 0.96f);
        DrawOutlineRect(rect, new Color(0.56f, 0.74f, 0.84f, 0.85f), 2f);
    }

    public static void DrawDotOrnament(Rect rect, Color color)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        float cx = Mathf.Round(rect.center.x);
        float cy = Mathf.Round(rect.center.y);
        UiTheme.Fill(new Rect(cx - 10f, cy - 1f, 2f, 2f), color);
        UiTheme.Fill(new Rect(cx - 1f, cy - 1f, 2f, 2f), color);
        UiTheme.Fill(new Rect(cx + 8f, cy - 1f, 2f, 2f), color);
    }

    // ================= ПРОЦЕДУРНЫЕ ТЕКСТУРЫ =================

    private static Texture2D RegisterTexture(Texture2D tex)
    {
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.hideFlags = HideFlags.HideAndDontSave;
        AllTextures.Add(tex);
        return tex;
    }

    private static void SetTopDown(Color32[] pixels, int w, int h, int x, int y, Color32 color)
    {
        if (x < 0 || x >= w || y < 0 || y >= h) return;
        pixels[(h - 1 - y) * w + x] = color;
    }

    private static void FillTopDown(Color32[] pixels, int w, int h, int x0, int y0, int bw, int bh, Color32 color)
    {
        for (int y = y0; y < y0 + bh; y++)
        {
            for (int x = x0; x < x0 + bw; x++)
            {
                SetTopDown(pixels, w, h, x, y, color);
            }
        }
    }

    private static Texture2D BuildBookSpreadTexture()
    {
        const int w = BookTexWidth;
        const int h = BookTexHeight;
        const int ch = BookCoverHeightTex;

        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[w * h];

        // 1. Твёрдая обложка и поношенная кожа с прострочкой.
        for (int y = 0; y < ch; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int cx = Mathf.Min(x, w - 1 - x);
                int cy = Mathf.Min(y, ch - 1 - y);
                if (cx + cy < 2)
                {
                    continue; // Срезанные углы обложки.
                }

                bool outer = x == 0 || x == w - 1 || y == 0 || y == ch - 1 || cx + cy == 2;
                if (outer)
                {
                    SetTopDown(pixels, w, h, x, y, OutlineDark);
                    continue;
                }

                uint hash = Hash2D(x, y);
                Color32 baseCol = ((hash & 3u) == 0u) ? CoverLight : CoverDark;
                if (y == 1 || x == 1) baseCol = CoverLight;
                if (y == ch - 2 || x == w - 2) baseCol = new Color32(28, 21, 18, 255);

                // Прострочка вдоль краёв обложки.
                bool onStitchRing =
                    ((x == 3 || x == w - 4) && y >= 4 && y <= ch - 5 && ((y % 4) < 2)) ||
                    ((y == 3 || y == ch - 4) && x >= 4 && x <= w - 5 && ((x % 4) < 2));
                if (onStitchRing)
                {
                    baseCol = CoverStitch;
                }

                SetTopDown(pixels, w, h, x, y, baseCol);
            }
        }

        // 2. Латунные уголки на 4 внешних углах обложки.
        DrawBrassCorner(pixels, w, h, 1, 1, 1, 1);
        DrawBrassCorner(pixels, w, h, w - 2, 1, -1, 1);
        DrawBrassCorner(pixels, w, h, 1, ch - 2, 1, -1);
        DrawBrassCorner(pixels, w, h, w - 2, ch - 2, -1, -1);

        // 3. Обрез блока страниц (слева, справа, снизу, сверху) с чередованием слоёв.
        Color32 edgeDark = new Color32(158, 144, 117, 255);
        Color32 edgeMid = new Color32(184, 170, 140, 255);
        Color32 edgeLight = new Color32(210, 197, 168, 255);

        FillTopDown(pixels, w, h, 6, 7, w - 12, ch - 13, edgeDark);
        for (int s = 0; s < 5; s++)
        {
            Color32 stepCol = (s % 2 == 0) ? edgeMid : edgeLight;
            int inset = 7 + s;
            FillTopDown(pixels, w, h, inset, 7 + s / 2, w - inset * 2, ch - 14 - s, stepCol);
        }

        // 4. Левая и правая кремовые страницы (в texels: 12..201 и 209..398, y: 9..246).
        DrawPageSurface(pixels, w, h, 12, 9, 190, 238, true);
        DrawPageSurface(pixels, w, h, 208, 9, 190, 238, false);

        // 5. Тень и глубина переплёта по центру (x = 197..212).
        Color32[] spinePalette =
        {
            new Color32(218, 206, 178, 255),
            new Color32(204, 190, 160, 255),
            new Color32(182, 168, 138, 255),
            new Color32(152, 138, 112, 255),
            new Color32(120, 106, 84, 255),
            new Color32(94, 82, 65, 255),
            new Color32(120, 106, 84, 255),
            new Color32(158, 144, 117, 255),
            new Color32(188, 174, 144, 255),
            new Color32(210, 198, 170, 255),
        };
        int spineStart = 200;
        for (int y = 9; y <= 246; y++)
        {
            for (int i = 0; i < spinePalette.Length; i++)
            {
                SetTopDown(pixels, w, h, spineStart + i, y, spinePalette[i]);
            }
        }

        // Нитки переплёта в 3 точках вдоль сгиба.
        int[] stitchYs = { 48, 128, 208 };
        Color32 threadCol = new Color32(236, 226, 200, 255);
        Color32 holeCol = new Color32(84, 71, 56, 255);
        for (int i = 0; i < stitchYs.Length; i++)
        {
            int sy = stitchYs[i];
            SetTopDown(pixels, w, h, 202, sy, holeCol);
            SetTopDown(pixels, w, h, 207, sy, holeCol);
            FillTopDown(pixels, w, h, 203, sy, 4, 2, threadCol);
            SetTopDown(pixels, w, h, 202, sy + 1, holeCol);
            SetTopDown(pixels, w, h, 207, sy + 1, holeCol);
        }

        // 6. Бордовая закладка-ляссе, выходящая из-под корешка снизу.
        int rx = 202;
        for (int y = 247; y < h - 1; y++)
        {
            for (int dx = 0; dx < 6; dx++)
            {
                if (y >= h - 4 && (dx == 2 || dx == 3))
                {
                    if (y >= h - 3) continue; // Ласточкин хвост внизу ленты.
                }

                Color32 rc = dx == 0 ? RibbonHi : (dx == 5 ? RibbonDark : RibbonBase);
                SetTopDown(pixels, w, h, rx + dx, y, rc);
            }
        }
        // Тонкая тёмная обводка выступающей части ленты ниже обложки.
        for (int y = ch; y < h - 1; y++)
        {
            SetTopDown(pixels, w, h, rx - 1, y, OutlineDark);
            SetTopDown(pixels, w, h, rx + 6, y, OutlineDark);
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return RegisterTexture(tex);
    }

    private static void DrawBrassCorner(Color32[] pixels, int w, int h, int startX, int startY, int dirX, int dirY)
    {
        const int size = 10;
        for (int dy = 0; dy < size; dy++)
        {
            for (int dx = 0; dx < size; dx++)
            {
                if (dx + dy > size + 1) continue;
                if (dx <= 1 && dy <= 1) continue; // Срезанный край обложки.
                int x = startX + dx * dirX;
                int y = startY + dy * dirY;
                bool edge = dx == 0 || dy == 0 || dx + dy == size + 1;
                Color32 col = edge ? BrassShade : ((dx == 2 || dy == 2) ? BrassHi : BrassBase);
                if (dx == 3 && dy == 3) col = BrassShade; // Заклёпка
                SetTopDown(pixels, w, h, x, y, col);
            }
        }
    }

    private static void DrawPageSurface(Color32[] pixels, int w, int h, int px, int py, int pw, int ph, bool isLeft)
    {
        Color32 paperBase = new Color32(228, 216, 188, 255);
        Color32 paperWarm = new Color32(236, 225, 199, 255);
        Color32 paperSpeck = new Color32(218, 204, 175, 255);
        Color32 paperEdge = new Color32(204, 191, 162, 255);
        Color32 frameCol = new Color32(198, 184, 155, 255);
        Color32 lineCol = new Color32(210, 197, 168, 255);
        Color32 marginCol = new Color32(196, 150, 134, 255);

        for (int y = 0; y < ph; y++)
        {
            for (int x = 0; x < pw; x++)
            {
                int gx = px + x;
                int gy = py + y;

                // Тёмная окантовка края листа.
                if (x == 0 || x == pw - 1 || y == 0 || y == ph - 1)
                {
                    SetTopDown(pixels, w, h, gx, gy, paperEdge);
                    continue;
                }

                uint hash = Hash2D(gx, gy);
                Color32 col = paperBase;
                if ((hash & 15u) == 0u) col = paperSpeck;
                else if ((hash & 31u) == 1u) col = paperWarm;

                // Внешнее затемнение к краю листа (как на journal_left.png).
                if (x <= 2 || x >= pw - 3 || y >= ph - 3)
                {
                    col = Color32.Lerp(col, paperEdge, 0.45f);
                }

                // Внутренняя рамка листа.
                bool inFrameX = x >= 6 && x <= pw - 7;
                bool inFrameY = y >= 6 && y <= ph - 7;
                if (((x == 6 || x == pw - 7) && inFrameY) || ((y == 6 || y == ph - 7) && inFrameX))
                {
                    col = frameCol;
                }

                // Тетрадная линейка (каждые 12 texels = 24 логических px).
                if (x >= 10 && x <= pw - 11 && y >= 24 && y <= ph - 14 && (y % 12) == 0)
                {
                    col = lineCol;
                }

                // Вертикальное поле (как в старых блокнотах).
                int marginX = isLeft ? 18 : pw - 19;
                if (x == marginX && y >= 8 && y <= ph - 9)
                {
                    col = Color32.Lerp(col, marginCol, 0.45f);
                }

                SetTopDown(pixels, w, h, gx, gy, col);
            }
        }
    }

    private static Texture2D BuildLampGlowTexture()
    {
        const int w = 128;
        const int h = 96;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[w * h];

        int[,] bayer =
        {
            { 0, 8, 2, 10 },
            { 12, 4, 14, 6 },
            { 3, 11, 1, 9 },
            { 15, 7, 13, 5 },
        };

        for (int y = 0; y < h; y++)
        {
            float ny = (y + 0.5f) / h * 2f - 1f;
            for (int x = 0; x < w; x++)
            {
                float nx = (x + 0.5f) / w * 2f - 1f;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);
                float falloff = Mathf.Clamp01(1f - dist);
                falloff = falloff * falloff;

                float threshold = (bayer[y & 3, x & 3] + 0.5f) / 16f;
                float quant = Mathf.Floor(falloff * 6f + threshold) / 6f;
                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(quant) * 38f);
                SetTopDown(pixels, w, h, x, y, new Color32(246, 184, 102, a));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return RegisterTexture(tex);
    }

    private static Texture2D BuildTapeTexture()
    {
        const int w = 26;
        const int h = 7;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[w * h];

        Color32 body = new Color32(218, 198, 144, 198);
        Color32 hi = new Color32(236, 220, 172, 212);
        Color32 edge = new Color32(174, 152, 104, 210);

        for (int y = 0; y < h; y++)
        {
            // Зубчатый отрыв малярного скотча по краям.
            int leftEdge = (y % 2 == 0) ? 0 : 1;
            int rightEdge = (y % 2 == 0) ? w - 1 : w - 2;
            for (int x = leftEdge; x <= rightEdge; x++)
            {
                Color32 col = (y == 0) ? hi : (y == h - 1 || x == leftEdge || x == rightEdge ? edge : body);
                SetTopDown(pixels, w, h, x, y, col);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return RegisterTexture(tex);
    }

    private static Texture2D BuildPinTexture()
    {
        const int w = 9;
        const int h = 9;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[w * h];

        string[] grid =
        {
            "..ddddd..",
            ".drrRrrd.",
            "drrRWrrrd",
            "drrrrrrrd",
            ".drrrrrd.",
            "..ddddd..",
            "...dmd...",
            "....m....",
            ".........",
        };

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                char c = grid[y][x];
                Color32 col = c switch
                {
                    'd' => new Color32(42, 22, 18, 255),
                    'r' => new Color32(168, 64, 46, 255),
                    'R' => new Color32(214, 108, 86, 255),
                    'W' => new Color32(246, 218, 196, 255),
                    'm' => new Color32(95, 90, 82, 230),
                    _ => new Color32(0, 0, 0, 0),
                };
                SetTopDown(pixels, w, h, x, y, col);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return RegisterTexture(tex);
    }

    private static Texture2D BuildFrostTexture()
    {
        const int w = 96;
        const int h = 28;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[w * h];

        Color32 iceBase = new Color32(204, 229, 242, 236);
        Color32 iceDeep = new Color32(158, 198, 218, 240);
        Color32 iceSpark = new Color32(242, 250, 255, 245);
        Color32 inkSmear = new Color32(88, 114, 126, 225);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                uint hash = Hash2D(x + 17, y + 31);
                Color32 col = iceBase;

                // Смазанные замёрзшие чернила под инеем (строчки текста).
                bool onSmearBand = (y >= 6 && y <= 9) || (y >= 17 && y <= 20);
                if (onSmearBand && x >= 6 && x <= w - 7 && ((hash % 5u) != 0u) && ((x + y) % 7 != 0))
                {
                    col = Color32.Lerp(iceDeep, inkSmear, 0.35f);
                }
                else if ((x + y) % 6 == 0 || (x - y + 64) % 9 == 0)
                {
                    col = iceDeep;
                }

                // Кристаллические снежные звёздочки / блики.
                if ((hash & 63u) == 0u || ((x % 19 == 4) && (y % 11 == 5)))
                {
                    col = iceSpark;
                }

                SetTopDown(pixels, w, h, x, y, col);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return RegisterTexture(tex);
    }

    private static Texture2D BuildSnowpassTexture()
    {
        const int w = 120;
        const int h = 48;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[w * h];

        Color32 ink = new Color32(59, 74, 69, 255);
        Color32 inkSoft = new Color32(59, 74, 69, 130);
        Color32 rust = new Color32(168, 64, 46, 255);
        Color32 snow = new Color32(240, 232, 212, 210);

        // Профили горных хребтов на перевале.
        for (int x = 0; x < w; x++)
        {
            int ridge1 = 22 - Mathf.RoundToInt(Mathf.Abs(((x + 8) % 44) - 22) * 0.72f);
            int ridge2 = 26 - Mathf.RoundToInt(Mathf.Abs(((x + 26) % 36) - 18) * 0.65f);
            int topY = Mathf.Min(ridge1, ridge2);

            SetTopDown(pixels, w, h, x, topY, ink);
            if (x > 2 && x < w - 3)
            {
                SetTopDown(pixels, w, h, x, topY + 1, inkSoft);
            }

            // Штриховка склонов с правой стороны пиков.
            for (int y = topY + 2; y < 31; y++)
            {
                if (((x + y) % 5 == 0) && (x % 44 > 20))
                {
                    SetTopDown(pixels, w, h, x, y, inkSoft);
                }
                else if (y < topY + 6 && ((x % 3) == 0))
                {
                    SetTopDown(pixels, w, h, x, y, snow);
                }
            }
        }

        // Линия горизонта / сугробы у станции.
        for (int x = 2; x < w - 2; x++)
        {
            int snowY = 35 + ((x / 12) % 2);
            SetTopDown(pixels, w, h, x, snowY, ink);
            if (x % 6 == 0) SetTopDown(pixels, w, h, x, 41, inkSoft);
        }

        // Силуэт сторожки/станции слева.
        FillTopDown(pixels, w, h, 18, 28, 16, 7, snow);
        for (int dx = 0; dx < 18; dx++)
        {
            int ry = 27 - Mathf.Min(dx, 17 - dx) / 3;
            SetTopDown(pixels, w, h, 17 + dx, ry, ink);
        }
        FillTopDown(pixels, w, h, 19, 28, 14, 1, ink);
        FillTopDown(pixels, w, h, 19, 28, 1, 7, ink);
        FillTopDown(pixels, w, h, 32, 28, 1, 7, ink);
        FillTopDown(pixels, w, h, 24, 30, 3, 3, rust); // Тёплое окно!
        // Труба и дымок.
        FillTopDown(pixels, w, h, 29, 21, 2, 4, ink);
        SetTopDown(pixels, w, h, 30, 18, inkSoft);
        SetTopDown(pixels, w, h, 31, 16, inkSoft);
        SetTopDown(pixels, w, h, 33, 14, inkSoft);

        // Высокая одинокая сосна справа.
        int pineX = 96;
        FillTopDown(pixels, w, h, pineX, 19, 2, 16, ink);
        for (int tier = 0; tier < 4; tier++)
        {
            int ty = 13 + tier * 4;
            int half = 3 + tier * 2;
            for (int dx = -half; dx <= half; dx++)
            {
                int dy = Mathf.Abs(dx) / 2;
                SetTopDown(pixels, w, h, pineX + dx, ty + dy, ink);
                if (dx % 2 == 0) SetTopDown(pixels, w, h, pineX + dx, ty + dy + 1, inkSoft);
            }
        }

        // Мелкие точки падающего снега.
        int[] sx = { 12, 44, 58, 74, 83, 108, 66 };
        int[] sy = { 10, 8, 14, 7, 15, 11, 20 };
        for (int i = 0; i < sx.Length; i++)
        {
            SetTopDown(pixels, w, h, sx[i], sy[i], inkSoft);
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return RegisterTexture(tex);
    }

    private static Texture2D BuildGridTexture(string[] grid)
    {
        int h = grid.Length;
        int w = grid[0].Length;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[w * h];

        Color32 inkMain = InkMain;
        Color32 inkDark = InkDark;
        Color32 inkMuted = InkMuted;
        Color32 rust = AccentRust;
        Color32 slate = PostalSlate;
        Color32 pine = PineGreen;
        Color32 paper = new Color32(236, 226, 200, 255);

        for (int y = 0; y < h; y++)
        {
            string row = grid[y];
            for (int x = 0; x < w && x < row.Length; x++)
            {
                Color32 col = row[x] switch
                {
                    '#' => inkMain,
                    'd' => inkDark,
                    'm' => inkMuted,
                    'r' => rust,
                    'b' => slate,
                    'g' => pine,
                    'w' => paper,
                    _ => new Color32(0, 0, 0, 0),
                };
                SetTopDown(pixels, w, h, x, y, col);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return RegisterTexture(tex);
    }

    private static uint Hash2D(int x, int y)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }

    // ================= ПИКСЕЛЬНЫЕ ИКОНКИ И НАБРОСКИ =================

    private static readonly string[] IconStoveGrid =
    {
        "......##......",
        "......##......",
        "...########...",
        "..##########..",
        "..##......##..",
        "..##..rr..##..",
        "..##.rrrr.##..",
        "..##.rrrr.##..",
        "..##..rr..##..",
        "..##########..",
        "..##..##..##..",
        "..##......##..",
        ".############.",
        "..##......##..",
    };

    private static readonly string[] IconPencilGrid =
    {
        "..........rr..",
        ".........rrrr.",
        "........##rr..",
        ".......##w#...",
        "......##w#....",
        ".....##w#.....",
        "....##w#......",
        "...##w#.......",
        "..##w#........",
        ".##w#.........",
        ".#d#..........",
        ".dd...........",
        ".d............",
        "..............",
    };

    private static readonly string[] IconEnvelopeGrid =
    {
        "..............",
        "..............",
        ".############.",
        ".#wwwwwwwwrr#.",
        ".##wwwwwwrr##.",
        ".#w##wwwwww##.",
        ".#www##ww##w#.",
        ".#wwwww##www#.",
        ".#wwwwwwwwww#.",
        ".#wwwwwwwwww#.",
        ".############.",
        "..............",
        "..............",
        "..............",
    };

    private static readonly string[] IconPineGrid =
    {
        "......##......",
        ".....####.....",
        "....######....",
        ".....####.....",
        "...########...",
        "..##########..",
        "....######....",
        "..##########..",
        ".############.",
        "......##......",
        "......##......",
        "......##......",
        "...########...",
        "..............",
    };

    // Варежка (по мотивам Assets/Art/RyzhikovBedroom/Textures/journal_left.png).
    private static readonly string[] SketchMittenGrid =
    {
        ".......######.............",
        ".....##wwwwww##...........",
        "....#wwwwwwwwww#..........",
        "...#www#wwww#www#.........",
        "...#www#wwww#www#.........",
        "...#www#wwww#www#.........",
        "...#www#wwww#www#...mmmm..",
        "...#www#wwww#www#.........",
        "...#www#wwww#www###.......",
        "...#wwwwwwwwwwwwwww##.....",
        "...#wwwwwwwwww###wwww#....",
        "...#wwwwwwwww#www#www#..m.",
        "...#wwwwwwww#wwww#www#.m..",
        "...#wwwwwwwwwwww#www#mm...",
        "...#wwwwwwwwwww#www#.m....",
        "....#wwwwwwwwww###........",
        "....#wwwwwwwwwww#.........",
        ".....###########..........",
        ".....#w#w#w#w#w#..........",
        ".....#w#w#w#w#w#..........",
        ".....###########..........",
    };

    // Кассета радио (по мотивам Assets/Art/RyzhikovBedroom/Textures/journal_right.png).
    private static readonly string[] SketchCassetteGrid =
    {
        "##############################",
        "#wwwwwwwwwwwwwwwwwwwwwwwwwwww#",
        "#w#wwwwwwwwwwwwwwwwwwwwwwww#w#",
        "#wwww######################ww#",
        "#www#wwwwwwwwwwwwwwwwwwwwww#w#",
        "#www#ww#####wwwwwwww#####ww#w#",
        "#www#ww#w#w#wwwwwwww#w#w#ww#w#",
        "#www#ww#w#w#wwwwwwww#w#w#ww#w#",
        "#www#ww#####wwwwwwww#####ww#w#",
        "#www#wwwwwwwwwwwwwwwwwwwwww#w#",
        "#wwww######################ww#",
        "#wwwwwww#wwwwwwwwwwwwww#wwwww#",
        "#wwwwww#wwwwwwwwwwwwwwww#wwww#",
        "#wwwww#ww#wwwwwwwwwwww#ww#www#",
        "##############################",
    };

    // Конверт без марки (по мотивам Assets/Art/RyzhikovBedroom/Textures/journal_right.png).
    private static readonly string[] SketchEnvelopeGrid =
    {
        "..........................",
        "......##################..",
        "..####wwwwwwwwwwwwwwwrrr#.",
        ".#wwww##wwwwwwwwwwww#rrr#.",
        ".#wwwwww##wwwwwwww##wrrr#.",
        ".#wwwwwwww##wwww##wwwwww#.",
        ".#wwwwwwwwww####wwwwwwww#.",
        ".#wwwwwww##wwwwww##wwwww#.",
        ".#wwwww##wwwwwwwwww##www#.",
        ".#www##wwwwwwwwwwwwww##w#.",
        ".#w##wwwwwwwwwwwwwwwwww##.",
        ".##################.......",
        "..........................",
    };

    // Почтовый штемпель с волнистыми линиями гашения.
    private static readonly string[] SketchPostmarkGrid =
    {
        "....mmmmmm...................",
        "..mm......mm.................",
        ".m..mmmmmm..m...mmm...mmm....",
        "m..m......m..m.m...m.m...m...",
        "m..m..mm..m..m...............",
        "m..m......m..m..mmm...mmm....",
        ".m..mmmmmm..m..m...m.m...m...",
        "..mm......mm.................",
        "....mmmmmm......mmm...mmm....",
    };
}
