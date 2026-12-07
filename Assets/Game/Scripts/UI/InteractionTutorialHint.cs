using StarterAssets;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Одноразовая стартовая подсказка, запускаемая только новой игрой из меню.</summary>
[DisallowMultipleComponent]
public sealed class InteractionTutorialHint : MonoBehaviour
{
    private const string Message = "Используйте 'E' для взаимодействия с объектами";
    private const float ShowDelay = 1f;
    private const float ShowDuration = 6f;
    private const float FadeDuration = 0.25f;

    private bool armed;
    private bool firstMovement;
    private float delayElapsed;
    private float visibleElapsed;
    private CharacterController player;
    private StarterAssetsInputs input;
    private Vector3 previousPosition;

    /// <summary>Вызывается при каждой новой игре; продолжение сохранения подсказку не запускает.</summary>
    public void BeginNewGame()
    {
        armed = true;
        firstMovement = false;
        delayElapsed = 0f;
        visibleElapsed = 0f;
        player = null;
        input = null;
    }

    private bool CanShow => Application.isFocused && Time.timeScale > 0f &&
        SceneManager.GetActiveScene().name == GameBoot.FirstScene &&
        !SceneLoadingScreen.IsCoveringScreen && !MainMenuUI.IsOpen &&
        !PlayerControlLock.IsMoveLocked && !IntroCutscene.IsPlaying;

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        armed = false;
        player = null;
        input = null;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        player = null;
        input = null;
        if (scene.name != GameBoot.FirstScene)
        {
            // Не переносим стартовое обучение в интерьеры или обратно в меню.
            armed = false;
        }
        else if (armed)
        {
            // sceneLoaded вызывается до первого Update контроллера: первый шаг не теряется.
            BindPlayer();
        }
    }

    private void BindPlayer()
    {
        GameObject target = GameObject.FindGameObjectWithTag("Player");
        if (target == null || target.scene.name != GameBoot.FirstScene) return;
        player = target.GetComponent<CharacterController>();
        input = target.GetComponent<StarterAssetsInputs>();
        if (player != null) previousPosition = player.transform.position;
    }

    private void LateUpdate()
    {
        if (!armed) return;
        if (!CanShow)
        {
            // Пауза, загрузка и сценки не считаются ходьбой и не расходуют время чтения.
            if (player != null) previousPosition = player.transform.position;
            return;
        }

        if (firstMovement)
        {
            if (delayElapsed < ShowDelay)
            {
                delayElapsed += Time.deltaTime;
            }
            else
            {
                visibleElapsed += Time.deltaTime;
                if (visibleElapsed >= ShowDuration) armed = false;
            }
            return;
        }

        if (player == null)
        {
            BindPlayer();
            return;
        }

        Vector3 delta = player.transform.position - previousPosition;
        previousPosition = player.transform.position;
        Vector3 horizontal = Vector3.ProjectOnPlane(delta, Vector3.up);
        // Одного нажатия недостаточно: ждём настоящего шага, исключая спавн и телепорт.
        if (player.enabled && player.isGrounded && input != null &&
            input.move.sqrMagnitude > 0.01f && horizontal.sqrMagnitude > 0.000001f &&
            delta.sqrMagnitude < 4f)
        {
            firstMovement = true;
        }
    }

    private void OnGUI()
    {
        if (!armed || !firstMovement || delayElapsed < ShowDelay || !CanShow) return;

        float alpha = Mathf.Min(Mathf.Clamp01(visibleElapsed / FadeDuration),
            Mathf.Clamp01((ShowDuration - visibleElapsed) / FadeDuration));
        float s = UiTheme.Scale;
        Rect safeArea = Screen.safeArea;
        float margin = 20f * s;
        float pad = 14f * s;
        float width = Mathf.Min(360f * s, safeArea.width - margin * 2f);
        if (width <= pad * 2f) return;

        GUIStyle text = UiTheme.Label(18f, UiTheme.White, FontStyle.Normal,
            TextAnchor.MiddleLeft, wordWrap: true);
        float height = UiTheme.TextHeight(text, Message, width - pad * 2f) + pad * 2f;
        float top = Screen.height - safeArea.yMax + margin;
        Rect panel = new Rect(safeArea.xMax - margin - width,
            top - (1f - alpha) * 8f * s, width, height);

        Color previousColor = GUI.color;
        GUI.color = new Color(previousColor.r, previousColor.g, previousColor.b, previousColor.a * alpha);
        UiTheme.Fill(panel, UiTheme.Scrim);
        GUI.Label(new Rect(panel.x + pad, panel.y + pad, width - pad * 2f, height - pad * 2f), Message, text);
        GUI.color = previousColor;
    }
}
