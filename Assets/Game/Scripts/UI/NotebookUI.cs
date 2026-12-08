using System.Collections.Generic;
using StarterAssets;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Записная книжка Рыжикова: разворот дневника с вкладками «Смена», «Письма», «Наблюдения».
/// Самоподнимается при загрузке сцены — правок существующих сцен не требует.
/// </summary>
[DefaultExecutionOrder(-150)] // Закрывается до AdminPanel (-100), чтобы передать свободный курсор.
[DisallowMultipleComponent]
public sealed class NotebookUI : MonoBehaviour
{
    private const string LockId = "notebook_ui";
    private const float OpenAnimDuration = 0.18f;
    private const float PageAnimDuration = 0.12f;

    private static NotebookUI instance;
    private static int closedFrame = -1;

    private static readonly string[] TabNames = { "Смена", "Письма", "Наблюдения" };

    /// <summary>Дневник сейчас открыт на экране.</summary>
    public static bool IsOpen => instance != null && instance.open;

    // Кадр закрытия тоже блокируем: порядок Update у дневника и паузы не гарантирован.
    internal static bool BlocksPauseInput => (instance != null && instance.open) || closedFrame == Time.frameCount;

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        closedFrame = -1;
    }

    private bool open;
    private int tab;
    private int selectedLetter = 1;
    private int openedFrame = -1;
    private float openAnim;
    private float pageAnim;

    private Vector2 shiftLeftScroll;
    private Vector2 shiftRightScroll;
    private Vector2 lettersLeftScroll;
    private Vector2 lettersRightScroll;
    private Vector2 obsLeftScroll;

    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;
    private StarterAssetsInputs playerInputs;
    private bool previousInputCursorLock;
    private bool previousInputLook;

    private GUIStyle bookTitleStyle;
    private GUIStyle sectionStyle;
    private GUIStyle bodyStyle;
    private GUIStyle cardTitleStyle;
    private GUIStyle smallStyle;
    private GUIStyle mutedStyle;
    private GUIStyle frostNoticeStyle;
    private GUIStyle tabLabelStyle;
    private GUIStyle closeTabStyle;
    private GUIStyle pageNumberStyle;
    private GUIStyle footerStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        var go = new GameObject("NotebookUI");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<NotebookUI>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (open)
        {
            Close(false);
        }
    }

    /// <summary>Открыть дневник из мирового взаимодействия или чит-меню, не переключая его состояние.</summary>
    public static bool TryOpen()
    {
        if (instance == null || PauseMenu.IsPaused || AdminPanel.IsOpen || DialogueManager.IsActive ||
            SceneLoadingScreen.IsCoveringScreen || MainMenuUI.IsOpen || BedInteractable.IsSleeping)
        {
            return false;
        }

        if (instance.open)
        {
            return true;
        }

        if (InteractionLock.IsLocked || PlayerControlLock.IsLocked)
        {
            return false;
        }

        instance.Open();
        return true;
    }

    private void Open()
    {
        if (playerInputs == null)
        {
            playerInputs = FindFirstObjectByType<StarterAssetsInputs>();
        }

        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        if (playerInputs != null)
        {
            previousInputCursorLock = playerInputs.cursorLocked;
            previousInputLook = playerInputs.cursorInputForLook;
            playerInputs.cursorLocked = false;
            playerInputs.cursorInputForLook = false;
            ClearPlayerInput();
        }

        open = true;
        openedFrame = Time.frameCount;
        openAnim = 0f;
        pageAnim = 0f;
        selectedLetter = PickDefaultLetter();

        InteractionLock.Add(LockId);
        PlayerControlLock.Add(LockId);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Close(bool playSound)
    {
        if (!open)
        {
            return;
        }

        open = false;
        closedFrame = Time.frameCount;
        InteractionLock.Remove(LockId);
        PlayerControlLock.Remove(LockId);

        if (playerInputs != null)
        {
            playerInputs.cursorLocked = previousInputCursorLock;
            playerInputs.cursorInputForLook = previousInputLook;
            ClearPlayerInput();
        }

        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;

        if (playSound && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUiBack();
        }
    }

    private void ClearPlayerInput()
    {
        playerInputs.LookInput(Vector2.zero);
        playerInputs.MoveInput(Vector2.zero);
        playerInputs.JumpInput(false);
        playerInputs.SprintInput(false);
    }

    private static int PickDefaultLetter()
    {
        for (int n = GameState.LetterCount; n >= 1; n--)
        {
            if (GameState.HasLetter(n))
            {
                return n;
            }
        }

        return 1;
    }

    private void OnDisable() => Close(false);

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        Close(false);
        if (instance == this)
        {
            instance = null;
        }
    }

    private void Update()
    {
        if (!open)
        {
            return;
        }

        openAnim = Mathf.MoveTowards(openAnim, 1f, Time.unscaledDeltaTime / OpenAnimDuration);
        pageAnim = Mathf.MoveTowards(pageAnim, 1f, Time.unscaledDeltaTime / PageAnimDuration);

        if (PauseMenu.IsPaused || AdminPanel.IsOpen || DialogueManager.IsActive ||
            SceneLoadingScreen.IsCoveringScreen || MainMenuUI.IsOpen || BedInteractable.IsSleeping ||
            !PlayerControlLock.IsHeldBy(LockId))
        {
            Close(false);
            return;
        }

        if (IsEscapePressed())
        {
            Close(true);
            return;
        }

        if (IsBackquotePressed())
        {
            // Закрываемся без перехвата клавиши, чтобы AdminPanel (-100) открылся поверх чистого экрана.
            Close(false);
            return;
        }

        if (Time.frameCount > openedFrame && IsInteractPressed() && InputPriority.TryConsume())
        {
            Close(true);
            return;
        }

        HandleKeyboardNavigation();
    }

    private void HandleKeyboardNavigation()
    {
        int nextTab = tab;
        if (WasDigitPressed(1)) nextTab = 0;
        else if (WasDigitPressed(2)) nextTab = 1;
        else if (WasDigitPressed(3)) nextTab = 2;

        if (nextTab != tab)
        {
            SwitchTab(nextTab);
            return;
        }

        if (tab == 1)
        {
            if (WasArrowPressed(-1))
            {
                SelectLetter(Mathf.Max(1, selectedLetter - 1));
            }
            else if (WasArrowPressed(1))
            {
                SelectLetter(Mathf.Min(GameState.LetterCount, selectedLetter + 1));
            }
        }
    }

    private void SwitchTab(int nextTab)
    {
        if (nextTab == tab)
        {
            return;
        }

        tab = nextTab;
        pageAnim = 0f;
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUiClick();
        }
    }

    private void SelectLetter(int letterNumber)
    {
        if (letterNumber == selectedLetter)
        {
            return;
        }

        selectedLetter = letterNumber;
        lettersRightScroll = Vector2.zero;
        pageAnim = 0f;
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUiSelect();
        }
    }

    private void OnGUI()
    {
        if (!open || SceneLoadingScreen.IsCoveringScreen || MainMenuUI.IsOpen ||
            PauseMenu.IsPaused || AdminPanel.IsOpen || DialogueManager.IsActive)
        {
            return;
        }

        EnsureStyles();

        int previousDepth = GUI.depth;
        Color previousColor = GUI.color;
        Matrix4x4 previousMatrix = GUI.matrix;
        GUI.depth = -20;

        try
        {
            float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(openAnim), 3f);

            // Тёмная подложка + мягкий свет настольной лампы за разворотом.
            UiTheme.Fill(new Rect(0f, 0f, Screen.width, Screen.height),
                new Color(NotebookArt.BackdropScrim.r, NotebookArt.BackdropScrim.g,
                    NotebookArt.BackdropScrim.b, NotebookArt.BackdropScrim.a * eased));

            const float tabReserve = 190f;
            const float footerReserve = 48f;
            float totalLogicalW = NotebookArt.BookWidth + tabReserve;
            float totalLogicalH = NotebookArt.BookHeight + footerReserve;

            float uiScale = Mathf.Clamp(
                Mathf.Min((Screen.width - 36f) / totalLogicalW, (Screen.height - 40f) / totalLogicalH),
                0.65f, 1.55f);

            float originX = Mathf.Round((Screen.width - totalLogicalW * uiScale) * 0.5f);
            float originY = Mathf.Round((Screen.height - totalLogicalH * uiScale) * 0.5f + (1f - eased) * 16f * uiScale);

            GUI.matrix = Matrix4x4.TRS(new Vector3(originX, originY, 0f), Quaternion.identity,
                new Vector3(uiScale, uiScale, 1f));
            GUI.color = new Color(1f, 1f, 1f, eased);

            DrawBookComposite();
        }
        finally
        {
            GUI.matrix = previousMatrix;
            GUI.color = previousColor;
            GUI.depth = previousDepth;
        }
    }

    private void DrawBookComposite()
    {
        // Тёплый дизеринговый ореол настольной лампы за книгой.
        NotebookArt.DrawTexture(new Rect(-70f, -60f, NotebookArt.BookWidth + 140f, NotebookArt.BookHeight + 120f),
            NotebookArt.LampGlowTexture);

        // Мягкая тень под книгой.
        UiTheme.Fill(new Rect(10f, 12f, NotebookArt.BookWidth, NotebookArt.BookHeight), NotebookArt.BookShadow);

        // Выступающие закладки-ярлыки справа (рисуются до обложки, чтобы корешок обложки перекрывал край).
        DrawBookmarkTabs();

        // Сама книга (обложка + страницы + переплёт + свисающая закладка-ляссе).
        NotebookArt.DrawTexture(new Rect(0f, 0f, NotebookArt.BookWidth, NotebookArt.BookTextureDrawHeight),
            NotebookArt.BookSpreadTexture);

        // Содержимое левой и правой страниц.
        float pageFade = Mathf.SmoothStep(0.35f, 1f, Mathf.Clamp01(pageAnim));
        Color prev = GUI.color;
        GUI.color = new Color(prev.r, prev.g, prev.b, prev.a * pageFade);

        DrawLeftPageChrome();
        switch (tab)
        {
            case 0:
                DrawShiftTabPages();
                break;
            case 1:
                DrawLettersTabPages();
                break;
            default:
                DrawObservationsTabPages();
                break;
        }

        DrawPageNumbers();
        GUI.color = prev;

        // Подсказка клавиш под книгой (ниже хвоста закладки-ляссе).
        const string footer = "Esc / E — закрыть  ·  1 / 2 / 3 — вкладки";
        GUI.Label(new Rect(0f, NotebookArt.BookTextureDrawHeight + 6f, NotebookArt.BookWidth, 22f), footer, footerStyle);
    }

    private void DrawBookmarkTabs()
    {
        Color[] clothColors = { NotebookArt.AccentRust, NotebookArt.PostalSlate, NotebookArt.PineGreen };
        Texture2D[] icons = { NotebookArt.IconStove, NotebookArt.IconEnvelope, NotebookArt.IconPine };

        float coverRight = NotebookArt.BookWidth;
        float tuckUnder = 10f;
        float startY = 48f;
        float tabH = 42f;
        float gap = 10f;
        float baseProtrude = 182f;

        for (int i = 0; i < TabNames.Length; i++)
        {
            bool active = i == tab;
            float shiftX = active ? 8f : 0f;
            Rect hitRect = new Rect(coverRight, startY + i * (tabH + gap), baseProtrude + 8f, tabH);
            bool hovered = hitRect.Contains(Event.current.mousePosition);
            if (!active && hovered) shiftX = 4f;

            Rect drawRect = new Rect(coverRight - tuckUnder, hitRect.y, tuckUnder + baseProtrude + shiftX, tabH);

            bool hasBadge = i == 1 && HasAnyFrostedLetter();
            GUIStyle style = new GUIStyle(tabLabelStyle);
            style.normal.textColor = active ? NotebookArt.InkDark : NotebookArt.InkMain;
            style.fontStyle = active ? FontStyle.Bold : FontStyle.Normal;

            NotebookArt.DrawBookmarkTab(drawRect, $"{i + 1} · {TabNames[i]}", clothColors[i], icons[i],
                active, hovered, hasBadge, style, contentOffsetLeft: tuckUnder + 8f);

            if (GUI.Button(hitRect, GUIContent.none, GUIStyle.none))
            {
                SwitchTab(i);
            }
        }

        // Закладка закрытия в правом нижнем углу, чтобы можно было закрыть и мышью.
        Rect closeHit = new Rect(coverRight, NotebookArt.BookHeight - 72f, 138f, 36f);
        bool closeHover = closeHit.Contains(Event.current.mousePosition);
        Rect closeDraw = new Rect(coverRight - tuckUnder, closeHit.y, tuckUnder + 130f + (closeHover ? 5f : 0f), 36f);
        NotebookArt.DrawBookmarkTab(closeDraw, "× Закрыть", new Color(0.55f, 0.21f, 0.17f, 1f), null,
            false, closeHover, false, closeTabStyle, contentOffsetLeft: tuckUnder + 8f);
        if (GUI.Button(closeHit, GUIContent.none, GUIStyle.none))
        {
            Close(true);
        }
    }

    private static bool HasAnyFrostedLetter()
    {
        for (int n = 1; n <= GameState.LetterCount; n++)
        {
            if (GameState.HasLetter(n) && !GameState.IsLetterClear(n))
            {
                return true;
            }
        }

        return false;
    }

    private void DrawLeftPageChrome()
    {
        Rect area = NotebookArt.LeftPageArea;
        int day = ResolveCurrentDay();
        string heading = $"Записная книжка — День {day}";
        float titleH = UiTheme.TextHeight(bookTitleStyle, heading, area.width);
        GUI.Label(new Rect(area.x, area.y, area.width, titleH), heading, bookTitleStyle);
        NotebookArt.DrawInkDivider(new Rect(area.x, area.y + titleH + 2f, area.width, 6f),
            NotebookArt.InkMain, withDiamond: true);
    }

    private void DrawPageNumbers()
    {
        int leftNum = tab * 2 + 1;
        int rightNum = tab * 2 + 2;
        GUI.Label(new Rect(NotebookArt.LeftPageArea.x, NotebookArt.BookHeight - 40f,
            NotebookArt.LeftPageArea.width, 18f), $"— {leftNum} —", pageNumberStyle);
        GUI.Label(new Rect(NotebookArt.RightPageArea.x, NotebookArt.BookHeight - 40f,
            NotebookArt.RightPageArea.width, 18f), $"— {rightNum} —", pageNumberStyle);
    }

    // ================= ВКЛАДКА 1: СМЕНА =================

    private void DrawShiftTabPages()
    {
        // Левая страница: «Журнал смены»
        Rect leftTop = new Rect(NotebookArt.LeftPageArea.x, NotebookArt.LeftPageArea.y + 42f,
            NotebookArt.LeftPageArea.width, NotebookArt.LeftPageArea.yMax - (NotebookArt.LeftPageArea.y + 42f));
        float leftBodyY = DrawSectionHeader(leftTop, "Журнал смены", NotebookArt.IconStove);
        Rect leftView = new Rect(leftTop.x, leftBodyY, leftTop.width, Mathf.Max(20f, leftTop.yMax - leftBodyY));

        var log = GameState.GetShiftLog();
        float leftContentH = MeasureShiftLog(log, leftView.width - 14f);
        HandleScrollWheel(leftView, ref shiftLeftScroll, leftContentH);

        shiftLeftScroll = GUI.BeginScrollView(leftView, shiftLeftScroll,
            new Rect(0f, 0f, leftView.width - 14f, Mathf.Max(leftView.height, leftContentH)),
            GUIStyle.none, GUIStyle.none);
        DrawShiftLogEntries(log, leftView.width - 14f);
        GUI.EndScrollView();

        DrawSlimScrollbar(new Rect(leftView.xMax - 8f, leftView.y + 2f, 6f, leftView.height - 4f),
            leftView.height, leftContentH, ref shiftLeftScroll.y);

        // Если записей мало, аккуратно кладём чернильный набросок кассеты в свободном низу страницы.
        if (leftContentH < leftView.height - 86f)
        {
            NotebookArt.DrawTexture(new Rect(leftView.xMax - 108f, leftView.yMax - 54f, 90f, 45f),
                NotebookArt.SketchCassette, 0.34f);
        }

        // Правая страница: «Заметки» (физические стикеры/листки)
        Rect rightTop = NotebookArt.RightPageArea;
        float rightBodyY = DrawSectionHeader(rightTop, "Заметки", NotebookArt.IconPencil);
        Rect rightView = new Rect(rightTop.x, rightBodyY, rightTop.width, Mathf.Max(20f, rightTop.yMax - rightBodyY));

        var notes = GameState.GetNotes();
        float rightContentH = MeasureNoteCards(notes, rightView.width - 14f);
        HandleScrollWheel(rightView, ref shiftRightScroll, rightContentH);

        shiftRightScroll = GUI.BeginScrollView(rightView, shiftRightScroll,
            new Rect(0f, 0f, rightView.width - 14f, Mathf.Max(rightView.height, rightContentH)),
            GUIStyle.none, GUIStyle.none);
        DrawNoteCards(notes, rightView.width - 14f);
        GUI.EndScrollView();

        DrawSlimScrollbar(new Rect(rightView.xMax - 8f, rightView.y + 2f, 6f, rightView.height - 4f),
            rightView.height, rightContentH, ref shiftRightScroll.y);

        if (notes.Count == 0 || rightContentH < rightView.height - 96f)
        {
            NotebookArt.DrawTexture(new Rect(rightView.xMax - 92f, rightView.yMax - 76f, 78f, 63f),
                NotebookArt.SketchMitten, 0.32f);
        }
    }

    private float MeasureShiftLog(IReadOnlyList<string> log, float width)
    {
        if (log.Count == 0)
        {
            return 44f;
        }

        float y = 6f;
        float textWidth = Mathf.Max(40f, width - 20f);
        for (int i = 0; i < log.Count; i++)
        {
            y += UiTheme.TextHeight(bodyStyle, log[i], textWidth) + 12f;
            if (i + 1 < log.Count) y += 12f;
        }

        return y + 6f;
    }

    private void DrawShiftLogEntries(IReadOnlyList<string> log, float width)
    {
        if (log.Count == 0)
        {
            GUI.Label(new Rect(8f, 10f, width - 16f, 24f), "— пусто —", mutedStyle);
            return;
        }

        float y = 6f;
        float textWidth = Mathf.Max(40f, width - 20f);
        for (int i = 0; i < log.Count; i++)
        {
            float textH = UiTheme.TextHeight(bodyStyle, log[i], textWidth);
            // Вертикальный чернильный маркер слева от записи смены.
            UiTheme.Fill(new Rect(4f, y + 3f, 3f, Mathf.Max(14f, textH - 6f)), NotebookArt.AccentRust);
            GUI.Label(new Rect(14f, y, textWidth, textH), log[i], bodyStyle);
            y += textH + 10f;

            if (i + 1 < log.Count)
            {
                NotebookArt.DrawDotOrnament(new Rect(14f, y, textWidth, 8f), NotebookArt.InkMuted);
                y += 14f;
            }
        }
    }

    private float MeasureNoteCards(IReadOnlyList<string> notes, float width)
    {
        if (notes.Count == 0)
        {
            return 84f;
        }

        float y = 10f;
        float cardWidth = Mathf.Max(80f, width - 12f);
        float innerWidth = Mathf.Max(40f, cardWidth - 24f);
        for (int i = 0; i < notes.Count; i++)
        {
            float textH = UiTheme.TextHeight(bodyStyle, notes[i], innerWidth);
            float cardH = Mathf.Max(56f, textH + 34f);
            y += cardH + 14f;
        }

        return y + 4f;
    }

    private void DrawNoteCards(IReadOnlyList<string> notes, float width)
    {
        if (notes.Count == 0)
        {
            Rect emptySlip = new Rect(6f, 12f, Mathf.Max(80f, width - 12f), 58f);
            UiTheme.Fill(emptySlip, new Color(0.94f, 0.90f, 0.78f, 0.45f));
            NotebookArt.DrawDashedRect(emptySlip, NotebookArt.NoteBorder, 6f, 4f, 2f);
            GUI.Label(new Rect(emptySlip.x + 12f, emptySlip.y + 16f, emptySlip.width - 24f, 24f),
                "— пусто —", mutedStyle);
            return;
        }

        float y = 10f;
        float cardWidth = Mathf.Max(80f, width - 12f);
        float innerWidth = Mathf.Max(40f, cardWidth - 24f);
        for (int i = 0; i < notes.Count; i++)
        {
            float textH = UiTheme.TextHeight(bodyStyle, notes[i], innerWidth);
            float cardH = Mathf.Max(56f, textH + 34f);
            Rect cardRect = new Rect(6f, y, cardWidth, cardH);

            NotebookArt.DrawTapedNoteCard(cardRect, i, usePin: (i % 2) == 1);
            GUI.Label(new Rect(cardRect.x + 12f, cardRect.y + 12f, innerWidth, textH), notes[i], bodyStyle);
            GUI.Label(new Rect(cardRect.xMax - 36f, cardRect.yMax - 20f, 26f, 16f), $"#{i + 1}",
                RightAlignedMutedStyle());

            y += cardH + 14f;
        }
    }

    // ================= ВКЛАДКА 2: ПИСЬМА =================

    private void DrawLettersTabPages()
    {
        // Левая страница: список конвертов 1..3
        Rect leftTop = new Rect(NotebookArt.LeftPageArea.x, NotebookArt.LeftPageArea.y + 42f,
            NotebookArt.LeftPageArea.width, NotebookArt.LeftPageArea.yMax - (NotebookArt.LeftPageArea.y + 42f));
        float leftBodyY = DrawSectionHeader(leftTop, "Письма", NotebookArt.IconEnvelope);
        Rect leftView = new Rect(leftTop.x, leftBodyY, leftTop.width, Mathf.Max(20f, leftTop.yMax - leftBodyY));

        float listContentH = MeasureLetterCards(leftView.width - 14f);
        HandleScrollWheel(leftView, ref lettersLeftScroll, listContentH);

        lettersLeftScroll = GUI.BeginScrollView(leftView, lettersLeftScroll,
            new Rect(0f, 0f, leftView.width - 14f, Mathf.Max(leftView.height, listContentH)),
            GUIStyle.none, GUIStyle.none);
        DrawLetterSelectorCards(leftView.width - 14f);
        GUI.EndScrollView();

        DrawSlimScrollbar(new Rect(leftView.xMax - 8f, leftView.y + 2f, 6f, leftView.height - 4f),
            leftView.height, listContentH, ref lettersLeftScroll.y);

        // Правая страница: вклеенное письмо / открытка
        Rect rightTop = NotebookArt.RightPageArea;
        float rightBodyY = DrawSectionHeader(rightTop, $"Письмо №{selectedLetter}", NotebookArt.IconEnvelope);
        Rect rightView = new Rect(rightTop.x, rightBodyY, rightTop.width, Mathf.Max(20f, rightTop.yMax - rightBodyY));

        float rightContentH = MeasureMountedLetter(selectedLetter, rightView.width - 14f);
        HandleScrollWheel(rightView, ref lettersRightScroll, rightContentH);

        lettersRightScroll = GUI.BeginScrollView(rightView, lettersRightScroll,
            new Rect(0f, 0f, rightView.width - 14f, Mathf.Max(rightView.height, rightContentH)),
            GUIStyle.none, GUIStyle.none);
        DrawMountedLetter(selectedLetter, rightView.width - 14f);
        GUI.EndScrollView();

        DrawSlimScrollbar(new Rect(rightView.xMax - 8f, rightView.y + 2f, 6f, rightView.height - 4f),
            rightView.height, rightContentH, ref lettersRightScroll.y);
    }

    private float MeasureLetterCards(float width)
    {
        float y = 6f;
        float textW = Mathf.Max(60f, width - 48f);
        for (int n = 1; n <= GameState.LetterCount; n++)
        {
            string sub = GameState.HasLetter(n) ? Letters.GetDescription(n) : "— не получено —";
            float subH = UiTheme.TextHeight(smallStyle, sub, textW);
            float cardH = Mathf.Max(64f, 34f + subH);
            y += cardH + 10f;
        }

        return y + 4f;
    }

    private void DrawLetterSelectorCards(float width)
    {
        float y = 6f;
        float cardW = Mathf.Max(80f, width - 8f);
        float textW = Mathf.Max(60f, cardW - 44f);

        for (int n = 1; n <= GameState.LetterCount; n++)
        {
            bool received = GameState.HasLetter(n);
            bool clear = received && GameState.IsLetterClear(n);
            bool selected = n == selectedLetter;

            string sub = received ? Letters.GetDescription(n) : "— не получено —";
            float subH = UiTheme.TextHeight(smallStyle, sub, textW);
            float cardH = Mathf.Max(64f, 34f + subH);
            Rect cardRect = new Rect(4f, y, cardW, cardH);
            bool hovered = cardRect.Contains(Event.current.mousePosition);

            if (received)
            {
                Color fill = selected
                    ? new Color(0.955f, 0.925f, 0.840f, 1f)
                    : hovered
                        ? new Color(0.930f, 0.892f, 0.792f, 1f)
                        : new Color(0.905f, 0.864f, 0.760f, 1f);
                UiTheme.Fill(new Rect(cardRect.x + 2f, cardRect.y + 2f, cardRect.width, cardRect.height),
                    NotebookArt.NoteShadow);
                UiTheme.Fill(cardRect, fill);
                NotebookArt.DrawOutlineRect(cardRect,
                    selected ? NotebookArt.AccentRust : NotebookArt.NoteBorder, selected ? 2f : 1f);
            }
            else
            {
                Color fill = selected
                    ? new Color(0.89f, 0.84f, 0.73f, 0.80f)
                    : new Color(0.87f, 0.82f, 0.71f, hovered ? 0.55f : 0.32f);
                UiTheme.Fill(cardRect, fill);
                NotebookArt.DrawDashedRect(cardRect,
                    selected ? NotebookArt.AccentRust : NotebookArt.InkMuted, 6f, 4f, selected ? 2f : 1f);
            }

            // Иконка конверта и статус инея/печати.
            NotebookArt.DrawTexture(new Rect(cardRect.x + 10f, cardRect.y + 10f, 16f, 16f),
                NotebookArt.IconEnvelope, received ? 0.95f : 0.35f);

            string title = $"Письмо №{n}";
            GUI.Label(new Rect(cardRect.x + 32f, cardRect.y + 7f, textW - 22f, 22f), title,
                received ? cardTitleStyle : mutedStyle);

            if (received)
            {
                // Небольшой квадратный штамп состояния: алый — читается, голубой — в инее.
                Rect sealRect = new Rect(cardRect.xMax - 20f, cardRect.y + 11f, 8f, 8f);
                UiTheme.Fill(sealRect, clear ? NotebookArt.AccentRust : NotebookArt.FrostBorder);
            }

            if (selected)
            {
                GUI.Label(new Rect(cardRect.xMax - 22f, cardRect.yMax - 24f, 16f, 18f), "→",
                    AccentArrowStyle());
            }

            GUI.Label(new Rect(cardRect.x + 32f, cardRect.y + 29f, textW, subH), sub,
                received ? smallStyle : mutedStyle);

            if (GUI.Button(cardRect, GUIContent.none, GUIStyle.none))
            {
                SelectLetter(n);
            }

            y += cardH + 10f;
        }
    }

    private float MeasureMountedLetter(int letterNumber, float width)
    {
        if (!GameState.HasLetter(letterNumber))
        {
            return 236f;
        }

        float cardW = Mathf.Max(100f, width - 16f);
        float innerW = Mathf.Max(60f, cardW - 28f);
        float innerH = 14f;

        if (letterNumber == 1)
        {
            innerH += 88f; // Виньетка заснеженных пиков.
        }
        else
        {
            innerH += 42f; // Штемпель и место под марку.
        }

        string body = Letters.GetBody(letterNumber) ?? string.Empty;
        if (GameState.IsLetterClear(letterNumber))
        {
            innerH += UiTheme.TextHeight(bodyStyle, body, innerW) + 16f;
        }
        else
        {
            SplitFrostedBody(body, out string frosted, out string readable);
            float frostH = Mathf.Clamp(UiTheme.TextHeight(bodyStyle, frosted, innerW), 28f, 64f);
            innerH += frostH + 10f;
            if (!string.IsNullOrEmpty(readable))
            {
                innerH += UiTheme.TextHeight(bodyStyle, readable, innerW) + 10f;
            }

            const string frostHint = "Часть текста в инее. Можно отогреть у печи (тепло от 60%).";
            innerH += UiTheme.TextHeight(frostNoticeStyle, frostHint, innerW - 14f) + 22f;
        }

        string desc = Letters.GetDescription(letterNumber) ?? string.Empty;
        float descH = UiTheme.TextHeight(mutedStyle, desc, cardW);
        return Mathf.Max(220f, innerH + 18f) + descH + 22f;
    }

    private void DrawMountedLetter(int letterNumber, float width)
    {
        float cardW = Mathf.Max(100f, width - 16f);
        if (!GameState.HasLetter(letterNumber))
        {
            Rect emptyFrame = new Rect(8f, 14f, cardW, 200f);
            UiTheme.Fill(emptyFrame, new Color(0.87f, 0.82f, 0.71f, 0.35f));
            NotebookArt.DrawDashedRect(emptyFrame, NotebookArt.InkMuted, 7f, 5f, 2f);
            NotebookArt.DrawPhotoCorners(emptyFrame, new Color(0.45f, 0.42f, 0.36f, 0.45f));

            NotebookArt.DrawTexture(new Rect(Mathf.Round(emptyFrame.center.x - 39f), emptyFrame.y + 44f, 78f, 39f),
                NotebookArt.SketchEnvelope, 0.32f);

            GUIStyle centerMuted = new GUIStyle(mutedStyle) { alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(emptyFrame.x + 12f, emptyFrame.y + 106f, emptyFrame.width - 24f, 28f),
                "— не получено —", centerMuted);
            return;
        }

        string body = Letters.GetBody(letterNumber) ?? string.Empty;
        string desc = Letters.GetDescription(letterNumber) ?? string.Empty;
        bool clear = GameState.IsLetterClear(letterNumber);
        float innerW = Mathf.Max(60f, cardW - 28f);

        // Сначала вычисляем высоту вклеенной открытки/листа.
        float bodyHeight = 14f + (letterNumber == 1 ? 88f : 42f);
        string frostedPart = null;
        string readablePart = null;
        float frostPatchH = 0f;
        const string frostHint = "Часть текста в инее. Можно отогреть у печи (тепло от 60%).";

        if (clear)
        {
            bodyHeight += UiTheme.TextHeight(bodyStyle, body, innerW) + 16f;
        }
        else
        {
            SplitFrostedBody(body, out frostedPart, out readablePart);
            frostPatchH = Mathf.Clamp(UiTheme.TextHeight(bodyStyle, frostedPart, innerW), 28f, 64f);
            bodyHeight += frostPatchH + 10f;
            if (!string.IsNullOrEmpty(readablePart))
            {
                bodyHeight += UiTheme.TextHeight(bodyStyle, readablePart, innerW) + 10f;
            }

            bodyHeight += UiTheme.TextHeight(frostNoticeStyle, frostHint, innerW - 14f) + 22f;
        }

        float cardH = Mathf.Max(188f, bodyHeight);
        Rect cardRect = new Rect(8f, 12f, cardW, cardH);

        // Тень, бумага письма/открытки и фотоуголки альбома.
        UiTheme.Fill(new Rect(cardRect.x + 3f, cardRect.y + 4f, cardRect.width, cardRect.height),
            NotebookArt.NoteShadow);
        Color stock = NotebookArt.LetterPaperTints[(letterNumber - 1) % NotebookArt.LetterPaperTints.Length];
        UiTheme.Fill(cardRect, stock);
        NotebookArt.DrawOutlineRect(cardRect, NotebookArt.NoteBorder, 1f);
        NotebookArt.DrawPhotoCorners(cardRect, NotebookArt.InkMain);

        // Пустое место под марку в правом верхнем углу («без марки») + штемпель.
        Rect stampBox = new Rect(cardRect.xMax - 38f, cardRect.y + 10f, 26f, 32f);
        NotebookArt.DrawDashedRect(stampBox, NotebookArt.InkMuted, 4f, 3f, 1f);
        NotebookArt.DrawTexture(new Rect(cardRect.xMax - 112f, cardRect.y + 12f, 68f, 22f),
            NotebookArt.SketchPostmark, letterNumber == 2 ? 0.55f : 0.28f);

        float cy = cardRect.y + 12f;
        if (letterNumber == 1)
        {
            float artW = Mathf.Min(196f, innerW - 38f);
            float artH = artW * 0.4f;
            Rect artRect = new Rect(cardRect.x + 14f, cy, artW, artH);
            NotebookArt.DrawTexture(artRect, NotebookArt.SketchSnowpass, 0.82f);
            cy += artH + 8f;
            NotebookArt.DrawInkDivider(new Rect(cardRect.x + 14f, cy, innerW, 4f), NotebookArt.NoteBorder, false);
            cy += 10f;
        }
        else
        {
            cy += 34f;
            NotebookArt.DrawInkDivider(new Rect(cardRect.x + 14f, cy, innerW, 4f), NotebookArt.NoteBorder, false);
            cy += 10f;
        }

        if (clear)
        {
            float textH = UiTheme.TextHeight(bodyStyle, body, innerW);
            GUI.Label(new Rect(cardRect.x + 14f, cy, innerW, textH), body, bodyStyle);
        }
        else
        {
            NotebookArt.DrawFrostPatch(new Rect(cardRect.x + 14f, cy, innerW, frostPatchH));
            cy += frostPatchH + 10f;

            if (!string.IsNullOrEmpty(readablePart))
            {
                float readH = UiTheme.TextHeight(bodyStyle, readablePart, innerW);
                GUI.Label(new Rect(cardRect.x + 14f, cy, innerW, readH), readablePart, bodyStyle);
                cy += readH + 10f;
            }

            float hintTextH = UiTheme.TextHeight(frostNoticeStyle, frostHint, innerW - 14f);
            Rect hintBox = new Rect(cardRect.x + 14f, cy, innerW, hintTextH + 10f);
            UiTheme.Fill(hintBox, NotebookArt.FrostFill);
            NotebookArt.DrawOutlineRect(hintBox, NotebookArt.FrostBorder, 1f);
            GUI.Label(new Rect(hintBox.x + 7f, hintBox.y + 5f, innerW - 14f, hintTextH),
                frostHint, frostNoticeStyle);
        }

        // Подпись-описание конверта/открытки карандашом под карточкой.
        float descH = UiTheme.TextHeight(mutedStyle, desc, cardW);
        GUI.Label(new Rect(cardRect.x + 2f, cardRect.yMax + 10f, cardW - 4f, descH), desc, mutedStyle);
    }

    private static void SplitFrostedBody(string body, out string frosted, out string readable)
    {
        if (string.IsNullOrEmpty(body))
        {
            frosted = string.Empty;
            readable = string.Empty;
            return;
        }

        int cut = body.IndexOf('.');
        if (cut <= 0)
        {
            cut = body.Length / 2;
        }

        int split = Mathf.Min(cut + 1, body.Length);
        frosted = body.Substring(0, split);
        readable = body.Substring(split).TrimStart();
    }

    // ================= ВКЛАДКА 3: НАБЛЮДЕНИЯ =================

    private void DrawObservationsTabPages()
    {
        // Левая страница: список наблюдений
        Rect leftTop = new Rect(NotebookArt.LeftPageArea.x, NotebookArt.LeftPageArea.y + 42f,
            NotebookArt.LeftPageArea.width, NotebookArt.LeftPageArea.yMax - (NotebookArt.LeftPageArea.y + 42f));
        float leftBodyY = DrawSectionHeader(leftTop, "Наблюдения", NotebookArt.IconPine);
        Rect leftView = new Rect(leftTop.x, leftBodyY, leftTop.width, Mathf.Max(20f, leftTop.yMax - leftBodyY));

        var observations = GameState.GetObservations();
        float obsContentH = MeasureObservations(observations, leftView.width - 14f);
        HandleScrollWheel(leftView, ref obsLeftScroll, obsContentH);

        obsLeftScroll = GUI.BeginScrollView(leftView, obsLeftScroll,
            new Rect(0f, 0f, leftView.width - 14f, Mathf.Max(leftView.height, obsContentH)),
            GUIStyle.none, GUIStyle.none);
        DrawObservationsEntries(observations, leftView.width - 14f);
        GUI.EndScrollView();

        DrawSlimScrollbar(new Rect(leftView.xMax - 8f, leftView.y + 2f, 6f, leftView.height - 4f),
            leftView.height, obsContentH, ref obsLeftScroll.y);

        // Правая страница: полевые зарисовки без лишнего текста
        DrawFieldSketchPage(NotebookArt.RightPageArea);
    }

    private float MeasureObservations(IReadOnlyList<string> observations, float width)
    {
        if (observations.Count == 0)
        {
            return 44f;
        }

        float y = 8f;
        float slipW = Mathf.Max(80f, width - 12f);
        float textW = Mathf.Max(40f, slipW - 24f);
        for (int i = 0; i < observations.Count; i++)
        {
            float textH = UiTheme.TextHeight(bodyStyle, "• " + observations[i], textW);
            float slipH = Mathf.Max(42f, textH + 18f);
            y += slipH + 12f;
        }

        return y + 4f;
    }

    private void DrawObservationsEntries(IReadOnlyList<string> observations, float width)
    {
        if (observations.Count == 0)
        {
            GUI.Label(new Rect(8f, 10f, width - 16f, 24f), "— пусто —", mutedStyle);
            return;
        }

        float y = 8f;
        float slipW = Mathf.Max(80f, width - 12f);
        float textW = Mathf.Max(40f, slipW - 24f);
        for (int i = 0; i < observations.Count; i++)
        {
            string line = "• " + observations[i];
            float textH = UiTheme.TextHeight(bodyStyle, line, textW);
            float slipH = Mathf.Max(42f, textH + 18f);
            Rect slipRect = new Rect(6f, y, slipW, slipH);

            NotebookArt.DrawTapedNoteCard(slipRect, i + 1, usePin: true);
            GUI.Label(new Rect(slipRect.x + 12f, slipRect.y + 11f, textW, textH), line, bodyStyle);

            y += slipH + 12f;
        }
    }

    private static void DrawFieldSketchPage(Rect area)
    {
        // Главный пейзажный набросок перевала в верхней части страницы.
        Rect topFrame = new Rect(area.x + 8f, area.y + 18f, area.width - 16f, 140f);
        UiTheme.Fill(topFrame, new Color(0.91f, 0.87f, 0.76f, 0.45f));
        NotebookArt.DrawOutlineRect(topFrame, NotebookArt.PaperFrame, 1f);
        NotebookArt.DrawOutlineRect(
            new Rect(topFrame.x + 4f, topFrame.y + 4f, topFrame.width - 8f, topFrame.height - 8f),
            new Color(NotebookArt.PaperFrame.r, NotebookArt.PaperFrame.g, NotebookArt.PaperFrame.b, 0.55f), 1f);

        NotebookArt.DrawTexture(new Rect(topFrame.x + 14f, topFrame.y + 14f, topFrame.width - 28f, topFrame.height - 28f),
            NotebookArt.SketchSnowpass, 0.82f);

        NotebookArt.DrawInkDivider(new Rect(area.x + 24f, topFrame.yMax + 18f, area.width - 48f, 6f),
            NotebookArt.PaperFrame, withDiamond: true);

        // Три памятные зарисовки внизу, проявляющиеся чернилами по ходу находок (в духе journal_left/right).
        bool hasMitten = GameState.NoticedBarePaw || GameState.HasGlove;
        bool hasLetter = GameState.HasLetter(1) || GameState.HasLetter(2) || GameState.HasLetter(3);
        bool hasShift = GameState.GetShiftLog().Count > 0;

        float rowY = topFrame.yMax + 46f;
        float boxW = (area.width - 40f) / 3f;
        float boxH = 112f;

        DrawSketchSlot(new Rect(area.x + 8f, rowY, boxW, boxH),
            NotebookArt.SketchMitten, 76f, 62f, hasMitten);
        DrawSketchSlot(new Rect(area.x + 20f + boxW, rowY, boxW, boxH),
            NotebookArt.SketchEnvelope, 80f, 40f, hasLetter);
        DrawSketchSlot(new Rect(area.x + 32f + boxW * 2f, rowY, boxW, boxH),
            NotebookArt.SketchCassette, 82f, 42f, hasShift);

        // Декоративные карандашные штрихи внизу страницы.
        NotebookArt.DrawDotOrnament(new Rect(area.x, area.yMax - 46f, area.width, 8f), NotebookArt.PaperFrame);
    }

    private static void DrawSketchSlot(Rect slot, Texture2D sketch, float drawW, float drawH, bool unlocked)
    {
        UiTheme.Fill(slot, new Color(0.92f, 0.88f, 0.78f, unlocked ? 0.42f : 0.18f));
        if (unlocked)
        {
            NotebookArt.DrawOutlineRect(slot, NotebookArt.PaperFrame, 1f);
        }
        else
        {
            NotebookArt.DrawDashedRect(slot, new Color(NotebookArt.PaperFrame.r, NotebookArt.PaperFrame.g,
                NotebookArt.PaperFrame.b, 0.65f), 5f, 4f, 1f);
        }

        Rect imgRect = new Rect(
            Mathf.Round(slot.center.x - drawW * 0.5f),
            Mathf.Round(slot.center.y - drawH * 0.5f),
            drawW, drawH);
        NotebookArt.DrawTexture(imgRect, sketch, unlocked ? 0.86f : 0.24f);
    }

    // ================= ОБЩИЕ ХЕЛПЕРЫ СТРАНИЦ И СКРОЛЛА =================

    private float DrawSectionHeader(Rect area, string caption, Texture2D icon)
    {
        float x = area.x;
        if (icon != null)
        {
            NotebookArt.DrawTexture(new Rect(x + 2f, area.y + 4f, 18f, 18f), icon, 0.92f);
            x += 24f;
        }

        float h = UiTheme.TextHeight(sectionStyle, caption, area.xMax - x);
        GUI.Label(new Rect(x, area.y, area.xMax - x, h), caption, sectionStyle);
        float ruleY = area.y + Mathf.Max(22f, h) + 2f;
        NotebookArt.DrawInkDivider(new Rect(area.x, ruleY, area.width, 4f), NotebookArt.PaperFrame, false);
        return ruleY + 8f;
    }

    private static void HandleScrollWheel(Rect viewRect, ref Vector2 scrollPos, float contentHeight)
    {
        float maxScroll = Mathf.Max(0f, contentHeight - viewRect.height);
        if (maxScroll <= 0f)
        {
            scrollPos.y = 0f;
            return;
        }

        Event e = Event.current;
        if (e != null && e.type == EventType.ScrollWheel && viewRect.Contains(e.mousePosition))
        {
            scrollPos.y = Mathf.Clamp(scrollPos.y + e.delta.y * 28f, 0f, maxScroll);
            e.Use();
        }
        else
        {
            scrollPos.y = Mathf.Clamp(scrollPos.y, 0f, maxScroll);
        }
    }

    private static void DrawSlimScrollbar(Rect track, float viewHeight, float contentHeight, ref float scrollY)
    {
        float maxScroll = contentHeight - viewHeight;
        if (maxScroll <= 1f || track.height <= 12f)
        {
            return;
        }

        int id = GUIUtility.GetControlID(FocusType.Passive);
        Event e = Event.current;
        float ratio = Mathf.Clamp01(viewHeight / contentHeight);
        float thumbH = Mathf.Clamp(track.height * ratio, 22f, track.height);
        float travel = Mathf.Max(1f, track.height - thumbH);

        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (e.button == 0 && new Rect(track.x - 4f, track.y, track.width + 8f, track.height).Contains(e.mousePosition))
                {
                    GUIUtility.hotControl = id;
                    float t = Mathf.Clamp01((e.mousePosition.y - track.y - thumbH * 0.5f) / travel);
                    scrollY = t * maxScroll;
                    e.Use();
                }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id)
                {
                    float t = Mathf.Clamp01((e.mousePosition.y - track.y - thumbH * 0.5f) / travel);
                    scrollY = t * maxScroll;
                    e.Use();
                }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id)
                {
                    GUIUtility.hotControl = 0;
                    e.Use();
                }
                break;
            case EventType.Repaint:
                UiTheme.Fill(track, new Color(0.55f, 0.49f, 0.39f, 0.28f));
                float thumbY = track.y + travel * Mathf.Clamp01(scrollY / maxScroll);
                Rect thumb = new Rect(track.x, thumbY, track.width, thumbH);
                UiTheme.Fill(thumb, GUIUtility.hotControl == id ? NotebookArt.AccentRust : NotebookArt.InkMuted);
                break;
        }
    }

    private static int ResolveCurrentDay()
    {
        if (DayLoopManager.Instance != null)
        {
            return Mathf.Max(1, DayLoopManager.Instance.CurrentDay);
        }

        if (SaveService.Pending != null)
        {
            return Mathf.Max(1, SaveService.Pending.day);
        }

        return 1;
    }

    // ================= ВВОД =================

    private static bool IsEscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    private static bool IsBackquotePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.backquoteKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.BackQuote);
#endif
    }

    private static bool IsInteractPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.E);
#endif
    }

    private static bool WasDigitPressed(int digit)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb == null) return false;
        return digit switch
        {
            1 => kb.digit1Key.wasPressedThisFrame,
            2 => kb.digit2Key.wasPressedThisFrame,
            3 => kb.digit3Key.wasPressedThisFrame,
            _ => false,
        };
#else
        return Input.GetKeyDown(KeyCode.Alpha0 + digit);
#endif
    }

    private static bool WasArrowPressed(int direction)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb == null) return false;
        return direction < 0
            ? kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame
            : kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame;
#else
        return direction < 0
            ? Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)
            : Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S);
#endif
    }

    // ================= СТИЛИ =================

    private void EnsureStyles()
    {
        if (bookTitleStyle != null)
        {
            return;
        }

        bookTitleStyle = UiTheme.Label(18f, NotebookArt.InkDark, FontStyle.Bold, wordWrap: true, scaleWithScreen: false);
        sectionStyle = UiTheme.Label(17f, NotebookArt.InkDark, FontStyle.Bold, wordWrap: false, scaleWithScreen: false);
        bodyStyle = UiTheme.Label(15f, NotebookArt.InkDark, FontStyle.Normal, wordWrap: true, scaleWithScreen: false);
        cardTitleStyle = UiTheme.Label(15f, NotebookArt.InkDark, FontStyle.Bold, wordWrap: false, scaleWithScreen: false);
        smallStyle = UiTheme.Label(13f, NotebookArt.InkMain, FontStyle.Normal, wordWrap: true, scaleWithScreen: false);
        mutedStyle = UiTheme.Label(14f, NotebookArt.InkMuted, FontStyle.Normal, wordWrap: true, scaleWithScreen: false);
        frostNoticeStyle = UiTheme.Label(13f, NotebookArt.FrostInk, FontStyle.Italic, wordWrap: true, scaleWithScreen: false);
        tabLabelStyle = UiTheme.Label(14f, NotebookArt.InkDark, FontStyle.Normal,
            TextAnchor.MiddleLeft, wordWrap: false, scaleWithScreen: false);
        closeTabStyle = UiTheme.Label(13f, NotebookArt.AccentRust, FontStyle.Bold,
            TextAnchor.MiddleLeft, wordWrap: false, scaleWithScreen: false);
        pageNumberStyle = UiTheme.Label(12f, NotebookArt.InkMuted, FontStyle.Normal,
            TextAnchor.MiddleCenter, wordWrap: false, scaleWithScreen: false);
        footerStyle = UiTheme.Label(14f, UiTheme.WhiteDim, FontStyle.Normal,
            TextAnchor.MiddleCenter, wordWrap: false, scaleWithScreen: false);
    }

    private GUIStyle rightMutedStyle;
    private GUIStyle accentArrowStyle;

    private GUIStyle RightAlignedMutedStyle()
    {
        if (rightMutedStyle == null)
        {
            rightMutedStyle = UiTheme.Label(12f, NotebookArt.InkMuted, FontStyle.Normal,
                TextAnchor.UpperRight, wordWrap: false, scaleWithScreen: false);
        }

        return rightMutedStyle;
    }

    private GUIStyle AccentArrowStyle()
    {
        if (accentArrowStyle == null)
        {
            accentArrowStyle = UiTheme.Label(16f, NotebookArt.AccentRust, FontStyle.Bold,
                TextAnchor.MiddleRight, wordWrap: false, scaleWithScreen: false);
        }

        return accentArrowStyle;
    }
}
