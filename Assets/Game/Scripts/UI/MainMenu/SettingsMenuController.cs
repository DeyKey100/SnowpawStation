using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Контроллер панели настроек главного меню: звук, полноэкранный режим, разрешение и кнопки панели.
/// Панелью управляет <see cref="MainMenuController"/>: любое закрытие идёт через него,
/// иначе панель выключает сама себя и главное меню остаётся скрытым.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Snowpaw/UI/Settings Menu Controller")]
public sealed class SettingsMenuController : MonoBehaviour
{
    [Header("Звук")]
    [SerializeField] private Slider musicVolumeSlider;
    [SerializeField] private Slider sfxVolumeSlider;
    [SerializeField] private MenuToggleRow musicToggle;

    [Header("Графика")]
    [SerializeField] private TMP_Dropdown resolutionDropdown;
    [SerializeField] private MenuToggleRow fullscreenToggle;

    [Header("Кнопки")]
    [SerializeField] private Button backButton;
    [SerializeField] private Button applyButton;
    [SerializeField] private Button resetButton;

    [Header("Навигация")]
    [SerializeField] private GameObject firstSelectedElement;

    [Header("Ссылки")]
    [SerializeField] private MainMenuController mainMenu;

    private AudioManager audioManager;
    private Resolution[] availableResolutions;
    private int pendingResolutionIndex;
    private bool isInitializing;

    /// <summary>Первый элемент, который выделяется при показе панели.</summary>
    public GameObject FirstSelectedElement => firstSelectedElement != null
        ? firstSelectedElement
        : (musicVolumeSlider != null ? musicVolumeSlider.gameObject : null);

    private void Awake()
    {
        if (mainMenu == null) { mainMenu = GetComponentInParent<MainMenuController>(); }
        if (mainMenu == null) { mainMenu = FindFirstObjectByType<MainMenuController>(); }

        BuildResolutionOptions();
    }

    private void OnEnable()
    {
        Subscribe();
    }

    private void OnDisable() => Unsubscribe();

    private void OnDestroy() => Unsubscribe();


    private void Subscribe()
    {
        Unsubscribe();

        audioManager = AudioManager.EnsureInstance();
        if (audioManager == null)
        {
            Debug.LogError("[SettingsMenu] AudioManager is null after EnsureInstance!");
            return;
        }

        Debug.Log($"[SettingsMenu] Subscribing to AudioManager. IsReady: {audioManager.IsReady}, MusicVol: {audioManager.MusicVolume}, SfxVol: {audioManager.SfxVolume}");

        // Подписываемся на события AudioManager
        audioManager.MusicVolumeChanged += OnAudioMusicVolumeChanged;
        audioManager.SfxVolumeChanged += OnAudioSfxVolumeChanged;
        audioManager.MusicEnabledChanged += OnAudioMusicEnabledChanged;
        audioManager.Ready += Synchronize;

        // Подписываемся на события UI элементов
        if (musicVolumeSlider != null)
        {
            musicVolumeSlider.onValueChanged.AddListener(OnMusicVolumeChanged);
            Debug.Log($"[SettingsMenu] Music slider subscribed. Value: {musicVolumeSlider.value}, Interactable: {musicVolumeSlider.interactable}");
        }
        if (sfxVolumeSlider != null)
        {
            sfxVolumeSlider.onValueChanged.AddListener(OnSfxVolumeChanged);
            Debug.Log($"[SettingsMenu] SFX slider subscribed. Value: {sfxVolumeSlider.value}, Interactable: {sfxVolumeSlider.interactable}");
        }
        if (musicToggle != null) { musicToggle.Clicked += OnMusicToggleClicked; }
        if (fullscreenToggle != null) { fullscreenToggle.Clicked += OnFullscreenClicked; }
        if (resolutionDropdown != null) { resolutionDropdown.onValueChanged.AddListener(OnResolutionChanged); }

        if (backButton != null) { backButton.onClick.AddListener(Close); }
        if (applyButton != null) { applyButton.onClick.AddListener(ApplyChanges); }
        if (resetButton != null) { resetButton.onClick.AddListener(ResetToDefaults); }

        // Синхронизируем текущие значения
        Synchronize();
    }

    private void Unsubscribe()
    {
        if (musicVolumeSlider != null) { musicVolumeSlider.onValueChanged.RemoveListener(OnMusicVolumeChanged); }
        if (sfxVolumeSlider != null) { sfxVolumeSlider.onValueChanged.RemoveListener(OnSfxVolumeChanged); }
        if (musicToggle != null) { musicToggle.Clicked -= OnMusicToggleClicked; }
        if (fullscreenToggle != null) { fullscreenToggle.Clicked -= OnFullscreenClicked; }
        if (resolutionDropdown != null) { resolutionDropdown.onValueChanged.RemoveListener(OnResolutionChanged); }

        if (backButton != null) { backButton.onClick.RemoveListener(Close); }
        if (applyButton != null) { applyButton.onClick.RemoveListener(ApplyChanges); }
        if (resetButton != null) { resetButton.onClick.RemoveListener(ResetToDefaults); }

        if (audioManager != null)
        {
            audioManager.MusicVolumeChanged -= OnAudioMusicVolumeChanged;
            audioManager.SfxVolumeChanged -= OnAudioSfxVolumeChanged;
            audioManager.MusicEnabledChanged -= OnAudioMusicEnabledChanged;
            audioManager.Ready -= Synchronize;
        }
    }

    /// <summary>Закрывает панель и возвращает главное меню.</summary>
    public void Close()
    {
        if (mainMenu != null)
        {
            mainMenu.ReturnToMainMenu();
            return;
        }

        // Без основного контроллера панель закрываем сами, но не трогаем родителя.
        gameObject.SetActive(false);
    }

    /// <summary>Применяет выбранное разрешение и сохраняет настройки.</summary>
    public void ApplyChanges()
    {
        ApplyResolution();
        SaveSettings();
        audioManager.PlayUiClick();
    }

    /// <summary>Сбрасывает настройки к значениям по умолчанию.</summary>
    public void ResetToDefaults()
    {
        isInitializing = true;

        audioManager.SetSfxVolume(1f);
        audioManager.SetMusicVolume(0.5f);
        audioManager.SetMusicEnabled(true);

        if (fullscreenToggle != null) { fullscreenToggle.SetIsOnWithoutNotify(true); }
        pendingResolutionIndex = FindCurrentResolutionIndex();
        if (resolutionDropdown != null) { resolutionDropdown.SetValueWithoutNotify(pendingResolutionIndex); }

        isInitializing = false;

        audioManager.PlayUiClick();
        SaveSettings();
    }

    private void BuildResolutionOptions()
    {
        if (resolutionDropdown == null) { return; }

        availableResolutions = Screen.resolutions;
        var options = new System.Collections.Generic.List<string>(availableResolutions.Length);
        for (int i = 0; i < availableResolutions.Length; i++)
        {
            options.Add($"{availableResolutions[i].width} × {availableResolutions[i].height}");
        }

        if (options.Count == 0)
        {
            options.Add($"{Screen.width} × {Screen.height}");
            availableResolutions = new[] { new Resolution { width = Screen.width, height = Screen.height } };
        }

        resolutionDropdown.ClearOptions();
        resolutionDropdown.AddOptions(options);
    }

    /// <summary>Синхронизирует UI элементы с текущими значениями AudioManager.</summary>
    public void Synchronize()
    {
        if (this == null || !isActiveAndEnabled)
        {
            Debug.Log("[SettingsMenu] Synchronize skipped - component not active");
            return;
        }

        isInitializing = true;

        AudioManager audio = audioManager;
        if (audio == null) { audio = AudioManager.EnsureInstance(); }
        if (audio == null)
        {
            Debug.LogError("[SettingsMenu] AudioManager is null in Synchronize!");
            isInitializing = false;
            return;
        }

        if (!audio.IsReady)
        {
            Debug.LogWarning($"[SettingsMenu] AudioManager not ready yet. IsReady: {audio.IsReady}");
            isInitializing = false;
            return;
        }

        Debug.Log($"[SettingsMenu] Synchronizing - Music: {audio.MusicVolume}, SFX: {audio.SfxVolume}, MusicEnabled: {audio.IsMusicEnabled}");

        // Устанавливаем значения без вызова событий
        SetSliderWithoutNotify(musicVolumeSlider, audio.MusicVolume);
        SetSliderWithoutNotify(sfxVolumeSlider, audio.SfxVolume);
        if (musicToggle != null) { musicToggle.SetIsOnWithoutNotify(audio.IsMusicEnabled); }

        // Проверим значения после установки
        if (musicVolumeSlider != null)
        {
            Debug.Log($"[SettingsMenu] Music slider after sync: {musicVolumeSlider.value} (normalized: {Mathf.InverseLerp(musicVolumeSlider.minValue, musicVolumeSlider.maxValue, musicVolumeSlider.value)})");
        }
        if (sfxVolumeSlider != null)
        {
            Debug.Log($"[SettingsMenu] SFX slider after sync: {sfxVolumeSlider.value} (normalized: {Mathf.InverseLerp(sfxVolumeSlider.minValue, sfxVolumeSlider.maxValue, sfxVolumeSlider.value)})");
        }

        // Графические настройки
        if (fullscreenToggle != null) { fullscreenToggle.SetIsOnWithoutNotify(Screen.fullScreen); }

        pendingResolutionIndex = FindCurrentResolutionIndex();
        if (resolutionDropdown != null)
        {
            resolutionDropdown.SetValueWithoutNotify(pendingResolutionIndex);
            resolutionDropdown.RefreshShownValue();
        }

        isInitializing = false;
        Debug.Log("[SettingsMenu] Synchronize completed");
    }

    private int FindCurrentResolutionIndex()
    {
        if (availableResolutions == null || availableResolutions.Length == 0) { return 0; }

        Resolution current = Screen.currentResolution;
        for (int i = 0; i < availableResolutions.Length; i++)
        {
            if (availableResolutions[i].width == current.width && availableResolutions[i].height == current.height)
            {
                return i;
            }
        }

        return 0;
    }

    private static void SetSliderWithoutNotify(Slider slider, float value)
    {
        if (slider != null) { slider.SetValueWithoutNotify(Mathf.Lerp(slider.minValue, slider.maxValue, value)); }
    }

    private static float ToVolume(Slider slider)
    {
        return slider != null ? Mathf.Clamp01(Mathf.InverseLerp(slider.minValue, slider.maxValue, slider.value)) : 0f;
    }

    private void OnMusicVolumeChanged(float value)
    {
        if (isInitializing)
        {
            Debug.Log("[SettingsMenu] OnMusicVolumeChanged ignored - initializing");
            return;
        }

        Debug.Log($"[SettingsMenu] OnMusicVolumeChanged: {value}, normalized: {ToVolume(musicVolumeSlider)}");

        if (audioManager != null)
        {
            float normalizedVolume = ToVolume(musicVolumeSlider);
            Debug.Log($"[SettingsMenu] Setting music volume to: {normalizedVolume}");
            audioManager.SetMusicVolume(normalizedVolume);
            audioManager.PlayUiSelect();
        }
        else
        {
            Debug.LogError("[SettingsMenu] AudioManager is null in OnMusicVolumeChanged!");
        }
    }

    private void OnSfxVolumeChanged(float value)
    {
        if (isInitializing)
        {
            Debug.Log("[SettingsMenu] OnSfxVolumeChanged ignored - initializing");
            return;
        }

        Debug.Log($"[SettingsMenu] OnSfxVolumeChanged: {value}, normalized: {ToVolume(sfxVolumeSlider)}");

        if (audioManager != null)
        {
            float normalizedVolume = ToVolume(sfxVolumeSlider);
            Debug.Log($"[SettingsMenu] Setting SFX volume to: {normalizedVolume}");
            audioManager.SetSfxVolume(normalizedVolume);
            audioManager.PlayUiSelect();
        }
        else
        {
            Debug.LogError("[SettingsMenu] AudioManager is null in OnSfxVolumeChanged!");
        }
    }

    private void OnMusicToggleClicked()
    {
        if (isInitializing || musicToggle == null) { return; }

        audioManager.SetMusicEnabled(musicToggle.IsOn);
        audioManager.PlayUiSelect();
    }

    private void OnFullscreenClicked()
    {
        if (isInitializing || fullscreenToggle == null) { return; }

        // Применяем полноэкранный режим немедленно
        bool fullscreen = fullscreenToggle.IsOn;
        if (Screen.fullScreen != fullscreen)
        {
            Screen.fullScreen = fullscreen;
            SaveSettings();
        }

        audioManager.PlayUiSelect();
    }

    private void OnResolutionChanged(int index)
    {
        if (isInitializing) { return; }

        pendingResolutionIndex = index;
        // Применяем разрешение немедленно, как это делают большинство игр
        ApplyResolution();
        SaveSettings();
        audioManager.PlayUiSelect();
    }

    private void OnAudioMusicVolumeChanged(float value)
    {
        SetSliderWithoutNotify(musicVolumeSlider, value);
    }

    private void OnAudioSfxVolumeChanged(float value)
    {
        SetSliderWithoutNotify(sfxVolumeSlider, value);
    }

    private void OnAudioMusicEnabledChanged(bool value)
    {
        if (musicToggle != null) { musicToggle.SetIsOnWithoutNotify(value); }
    }

    private void ApplyResolution()
    {
        if (availableResolutions == null || pendingResolutionIndex < 0 || pendingResolutionIndex >= availableResolutions.Length)
        {
            return;
        }

        Resolution resolution = availableResolutions[pendingResolutionIndex];
        bool fullscreen = fullscreenToggle == null || fullscreenToggle.IsOn;
        if (Screen.width == resolution.width && Screen.height == resolution.height && Screen.fullScreen == fullscreen)
        {
            return;
        }

        Screen.SetResolution(resolution.width, resolution.height, fullscreen);
    }

    private void SaveSettings()
    {
        CameraControlSettings.Save();

        PlayerPrefs.SetInt("Settings.Graphics.Fullscreen", fullscreenToggle == null || fullscreenToggle.IsOn ? 1 : 0);
        PlayerPrefs.SetInt("Settings.Graphics.Resolution", pendingResolutionIndex);
        PlayerPrefs.Save();

        // Также сохраняем звуковые настройки через AudioManager
        if (audioManager != null)
        {
            audioManager.SavePreferences();
        }
    }
}
