using System;
using System.Collections;
using System.Collections.Generic;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Меню, записанное прямо в дневнике: текст лежит на страницах модели,
/// пункты ловятся мышью по коллайдерам, настройки перелистываются.
/// </summary>
[DisallowMultipleComponent]
public sealed class MainMenuBook : MonoBehaviour
{
    private static readonly Color Ink = new Color(0.18f, 0.21f, 0.20f);
    private static readonly Color Accent = new Color(0.62f, 0.23f, 0.16f);
    // Выцветший цвет для недоступного пункта: на кремовой бумаге он читается
    // как серая надпись, а не как обычный тёмный текст.
    private static readonly Color Disabled = new Color(0.46f, 0.44f, 0.38f);

    /// <summary>
    /// Запасная длина переворота, если клипы ещё не закешированы: обычно
    /// длительность берётся из самих клипов TurnMenuToSettings / TurnSettingsToMenu.
    /// </summary>
    private const float FlipDuration = 2f;

    /// <summary>
    /// Пауза между кликом по пункту «Начать игру» / «Продолжить» и началом затемнения:
    /// страница не должна исчезать в тот же кадр, что и нажатие, но и держать игрока
    /// перед пустым экраном нельзя.
    /// </summary>
    private const float ChoiceDelay = 1.2f;

    /// <summary>
    /// Затемнение после выбора: страница остаётся на экране, пока кадр уходит в чёрное,
    /// и только потом дневник меняется на обычный, а сцена — под занавесом.
    /// </summary>
    private const float ChoiceFadeDuration = 0.9f;

    [SerializeField] private Animator animator;
    [SerializeField] private Transform leaf;

    private Action onNewGame;
    private Action onContinue;

    /// <summary>Пункт уже выбран: ждём подмены дневника и больше не ловим мышь.</summary>
    private bool choosing;
    private bool confirmingNewGame;
    private int confirmOpenedFrame = -1;
    private int confirmClosedFrame = -1;
    private Mesh runtimeStartMesh;

    private AnimationClip menuPose;
    private AnimationClip settingsPose;

    private readonly Row[] rows = new Row[5];
    private Renderer startRenderer;
    private Renderer continueRenderer;
    private Renderer settingsRenderer;
    private Renderer backRenderer;
    private Renderer quitRenderer;

    private TextMesh startText;
    private TextMesh continueText;

    private Transform sliderSound;
    private Transform sliderMusic;
    private BoxCollider trackSound;
    private BoxCollider trackMusic;

    private int hover = -1;
    private int dragging = -1;

    private bool opened;
    private bool hasProgress;
    private bool onSettings;
    private bool flipPending;
    private float flipUntil;

    private Camera viewCamera;
    private CursorLockMode previousLock;
    private bool previousVisible;
    private StarterAssetsInputs playerInputs;
    private bool previousInputCursorLocked;

    // HUD на время меню гасим, иначе «День 1 · Утро» висит поверх книги.
    private readonly List<StationHud> hiddenHuds = new List<StationHud>();
    private Light menuLight;

    private Renderer[] modelParts;
    private Renderer[] notebookParts;
    private NotebookInteractable notebook;

    private float sound = 0.7f;
    private float music = 0.3f;
    private AudioManager audioManager;

    private struct Row
    {
        public string Path;
        public BoxCollider Collider;
        public Renderer Renderer;
        public Action Action;
    }

    public bool IsOpen => opened;
    public bool IsConfirmingNewGame => confirmingNewGame;
    public bool IsChoosing => choosing;

    /// <summary>
    /// Открыт ли разворот меню прямо сейчас. Другие полноэкранные оверлеи
    /// (например, предупреждение о нехватке тепла) по этому флагу уступают
    /// место странице меню.
    /// </summary>
    public static bool IsOpenAnywhere { get; private set; }

    /// <summary>
    /// Домен не перезагружается между запусками Play Mode: без сброса флаг
    /// остался бы поднятым и глушил E в следующей сессии.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsOpenAnywhere = false;
    }

    private void Awake()
    {
        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }

        CachePoses();
        BindAudio();

        if (leaf == null)
        {
            Transform found = Find("PageRotation/OpenJournal.001");
            leaf = found != null ? found.parent : null;
        }

        startRenderer = FindRenderer("Начать игру");
        continueRenderer = FindRenderer("Продолжить");
        settingsRenderer = FindRenderer("Настройки");
        quitRenderer = FindRenderer("Выйти из игры");
        // На странице настроек кликабельна только «Назад»: название страницы
        // больше не ловит мышь.
        backRenderer = FindRenderer("Назад");

        startText = FindText("Начать игру");
        continueText = FindText("Продолжить");

        sliderSound = Find("Точка звуки");
        sliderMusic = Find("Точка музыка");
        trackSound = MakeTrack("Шкала звуки");
        trackMusic = MakeTrack("Шкала музыка");

        EnsureStartNewGameMesh();
        BuildRows();

        // Базовая раскраска подписей ставится сразу: иначе до первого наведения
        // строки светят цветом ассета и «сереют» при первом же ховере.
        ApplyHover();

        // Модель меню лежит ровно на месте обычного дневника, поэтому в комнате
        // видна только одна из двух: дневник — до старта, блокнот меню — на странице.
        modelParts = GetComponentsInChildren<Renderer>(true);
        CollectNotebook();
        SetModelVisible(false);

        if (GameBoot.SessionStarted)
        {
            SetNotebookVisible(true);
        }
    }

    private void EnsureStartNewGameMesh()
    {
        Transform startNode = Find("Начать игру");
        if (startNode == null)
        {
            return;
        }

        MeshFilter filter = startNode.GetComponent<MeshFilter>();
        if (filter == null)
        {
            return;
        }

        // Если к префабу/сцене ещё не привязан запечённый меш «Начать новую игру»
        // (старый «Начать игру» был шириной ~0.079 м, новый ~0.123 м), строим его в рантайме.
        if (filter.sharedMesh == null || filter.sharedMesh.bounds.size.x < 0.10f)
        {
            runtimeStartMesh = MainMenuTextMeshBuilder.CreateStartNewGameMesh();
            filter.sharedMesh = runtimeStartMesh;
        }
    }

    private void BuildRows()
    {
        // Имя узла «Начать игру» в иерархии сохранено для Avatar и анимаций перелистывания;
        // отображаемый на нём меш — «Начать новую игру».
        rows[0] = new Row { Path = "Начать игру", Renderer = startRenderer, Collider = MakeCollider("Начать игру"), Action = StartGame };
        rows[1] = new Row { Path = "Продолжить", Renderer = continueRenderer, Collider = MakeCollider("Продолжить"), Action = ContinueGame };
        rows[2] = new Row { Path = "Настройки", Renderer = settingsRenderer, Collider = MakeCollider("Настройки"), Action = OpenSettings };
        rows[3] = new Row { Path = "Выйти из игры", Renderer = quitRenderer, Collider = MakeCollider("Выйти из игры"), Action = QuitGame };
        // «Назад» — единственный кликабельный пункт страницы настроек.
        rows[4] = new Row { Path = "Назад", Renderer = backRenderer, Collider = MakeCollider("Назад"), Action = CloseSettings };

        // Неравномерный свет ламп на наклонной странице высветлял правую часть длинной
        // строки («ую игру»): Unlit-шейдер сохраняет ровный цвет чернил по всей ширине кнопок.
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit != null)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i].Renderer != null)
                {
                    rows[i].Renderer.material.shader = unlit;
                }
            }
        }
    }

    // ================= ЖИЗНЕННЫЙ ЦИКЛ =================

    public bool Open(bool hasSave, Action newGame, Action continueGame)
    {
        if (opened)
        {
            return false;
        }

        hasProgress = hasSave;
        onNewGame = newGame;
        onContinue = continueGame;

        viewCamera = Camera.main;
        if (viewCamera == null)
        {
            // Сцену открыли без камеры — не оставляем комнату без дневника.
            SetNotebookVisible(true);
            return false;
        }

        previousLock = Cursor.lockState;
        previousVisible = Cursor.visible;
        playerInputs = FindFirstObjectByType<StarterAssetsInputs>();
        if (playerInputs != null)
        {
            previousInputCursorLocked = playerInputs.cursorLocked;
            playerInputs.cursorLocked = false;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        opened = true;
        IsOpenAnywhere = true;
        confirmingNewGame = false;
        confirmOpenedFrame = -1;
        confirmClosedFrame = -1;
        hover = -1;
        dragging = -1;
        onSettings = false;

        SetModelVisible(true);
        SetNotebookVisible(false);
        HideHud();
        PsxPixelSize.Apply(PsxPixelSize.Menu);

        Sound(true);
        SetMenuState();
        EnsureMenuLight(true);
        RefreshContinue();
        SyncSliderVisuals();
        return true;
    }

    public void Close()
    {
        if (!opened)
        {
            return;
        }

        opened = false;
        IsOpenAnywhere = false;
        choosing = false;
        confirmingNewGame = false;
        confirmOpenedFrame = -1;
        confirmClosedFrame = -1;
        hover = -1;
        dragging = -1;
        EnsureMenuLight(false);
        ApplyHover();

        // Игра началась: меню уходит с тумбы, на его месте снова обычный дневник,
        // а кадр возвращается к обычной крупности пикселя.
        SetModelVisible(false);
        SetNotebookVisible(true);
        ShowHud();
        PsxPixelSize.Apply(PsxPixelSize.Game);

        if (playerInputs != null)
        {
            playerInputs.cursorLocked = previousInputCursorLocked;
        }

        Cursor.lockState = previousLock;
        Cursor.visible = previousVisible;
    }

    private void OnDestroy()
    {
        IsOpenAnywhere = false;
        UnbindAudio();
        ShowHud();

        if (runtimeStartMesh != null)
        {
            Destroy(runtimeStartMesh);
            runtimeStartMesh = null;
        }

        // Ассет рендерера общий: не оставляем в нём крупный пиксель меню.
        PsxPixelSize.Apply(PsxPixelSize.Game);
    }

    /// <summary>Прячет HUD на время меню и запоминает погашенные экземпляры.</summary>
    private void HideHud()
    {
        hiddenHuds.Clear();
        foreach (StationHud hud in FindObjectsOfType<StationHud>(true))
        {
            if (hud != null && hud.enabled)
            {
                hud.enabled = false;
                hiddenHuds.Add(hud);
            }
        }
    }

    /// <summary>Возвращает HUD, когда меню закрывается.</summary>
    private void ShowHud()
    {
        for (int i = 0; i < hiddenHuds.Count; i++)
        {
            if (hiddenHuds[i] != null)
            {
                hiddenHuds[i].enabled = true;
            }
        }

        hiddenHuds.Clear();
    }

    /// <summary>Прячет/показывает именно модель меню, не трогая компонент.</summary>
    private void SetModelVisible(bool visible)
    {
        if (modelParts == null)
        {
            return;
        }

        for (int i = 0; i < modelParts.Length; i++)
        {
            if (modelParts[i] != null)
            {
                modelParts[i].enabled = visible;
            }
        }
    }

    /// <summary>Обычный дневник в комнате: тот же объект, что открывает журнал по E.</summary>
    private void CollectNotebook()
    {
        notebook = FindObjectOfType<NotebookInteractable>();
        if (notebook == null)
        {
            return;
        }

        notebookParts = notebook.GetComponentsInChildren<Renderer>(true);
    }

    private void SetNotebookVisible(bool visible)
    {
        if (notebook != null)
        {
            // Пока открыто меню, дневник не должен перехватывать E и открывать
            // журнал поверх разворота.
            notebook.enabled = visible;
        }

        if (notebookParts == null)
        {
            return;
        }

        for (int i = 0; i < notebookParts.Length; i++)
        {
            if (notebookParts[i] != null)
            {
                notebookParts[i].enabled = visible;
            }
        }
    }

    /// <summary>
    /// Бумага в тёмной комнате почти не читается: на время меню над разворотом
    /// загорается мягкая настольная лампа, после выбора она гаснет.
    /// </summary>
    private void EnsureMenuLight(bool on)
    {
        if (menuLight == null)
        {
            GameObject host = new GameObject("MenuLamp");
            host.transform.SetParent(transform, false);
            host.transform.localPosition = new Vector3(0f, 1f, 0f);
            menuLight = host.AddComponent<Light>();
            menuLight.type = LightType.Point;
            menuLight.range = 3.2f;
            menuLight.intensity = 0.22f;
            menuLight.color = new Color(1f, 0.94f, 0.82f);
            menuLight.shadows = LightShadows.None;
            menuLight.renderMode = LightRenderMode.ForcePixel;
        }

        menuLight.enabled = on;
    }

    private void Update()
    {
        if (!opened || viewCamera == null || choosing)
        {
            return;
        }

        // Конец переворота обрабатывается ДО разбора ввода: ранние return ниже
        // (клики по пунктам, админ-панель, диалог подтверждения) не должны
        // отменять фиксацию позы — иначе Animator успевает зайти в Idle,
        // который сбрасывает страницу и ползунки в позу модели.
        // Клипы перелистывания не несут событий, поэтому конец переворота
        // отсчитывается по времени, а не по анимации.
        if (flipPending && Time.unscaledTime >= flipUntil)
        {
            flipPending = false;
            // Последний кадр клипа фиксируем вручную: переход в Idle при
            // скорости 0 не тикает, а при скорости 1 сбрасывает страницу.
            FreezeAt(onSettings ? settingsPose : menuPose);
        }

        if (hasProgress && !SaveStore.Exists)
        {
            hasProgress = false;
            ApplyHover();
        }

        if (AdminPanel.IsOpen)
        {
            if (hover != -1 || dragging != -1)
            {
                hover = -1;
                dragging = -1;
                ApplyHover();
            }

            return;
        }

        if (confirmingNewGame)
        {
            if (Time.frameCount > confirmOpenedFrame && EscapePressed())
            {
                CancelNewGameConfirmation();
            }

            return;
        }

        if (Time.frameCount == confirmClosedFrame)
        {
            return;
        }

        // Клавиатура в главном меню не работает: страницы перелистываются только мышью.
        Vector2 pointer = PointerPosition();
        bool overBook = pointer.x >= 0f && pointer.x <= Screen.width && pointer.y >= 0f && pointer.y <= Screen.height;

        int hit = overBook ? Pick(pointer) : -1;
        if (hit != hover)
        {
            hover = hit;
            ApplyHover();
        }

        if (hit >= 0 && PressedClick())
        {
            rows[hit].Action();
            return;
        }

        if (overBook && ClickDown())
        {
            dragging = PickSlider(pointer);
        }

        if (dragging >= 0)
        {
            if (ClickHeld())
            {
                DragSlider(pointer, dragging);
            }
            else
            {
                dragging = -1;
            }
        }
    }

    /// <summary>
    /// Клипы перелистывания вписывают в точки ползунков свои запечённые координаты
    /// (обе у левого края дорожки), а переход в Idle с Write Defaults и вовсе
    /// сбрасывает их в позу модели — поэтому точки возвращаются к реальной громкости
    /// каждый кадр ПОСЛЕ фазы анимации. Пока идёт переворот, точка держится на
    /// дорожке и вместе с ней едет на перелистываемой странице, поэтому слайдеры
    /// не «сбрасываются» ни в момент клика по «Назад», ни во время самого переворота.
    /// </summary>
    private void LateUpdate()
    {
        if (!opened)
        {
            return;
        }

        SyncSliderVisuals();
    }

    // ================= ДЕЙСТВИЯ =================

    public void StartGame()
    {
        if (!IsOpen || choosing || confirmingNewGame)
        {
            return;
        }

        hasProgress = SaveService.HasProgress;
        ApplyHover();

        if (hasProgress)
        {
            OpenNewGameConfirmation();
            return;
        }

        BeginNewGameChoice();
    }

    public void ConfirmNewGame()
    {
        if (!IsOpen || !confirmingNewGame || choosing)
        {
            return;
        }

        confirmingNewGame = false;
        confirmOpenedFrame = -1;
        SaveService.DeleteProgress();
        hasProgress = false;
        ApplyHover();
        BeginNewGameChoice();
    }

    public void CancelNewGameConfirmation()
    {
        if (!confirmingNewGame)
        {
            return;
        }

        confirmingNewGame = false;
        confirmOpenedFrame = -1;
        confirmClosedFrame = Time.frameCount;
        hover = -1;
        ApplyHover();
        Sound(false);
    }

    private void OpenNewGameConfirmation()
    {
        confirmingNewGame = true;
        confirmOpenedFrame = Time.frameCount;
        hover = -1;
        dragging = -1;
        ApplyHover();
        Sound(true);
    }

    private void BeginNewGameChoice()
    {
        choosing = true;
        hover = -1;
        ApplyHover();
        Sound(false);
        StartCoroutine(FinishChoice(onNewGame));
    }

    private void ContinueGame()
    {
        if (!hasProgress || choosing || confirmingNewGame)
        {
            Sound(false);
            return;
        }

        choosing = true;
        hover = -1;
        ApplyHover();
        Sound(false);
        StartCoroutine(FinishChoice(onContinue));
    }

    private void OnGUI()
    {
        if (!opened || !confirmingNewGame || choosing || AdminPanel.IsOpen || SceneLoadingScreen.IsCoveringScreen)
        {
            return;
        }

        int previousDepth = GUI.depth;
        GUI.depth = -50;
        try
        {
            float s = UiTheme.Scale;
            UiTheme.Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.62f));

            float width = Mathf.Min(460f * s, Screen.width - 32f * s);
            float pad = 24f * s;
            float innerWidth = Mathf.Max(120f, width - pad * 2f);

            const string titleText = "Начать новую игру?";
            const string bodyText = "Все текущие сохранения будут удалены.\nНачать игру с самого начала?";

            GUIStyle titleStyle = UiTheme.Label(22f, UiTheme.Cream, FontStyle.Bold, TextAnchor.MiddleCenter);
            GUIStyle bodyStyle = UiTheme.Label(16f, UiTheme.Text, FontStyle.Normal, TextAnchor.MiddleCenter, wordWrap: true);

            float titleHeight = 32f * s;
            float bodyHeight = UiTheme.TextHeight(bodyStyle, bodyText, innerWidth);
            float buttonHeight = 38f * s;
            float gap = 12f * s;
            float panelHeight = pad + titleHeight + 10f * s + bodyHeight + 18f * s + buttonHeight + pad;

            Rect panelRect = new Rect(
                (Screen.width - width) * 0.5f,
                (Screen.height - panelHeight) * 0.5f,
                width,
                panelHeight);

            UiTheme.Frame(panelRect, UiTheme.Night, UiTheme.Frost);

            float y = panelRect.y + pad;
            GUI.Label(new Rect(panelRect.x + pad, y, innerWidth, titleHeight), titleText, titleStyle);
            y += titleHeight + 10f * s;

            GUI.Label(new Rect(panelRect.x + pad, y, innerWidth, bodyHeight), bodyText, bodyStyle);
            y += bodyHeight + 18f * s;

            float buttonWidth = (innerWidth - gap) * 0.5f;
            Rect confirmRect = new Rect(panelRect.x + pad, y, buttonWidth, buttonHeight);
            Rect cancelRect = new Rect(panelRect.x + pad + buttonWidth + gap, y, buttonWidth, buttonHeight);

            bool canClick = Time.frameCount > confirmOpenedFrame;
            bool confirmClicked = UiTheme.Button(confirmRect, "Подтвердить", 17f);
            bool cancelClicked = UiTheme.Button(cancelRect, "Отмена", 17f);

            if (canClick)
            {
                if (confirmClicked)
                {
                    ConfirmNewGame();
                }
                else if (cancelClicked)
                {
                    CancelNewGameConfirmation();
                }
            }
        }
        finally
        {
            GUI.depth = previousDepth;
        }
    }

    /// <summary>
    /// Дневник подменяется не в момент клика: страница ещё пару секунд остаётся
    /// открытой, и только потом модель меню уступает место обычному дневнику.
    /// </summary>
    private IEnumerator FinishChoice(Action next)
    {
        yield return new WaitForSecondsRealtime(ChoiceDelay);

        // Кадр уходит в чёрное ещё на открытой странице: подмена модели меню,
        // возврат HUD и смена сцены проходят уже под занавесом.
        yield return SceneLoadingScreen.Cover(ChoiceFadeDuration);

        choosing = false;
        Close();
        next?.Invoke();
    }

    private void OpenSettings()
    {
        if (onSettings || flipPending)
        {
            return;
        }

        Sound(true);
        onSettings = true;
        BeginFlip(true);
    }

    private void CloseSettings()
    {
        if (!onSettings || flipPending)
        {
            return;
        }

        Sound(true);
        onSettings = false;
        BeginFlip(false);
    }

    /// <summary>
    /// Переворот длится ровно столько, сколько сам клип: фиксация позы в конце
    /// должна совпадать с последним кадром клипа, иначе Animator успевает зайти
    /// в Idle и сбросить страницу и ползунки в позу модели.
    /// </summary>
    private void BeginFlip(bool toSettings)
    {
        flipPending = true;
        AnimationClip clip = toSettings ? settingsPose : menuPose;
        flipUntil = Time.unscaledTime + (clip != null && clip.length > 0f ? clip.length : FlipDuration);
        PlayFlip(toSettings ? "ToSettingsState" : "ToMenuState");
    }

    /// <summary>Выход из игры: в редакторе просто останавливает Play Mode.</summary>
    private void QuitGame()
    {
        Sound(false);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void EndFlip()
    {
        flipPending = false;
    }

    // ================= СТРАНИЦЫ =================

    private void SetMenuState()
    {
        FreezeAt(menuPose);
    }

    // Запускает клип перелистывания напрямую по состоянию контроллера.
    // Триггеры не используются: в контроллере переход идёт из Idle, а поза
    // покоя теперь держится выключенным Animator'ом.
    private void PlayFlip(string stateName)
    {
        if (animator == null)
        {
            return;
        }

        animator.enabled = true;
        animator.Play(stateName, 0, 0f);
        animator.Update(0f);
        // Нулевой кадр клипа уже вписал в точки ползунков запечённые координаты —
        // возвращаем их к текущей громкости ещё до отрисовки кадра.
        SyncSliderVisuals();
    }

    // Ставит модель в заданную позу и держит её, пока аниматор выключен.
    private void FreezeAt(AnimationClip clip)
    {
        if (animator != null)
        {
            animator.enabled = false;
            if (clip != null)
            {
                clip.SampleAnimation(gameObject, clip.length);
            }
        }

        // Клип перелистывания вписывает свои координаты точкам ползунков —
        // после остановки возвращаем их к текущей громкости.
        SyncSliderVisuals();
    }

    // Клипы перелистывания лежат в контроллере; их имена известны заранее.
    private void CachePoses()
    {
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            return;
        }

        AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
        for (int i = 0; i < clips.Length; i++)
        {
            AnimationClip clip = clips[i];
            if (clip == null)
            {
                continue;
            }

            if (clip.name == "TurnSettingsToMenu")
            {
                menuPose = clip;
            }
            else if (clip.name == "TurnMenuToSettings")
            {
                settingsPose = clip;
            }
        }
    }

    private void RefreshContinue()
    {
        ApplyHover();
    }

    private void ApplyHover()
    {
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i].Renderer != null)
            {
                // «Назад» подсвечивается только когда открыта страница настроек,
                // «Продолжить» — только когда есть сохранение.
                bool lit = i == hover && (i != 4 || onSettings) && (i != 1 || hasProgress);
                bool disabled = i == 1 && !hasProgress;
                rows[i].Renderer.material.color = disabled ? Disabled : (lit ? Accent : Ink);
            }
        }
    }

    // ================= МЫШЬ =================

    private static Vector2 PointerPosition()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            return Mouse.current.position.ReadValue();
        }
#endif
        return Input.mousePosition;
    }

    private static bool ClickDown()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
        return Input.GetMouseButtonDown(0);
#endif
    }

    private static bool ClickHeld()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.isPressed;
#else
        return Input.GetMouseButton(0);
#endif
    }

    private static bool PressedClick()
    {
        return ClickDown();
    }

    private static bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    private int Pick(Vector2 screen)
    {
        Ray ray = viewCamera.ScreenPointToRay(screen);
        for (int i = 0; i < rows.Length; i++)
        {
            // На каждой странице живут только её пункты: остальные физически
            // стоят с обратной стороны разворота и не должны ловить клики.
            bool pageRow = onSettings ? i == 4 : i < 4;
            if (!pageRow)
            {
                continue;
            }

            // Без сохранения «Продолжить» не ловит клики и не подсвечивается.
            if (i == 1 && !hasProgress)
            {
                continue;
            }

            if (rows[i].Collider != null && rows[i].Collider.Raycast(ray, out RaycastHit _, 100f))
            {
                return i;
            }
        }

        return -1;
    }

    private int PickSlider(Vector2 screen)
    {
        if (!onSettings || flipPending)
        {
            // Дорожки на странице настроек; пока она не открыта, клики по её
            // месту не должны цеплять ползунки.
            return -1;
        }

        if (NearTrack(screen, trackSound))
        {
            return 0;
        }

        if (NearTrack(screen, trackMusic))
        {
            return 1;
        }

        return -1;
    }

    // Дорожка тонкая, а точка мелкая: ловим курсор в широкой полосе вокруг
    // спроецированной дорожки, иначе мышью в ползунок почти не попасть.
    private bool NearTrack(Vector2 screen, BoxCollider track)
    {
        if (track == null)
        {
            return false;
        }

        Vector3 center = track.transform.TransformPoint(track.center);
        Vector3 axis = track.transform.right;
        float half = Mathf.Abs(track.size.x) * 0.5f * Mathf.Abs(track.transform.lossyScale.x);
        Vector3 a = viewCamera.WorldToScreenPoint(center - axis * half);
        Vector3 b = viewCamera.WorldToScreenPoint(center + axis * half);
        if (a.z <= 0f || b.z <= 0f)
        {
            return false;
        }

        Vector2 from = new Vector2(a.x, a.y);
        Vector2 to = new Vector2(b.x, b.y);
        Vector2 along = to - from;
        float lengthSq = along.sqrMagnitude;
        float t = lengthSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(screen - from, along) / lengthSq) : 0f;
        float distance = (screen - (from + along * t)).magnitude;

        float band = Mathf.Max(10f, Screen.height * 0.015f);
        return distance <= band;
    }

    private void DragSlider(Vector2 screen, int index)
    {
        BoxCollider track = index == 0 ? trackSound : trackMusic;
        if (track == null)
        {
            return;
        }

        Vector3 center = track.transform.TransformPoint(track.center);
        Vector3 axis = track.transform.right;
        float half = Mathf.Abs(track.size.x) * 0.5f * Mathf.Abs(track.transform.lossyScale.x);
        if (half <= 0.0001f)
        {
            return;
        }

        // Дорожка на экране почти горизонтальная, поэтому значение берём
        // только по горизонтали: вертикальный ход мыши ползунок не двигает.
        Vector3 zero = viewCamera.WorldToScreenPoint(center - axis * half);
        Vector3 one = viewCamera.WorldToScreenPoint(center + axis * half);
        float dx = one.x - zero.x;
        float dy = one.y - zero.y;

        float value;
        if (Mathf.Abs(dx) >= Mathf.Abs(dy))
        {
            value = dx != 0f ? (screen.x - zero.x) / dx : 0f;
        }
        else
        {
            // Страховка, если страницу развернули так, что дорожка встала
            // вертикально: тогда единственная ось — высота строки.
            value = dy != 0f ? (screen.y - zero.y) / dy : 0f;
        }

        SetVolume(index, Mathf.Clamp01(value));
    }

    // Значение ползунка идёт в AudioManager, а точка встаёт по нему.
    private void SetVolume(int index, float value)
    {
        value = Mathf.Clamp01(value);
        AudioManager audio = AudioManager.EnsureInstance();
        if (index == 0)
        {
            sound = value;
            audio.SetSfxVolume(value);
        }
        else
        {
            music = value;
            audio.SetMusicVolume(value);
        }

        PlaceKnob(index, value);
    }

    // Подтягивает поля к реальной громкости из AudioManager.
    private void SyncSliderVisuals()
    {
        AudioManager audio = AudioManager.EnsureInstance();
        sound = audio.SfxVolume;
        music = audio.MusicVolume;
        PlaceKnob(0, sound);
        PlaceKnob(1, music);
    }

    // Ставит точку на дорожку: вдоль оси — по значению, остальное не трогаем.
    private void PlaceKnob(int index, float value)
    {
        Transform knob = index == 0 ? sliderSound : sliderMusic;
        BoxCollider track = index == 0 ? trackSound : trackMusic;
        if (knob == null || track == null)
        {
            return;
        }

        Vector3 center = track.transform.TransformPoint(track.center);
        Vector3 axis = track.transform.right;
        float half = Mathf.Abs(track.size.x) * 0.5f * Mathf.Abs(track.transform.lossyScale.x);

        Vector3 offset = knob.position - center;
        Vector3 side = offset - axis * Vector3.Dot(offset, axis);
        knob.position = center + side + axis * ((Mathf.Clamp01(value) * 2f - 1f) * half);
    }

    // ================= ЗВУК =================

    // Громкость могли поменять в паузе или на радио — точки должны это показать.
    private void BindAudio()
    {
        audioManager = AudioManager.EnsureInstance();
        audioManager.SfxVolumeChanged += OnSfxChanged;
        audioManager.MusicVolumeChanged += OnMusicChanged;
    }

    private void UnbindAudio()
    {
        if (audioManager == null)
        {
            return;
        }

        audioManager.SfxVolumeChanged -= OnSfxChanged;
        audioManager.MusicVolumeChanged -= OnMusicChanged;
        audioManager = null;
    }

    private void OnSfxChanged(float value)
    {
        sound = value;
        PlaceKnob(0, value);
    }

    private void OnMusicChanged(float value)
    {
        music = value;
        PlaceKnob(1, value);
    }

    private static void Sound(bool click)
    {
        AudioManager audio = AudioManager.EnsureInstance();
        if (click)
        {
            audio.PlayUiClick();
        }
        else
        {
            audio.PlayUiBack();
        }
    }

    // ================= ПОИСК ЧАСТЕЙ =================

    private Transform Find(string path)
    {
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (string.Equals(child.name, path, StringComparison.OrdinalIgnoreCase))
            {
                return child;
            }

            if (path.Contains("/") && child.gameObject.name == path.Substring(path.LastIndexOf('/') + 1))
            {
                return child;
            }
        }

        return null;
    }

    private Renderer FindRenderer(string name)
    {
        Transform found = Find(name);
        return found != null ? found.GetComponent<Renderer>() : null;
    }

    private TextMesh FindText(string name)
    {
        Transform found = Find(name);
        return found != null ? found.GetComponent<TextMesh>() : null;
    }

    private BoxCollider MakeCollider(string name)
    {
        Transform found = Find(name);
        if (found == null)
        {
            return null;
        }

        Renderer renderer = found.GetComponent<Renderer>();
        BoxCollider collider = found.GetComponent<BoxCollider>();
        if (collider == null)
        {
            collider = found.gameObject.AddComponent<BoxCollider>();
        }

        if (renderer != null)
        {
            Bounds local = renderer.localBounds;
            collider.center = local.center;
            collider.size = local.size;
        }

        collider.isTrigger = true;
        return collider;
    }

    private BoxCollider MakeTrack(string name)
    {
        Transform found = Find(name);
        if (found == null)
        {
            return null;
        }

        BoxCollider collider = found.GetComponent<BoxCollider>();
        if (collider == null)
        {
            collider = found.gameObject.AddComponent<BoxCollider>();
        }

        // Полоска тонкая и длинная: коллайдер повторяет её в мировых единицах,
        // иначе соседняя дорожка перекрывает курсор.
        Renderer renderer = found.GetComponent<Renderer>();
        if (renderer != null)
        {
            Bounds world = renderer.bounds;
            Vector3 scale = found.lossyScale;
            collider.center = found.InverseTransformPoint(world.center);
            collider.size = new Vector3(
                Mathf.Abs(world.size.x / Mathf.Max(Mathf.Abs(scale.x), 0.0001f)),
                Mathf.Abs(0.03f / Mathf.Max(Mathf.Abs(scale.y), 0.0001f)),
                Mathf.Abs(0.02f / Mathf.Max(Mathf.Abs(scale.z), 0.0001f)));
        }

        collider.isTrigger = true;
        return collider;
    }
}
