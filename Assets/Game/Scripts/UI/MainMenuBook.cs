using System;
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
    private static readonly Color Ink = new Color(0.231f, 0.290f, 0.271f);
    private static readonly Color Accent = new Color(0.659f, 0.251f, 0.180f);
    private static readonly Color Disabled = new Color(0.35f, 0.33f, 0.28f);

    /// <summary>Длина клипов перелистывания (TurnMenuToSettings / TurnSettingsToMenu).</summary>
    private const float FlipDuration = 2f;

    [SerializeField] private Animator animator;
    [SerializeField] private Transform leaf;

    private Action onNewGame;
    private Action onContinue;

    private AnimationClip menuPose;
    private AnimationClip settingsPose;

    private readonly Row[] rows = new Row[4];
    private Renderer startRenderer;
    private Renderer continueRenderer;
    private Renderer settingsRenderer;
    private Renderer backRenderer;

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
        backRenderer = FindRenderer("Настройки_2");

        startText = FindText("Начать игру");
        continueText = FindText("Продолжить");

        sliderSound = Find("Точка звуки");
        sliderMusic = Find("Точка музыка");
        trackSound = MakeTrack("Шкала звуки");
        trackMusic = MakeTrack("Шкала музыка");

        BuildRows();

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

    private void BuildRows()
    {
        rows[0] = new Row { Path = "Начать игру", Renderer = startRenderer, Collider = MakeCollider("Начать игру"), Action = StartGame };
        rows[1] = new Row { Path = "Продолжить", Renderer = continueRenderer, Collider = MakeCollider("Продолжить"), Action = ContinueGame };
        rows[2] = new Row { Path = "Настройки", Renderer = settingsRenderer, Collider = MakeCollider("Настройки"), Action = OpenSettings };
        rows[3] = new Row { Path = "Настройки_2", Renderer = backRenderer, Collider = MakeCollider("Настройки_2"), Action = CloseSettings };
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
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        opened = true;
        hover = -1;
        dragging = -1;
        onSettings = false;

        SetModelVisible(true);
        SetNotebookVisible(false);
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
        hover = -1;
        dragging = -1;
        EnsureMenuLight(false);
        ApplyHover();

        // Игра началась: меню уходит с тумбы, на его месте снова обычный дневник,
        // а кадр возвращается к обычной крупности пикселя.
        SetModelVisible(false);
        SetNotebookVisible(true);
        PsxPixelSize.Apply(PsxPixelSize.Game);

        Cursor.lockState = previousLock;
        Cursor.visible = previousVisible;
    }

    private void OnDestroy()
    {
        UnbindAudio();

        // Ассет рендерера общий: не оставляем в нём крупный пиксель меню.
        PsxPixelSize.Apply(PsxPixelSize.Game);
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
        if (!opened || viewCamera == null)
        {
            return;
        }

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

        if (PressedEscape() && onSettings)
        {
            CloseSettings();
        }

        // Клипы перелистывания не несут событий, поэтому конец переворота
        // отсчитывается по времени, а не по анимации.
        if (flipPending && Time.unscaledTime >= flipUntil)
        {
            flipPending = false;
            // Последний кадр клипа фиксируем вручную: переход в Idle при
            // скорости 0 не тикает, а при скорости 1 сбрасывает страницу.
            FreezeAt(onSettings ? settingsPose : menuPose);
        }
    }

    // ================= ДЕЙСТВИЯ =================

    private void StartGame()
    {
        Sound(false);
        Close();
        onNewGame?.Invoke();
    }

    private void ContinueGame()
    {
        if (!hasProgress)
        {
            Sound(false);
            return;
        }

        Sound(false);
        Close();
        onContinue?.Invoke();
    }

    private void OpenSettings()
    {
        if (onSettings || flipPending)
        {
            return;
        }

        Sound(true);
        onSettings = true;
        flipPending = true;
        flipUntil = Time.unscaledTime + FlipDuration;
        PlayFlip("ToSettingsState");
    }

    private void CloseSettings()
    {
        if (!onSettings || flipPending)
        {
            return;
        }

        Sound(true);
        onSettings = false;
        flipPending = true;
        flipUntil = Time.unscaledTime + FlipDuration;
        PlayFlip("ToMenuState");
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
    }

    // Ставит модель в заданную позу и держит её, пока аниматор выключен.
    private void FreezeAt(AnimationClip clip)
    {
        if (animator == null)
        {
            return;
        }

        animator.enabled = false;
        if (clip != null)
        {
            clip.SampleAnimation(gameObject, clip.length);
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
        if (continueRenderer == null)
        {
            return;
        }

        continueRenderer.material.color = hasProgress ? Ink : Disabled;
    }

    private void ApplyHover()
    {
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i].Renderer != null)
            {
                rows[i].Renderer.material.color = i == hover && (i != 3 || onSettings) ? Accent : Ink;
            }
        }

        if (continueRenderer != null && !hasProgress)
        {
            continueRenderer.material.color = Disabled;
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

    private static bool PressedEscape()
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
            bool pageRow = onSettings ? i == 3 : i < 3;
            if (!pageRow)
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

        Ray ray = viewCamera.ScreenPointToRay(screen);
        if (trackSound != null && Hits(ray, trackSound, sliderSound))
        {
            return 0;
        }

        if (trackMusic != null && Hits(ray, trackMusic, sliderMusic))
        {
            return 1;
        }

        return -1;
    }

    private static bool Hits(Ray ray, BoxCollider track, Transform knob)
    {
        if (track.Raycast(ray, out RaycastHit _, 100f))
        {
            return true;
        }

        if (knob == null)
        {
            return false;
        }

        // Точка может выезжать за полоску — ловим и её.
        Collider knobCollider = knob.GetComponent<Collider>();
        return knobCollider != null && knobCollider.Raycast(ray, out RaycastHit _, 100f);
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
