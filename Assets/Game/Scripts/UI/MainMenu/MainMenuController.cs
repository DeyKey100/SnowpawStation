using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Главное меню игры Snowpaw Station.
/// Управляет переключением панелей, загрузкой сцены и выходом из приложения.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Snowpaw/UI/Main Menu Controller")]
public sealed class MainMenuController : MonoBehaviour
{
    [Header("Панели")]
    [SerializeField] private GameObject mainPanel;
    [SerializeField] private GameObject settingsPanel;

    [Header("Кнопки главного меню")]
    [SerializeField] private Button playButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button quitButton;

    [Header("Навигация")]
    [SerializeField] private EventSystem eventSystem;
    [SerializeField] private GameObject firstSelectedMain;
    [SerializeField] private GameObject firstSelectedSettings;

    [Header("Переходы")]
    [SerializeField] private SceneTransitionFade transitionFade;
    [SerializeField] private string gameplaySceneName = "StationMain";
    [SerializeField] private float sceneLoadDelay = 0.5f;

    [Header("Аудио")]
    [SerializeField] private AudioClip hoverSound;
    [SerializeField] private AudioClip clickSound;

    private AudioManager audioManager;
    private SettingsMenuController settingsMenu;
    private bool isLoadingScene;
    private bool subscribed;

    public bool IsLoadingScene => isLoadingScene;
    public bool IsSettingsOpen => settingsPanel != null && settingsPanel.activeSelf;

    private void Awake()
    {
        if (eventSystem == null)
        {
            eventSystem = FindFirstObjectByType<EventSystem>();
            if (eventSystem == null)
            {
                GameObject es = new GameObject("EventSystem");
                eventSystem = es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }
        }

        audioManager = AudioManager.EnsureInstance();
        settingsMenu = settingsPanel != null ? settingsPanel.GetComponent<SettingsMenuController>() : null;
        EnsureButtonReferences();
    }

    private void Start()
    {
        SubscribeButtonEvents();
        ShowPanel(mainPanel);
    }

    private void OnDisable()
    {
        UnsubscribeButtonEvents();

        // Отписываемся от событий наведения
        UnsubscribeHoverEvents();
    }

    private void EnsureButtonReferences()
    {
        if (playButton == null && mainPanel != null)
            playButton = FindButtonByName(mainPanel, "Play");

        if (settingsButton == null && mainPanel != null)
            settingsButton = FindButtonByName(mainPanel, "Settings");

        if (quitButton == null && mainPanel != null)
            quitButton = FindButtonByName(mainPanel, "Quit");
    }

    private Button FindButtonByName(GameObject parent, string namePart)
    {
        Button[] buttons = parent.GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
        {
            if (button.name.Contains(namePart))
                return button;
        }
        return null;
    }

    private void SubscribeButtonEvents()
    {
        if (subscribed) { return; }
        subscribed = true;

        if (playButton != null) playButton.onClick.AddListener(OnPlayClicked);
        if (settingsButton != null) settingsButton.onClick.AddListener(OnSettingsClicked);
        if (quitButton != null) quitButton.onClick.AddListener(OnQuitClicked);

        SubscribeHoverEvents();
    }

    private void UnsubscribeButtonEvents()
    {
        if (!subscribed) { return; }
        subscribed = false;

        if (playButton != null) playButton.onClick.RemoveListener(OnPlayClicked);
        if (settingsButton != null) settingsButton.onClick.RemoveListener(OnSettingsClicked);
        if (quitButton != null) quitButton.onClick.RemoveListener(OnQuitClicked);
    }

    private void SubscribeHoverEvents()
    {
        Button[] allButtons = GetComponentsInChildren<Button>(true);
        foreach (Button button in allButtons)
        {
            if (button.GetComponent<MenuButtonHover>() == null)
            {
                button.gameObject.AddComponent<MenuButtonHover>().Hovered += OnButtonHover;
            }
        }
    }

    private void UnsubscribeHoverEvents()
    {
        MenuButtonHover[] hovers = GetComponentsInChildren<MenuButtonHover>(true);
        foreach (MenuButtonHover hover in hovers)
        {
            hover.Hovered -= OnButtonHover;
        }
    }

    private void OnButtonHover(Button button)
    {
        if (audioManager != null && hoverSound != null && button != null && button.interactable)
        {
            audioManager.PlaySfx(hoverSound, Vector3.zero, 0.5f, 0f, 1f, true);
        }
    }

    /// <summary>Показывает указанную панель и скрывает остальные.</summary>
    public void ShowPanel(GameObject panel)
    {
        if (panel == null) return;

        if (mainPanel != null) mainPanel.SetActive(panel == mainPanel);
        if (settingsPanel != null) settingsPanel.SetActive(panel == settingsPanel);

        StartCoroutine(SetFirstSelectedDelayed(panel == mainPanel ? firstSelectedMain : GetSettingsFirstSelected()));
    }

    private IEnumerator SetFirstSelectedDelayed(GameObject firstSelected)
    {
        if (firstSelected == null) yield break;

        yield return null; // Ждем один кадр для активации UI

        if (eventSystem == null || !firstSelected.activeInHierarchy) yield break;

        eventSystem.SetSelectedGameObject(null);
        eventSystem.SetSelectedGameObject(firstSelected);
    }

    private GameObject GetSettingsFirstSelected()
    {
        if (firstSelectedSettings != null) { return firstSelectedSettings; }
        return settingsMenu != null ? settingsMenu.FirstSelectedElement : null;
    }

    /// <summary>Обработчик кнопки "Играть".</summary>
    public void OnPlayClicked()
    {
        if (isLoadingScene) return;

        isLoadingScene = true;
        PlayClickSound();

        if (playButton != null) { playButton.interactable = false; }
        if (settingsButton != null) { settingsButton.interactable = false; }
        if (quitButton != null) { quitButton.interactable = false; }

        // Запускаем переход и загрузку сцены
        if (transitionFade != null)
        {
            StartCoroutine(LoadGameplaySceneWithTransition());
        }
        else
        {
            SceneManager.LoadScene(gameplaySceneName);
        }
    }

    private IEnumerator LoadGameplaySceneWithTransition()
    {
        // Запускаем затемнение
        transitionFade.FadeOut();

        // Ждём завершения затемнения
        yield return new WaitForSecondsRealtime(sceneLoadDelay);

        // Загружаем сцену
        SceneManager.LoadScene(gameplaySceneName);
    }

    /// <summary>Обработчик кнопки "Настройки".</summary>
    public void OnSettingsClicked()
    {
        if (isLoadingScene) return;

        AudioManager.EnsureInstance().PlayUiSelect();
        ShowPanel(settingsPanel);
    }

    /// <summary>Обработчик кнопки "Выход".</summary>
    public void OnQuitClicked()
    {
        if (isLoadingScene) return;

        PlayClickSound();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    /// <summary>Возврат в главное меню из настроек.</summary>
    public void ReturnToMainMenu()
    {
        ShowPanel(mainPanel);
        AudioManager.EnsureInstance().PlayUiBack();
    }

    private void PlayClickSound()
    {
        if (audioManager == null) { audioManager = AudioManager.EnsureInstance(); }

        if (audioManager != null && clickSound != null)
        {
            audioManager.PlaySfx(clickSound, Vector3.zero, 0.8f, 0f, 1f, true);
        }
        else if (audioManager != null)
        {
            audioManager.PlayUiClick();
        }
    }

    /// <summary>Escape (и «Назад» на геймпаде) из настроек возвращает в главное меню.</summary>
    private void Update()
    {
        if (isLoadingScene) { return; }

        if (IsSettingsOpen && IsCancelPressedThisFrame())
        {
            ReturnToMainMenu();
        }
    }

    private static bool IsCancelPressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { return true; }

        Gamepad pad = Gamepad.current;
        return pad != null && pad.buttonEast.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }
}
