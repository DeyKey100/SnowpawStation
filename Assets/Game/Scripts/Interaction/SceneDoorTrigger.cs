using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Проход у двери: игрок приближается — над дверью появляется табличка,
/// по нажатию E грузится целевая сцена (через чёрный экран загрузки).
/// Работает по расстоянию, без луча-прицела, поэтому не конфликтует с PlayerInteraction.
///
/// E — клавиша общая с диалогом и предметами, поэтому порядок явный:
/// диалог (−200) → предметы (0) → дверь (100). Дверь замыкает очередь и последней
/// может забрать нажатие, а если его уже разобрали выше, молчит: без этого E,
/// которым закрывали реплику, в том же кадре уводило в другую сцену.
/// </summary>
[DefaultExecutionOrder(100)]
public class SceneDoorTrigger : MonoBehaviour
{
    /// <summary>Все двери в сцене: PlayerInteraction уступает им [E], если дверь ближе.</summary>
    private static readonly System.Collections.Generic.List<SceneDoorTrigger> doors =
        new System.Collections.Generic.List<SceneDoorTrigger>();

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        doors.Clear();
    }
    [Header("Text")]
    [SerializeField] private string promptText = "войти";
    [SerializeField] private float plateWorldOffsetY = 0.35f;

    [Header("Target scene")]
    [SerializeField] private string targetSceneName = "";
    [SerializeField] private bool movePlayerToSpawn = false;
    [SerializeField] private Vector3 spawnPosition = Vector3.zero;
    [SerializeField] private float spawnYaw = 0f;

    [Header("Camera")]
    [SerializeField, Tooltip("Необязательный пресет ракурса камеры для целевой сцены. Пусто — стандартная камера сцены.")]
    private CameraZonePreset cameraPreset = null;

    [Header("Proximity")]
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private float activateDistance = 2.2f;
    [SerializeField] private float maxVerticalDifference = 3f;
    [SerializeField] private float inputLockDuration = 0.35f;

    // Сколько помним нажатие E, если дверь в этот момент занята. Игрок жмёт кнопку
    // один раз, а дверь откроется, как только отпустит замок или заставка.
    [SerializeField] private float pressBufferDuration = 0.45f;

    private Transform playerTransform;
    private Camera viewCamera;
    private bool playerInRange;
    private float inputUnlockTime;
    private float pressBufferUntil;
    private Texture2D plateBackground;

    public bool PlayerInRange => playerInRange;

    /// <summary>Открытка Котова ещё лежит на пороге — дверь не активна.</summary>
    private bool LetterWaitingOnDoorstep
    {
        get
        {
            KotovVisit kotov = StoryDirector.Instance != null ? StoryDirector.Instance.Kotov : null;
            return targetSceneName == "GasStationInterior" && kotov != null && kotov.IsLetterWaiting;
        }
    }

    private void Awake()
    {
        plateBackground = MakeSolidTexture(new Color(0.02f, 0.03f, 0.04f, 0.82f));
        inputUnlockTime = Time.unscaledTime + inputLockDuration;
        doors.Add(this);
    }

    private void OnEnable()
    {
        if (!doors.Contains(this))
        {
            doors.Add(this);
        }
    }

    private void OnDisable()
    {
        doors.Remove(this);
    }

    /// <summary>Ближайшая к игроку дверь в радиусе (или null).</summary>
    public static SceneDoorTrigger NearestInRange(Vector3 playerPosition, out float distance)
    {
        SceneDoorTrigger nearest = null;
        distance = float.MaxValue;

        for (int i = doors.Count - 1; i >= 0; i--)
        {
            SceneDoorTrigger door = doors[i];
            if (door == null)
            {
                doors.RemoveAt(i);
                continue;
            }

            if (!door.playerInRange)
            {
                continue;
            }

            Vector3 delta = playerPosition - door.transform.position;
            float horizontal = new Vector2(delta.x, delta.z).magnitude;
            if (horizontal < distance)
            {
                nearest = door;
                distance = horizontal;
            }
        }

        return nearest;
    }

    private void OnDestroy()
    {
        doors.Remove(this);

        if (plateBackground != null)
        {
            Destroy(plateBackground);
        }
    }

    private void Update()
    {
        RefreshPlayer();
        RefreshCamera();

        if (playerTransform == null)
        {
            playerInRange = false;
            pressBufferUntil = 0f;
            return;
        }

        Vector3 delta = playerTransform.position - transform.position;
        float horizontalDistance = new Vector2(delta.x, delta.z).magnitude;
        playerInRange = horizontalDistance <= activateDistance &&
                        Mathf.Abs(delta.y) <= maxVerticalDifference;

        if (!playerInRange)
        {
            // Нажатие вне зоны не копим: иначе E, нажатое по дороге, открывало бы
            // дверь в момент, когда игрок просто подошёл.
            pressBufferUntil = 0f;
            return;
        }

        // Коротко запоминаем нажатие: дверь может быть занята замком мини-игры,
        // заставкой загрузки или стартовым анлоком, и тогда E терялось — игроку
        // приходилось жать повторно или отходить и подходить снова.
        if (InteractPressed())
        {
            pressBufferUntil = Time.unscaledTime + pressBufferDuration;
        }

        if (pressBufferUntil <= 0f || Time.unscaledTime > pressBufferUntil)
        {
            return;
        }

        // Диалог важнее двери: пока окно открыто, E листает реплики и не уводит в сцену.
        // Проверяем сам факт диалога, а не только InteractionLock: замок снимается
        // отложенно, и в кадре закрытия окна дверь успевала сработать. Сюда же
        // IsConsumed — нажатие уже разобрал предмет под ногами.
        if (DialogueManager.IsActive || InputPriority.IsConsumed)
        {
            pressBufferUntil = 0f;
            return;
        }

        ProximityInteractable focused = PlayerInteraction.Focused;
        if (focused != null &&
            (!focused.TryGetRange(playerTransform.position, out float markerDistance) ||
             markerDistance < horizontalDistance))
        {
            pressBufferUntil = 0f;
            return;
        }

        // Открытка ещё не подобрана — дверь не открывается.
        if (LetterWaitingOnDoorstep || (focused != null && focused.ResolveTarget() is KotovInteractable))
        {
            pressBufferUntil = 0f;
            return;
        }

        // Дверь занята не по воле игрока: нажатие не сбрасываем — сработает,
        // как только дверь освободится (в пределах буфера).
        if (Time.unscaledTime < inputUnlockTime ||
            SceneLoadingScreen.IsLoading || SceneLoadingScreen.IsCoveringScreen ||
            InteractionLock.IsLocked)
        {
            return;
        }

        if (!InputPriority.TryConsume())
        {
            return;
        }

        pressBufferUntil = 0f;

        if (movePlayerToSpawn)
        {
            SceneLoadingScreen.Load(targetSceneName, spawnPosition, spawnYaw, cameraPreset);
        }
        else
        {
            SceneLoadingScreen.Load(targetSceneName, cameraPreset);
        }
    }

    private void RefreshPlayer()
    {
        if (playerTransform != null && playerTransform.gameObject.activeInHierarchy)
        {
            return;
        }

        GameObject playerObject = GameObject.FindGameObjectWithTag(playerTag);
        playerTransform = playerObject != null ? playerObject.transform : null;
    }

    private void RefreshCamera()
    {
        if (viewCamera == null)
        {
            viewCamera = Camera.main;
        }
    }

    private bool InteractPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.E);
#endif
    }

    private void OnGUI()
    {
        // Плашка висит только на двери, которая сейчас действительно сработает:
        // в загрузке/показе заставки и под замком мини-игры [E] всё равно не пройдёт.
        if (!playerInRange || viewCamera == null || plateBackground == null ||
            SceneLoadingScreen.IsLoading || SceneLoadingScreen.IsCoveringScreen ||
            InteractionLock.IsLocked)
        {
            return;
        }

        // Пока идёт диалог, табличка двери не висит: игрок читает реплики, а не выбирает сцену.
        if (DialogueManager.IsActive)
        {
            return;
        }

        // Пока на пороге лежит открытка Котова, дверь не предлагает войти:
        // сначала подбираем письмо, иначе [E] уводил в другую сцену.
        ProximityInteractable focused = PlayerInteraction.Focused;
        if (LetterWaitingOnDoorstep || (focused != null && focused.ResolveTarget() is KotovInteractable))
        {
            return;
        }

        // Ближе к игроку стоит предмет — [E] заберёт он, значит дверь плашку не показывает.
        if (focused != null && playerTransform != null)
        {
            Vector3 toDoor = playerTransform.position - transform.position;
            float doorDistance = new Vector2(toDoor.x, toDoor.z).magnitude;
            if (focused.TryGetRange(playerTransform.position, out float markerDistance) &&
                markerDistance < doorDistance)
            {
                return;
            }
        }

        if (string.IsNullOrWhiteSpace(promptText))
        {
            return;
        }

        Vector3 worldPoint = transform.position + Vector3.up * plateWorldOffsetY;
        // Камера может рендерить в маленький буфер PS1-эффекта, а IMGUI живёт
        // в координатах полного экрана — пересчитываем через viewport.
        Vector3 screenPoint = PsxLowResolution.WorldToScreenPoint(viewCamera, worldPoint);
        Rect frame = PsxLowResolution.ScreenRect;
        if (screenPoint.z <= 0.1f)
        {
            // Табличка за камерой — рисовать нечего.
            return;
        }

        // Табличка привязана к точке двери, поэтому при взгляде в сторону уезжает за край экрана.
        const float offscreenMargin = 80f;
        if (screenPoint.x < frame.xMin - offscreenMargin || screenPoint.x > frame.xMax + offscreenMargin ||
            screenPoint.y < -offscreenMargin || screenPoint.y > frame.height + offscreenMargin)
        {
            return;
        }

        float x = screenPoint.x;
        float y = frame.yMax - screenPoint.y;

        GUIStyle boxStyle = new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.MiddleCenter,
            normal = { background = plateBackground, textColor = Color.white }
        };

        GUIStyle textStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            font = UiTheme.Font,
            fontSize = 22,
            fontStyle = FontStyle.Bold,
            padding = new RectOffset(14, 14, 0, 0),
            normal = { textColor = Color.white }
        };

        Vector2 textSize = textStyle.CalcSize(new GUIContent(promptText));
        float width = Mathf.Clamp(textSize.x + 30f, 170f, frame.width - 32f);
        const float height = 44f;

        Rect rect = new Rect(x - width * 0.5f, y - height, width, height);
        GUI.Box(rect, GUIContent.none, boxStyle);
        GUI.Label(rect, promptText, textStyle);
    }

    private Texture2D MakeSolidTexture(Color color)
    {
        Texture2D texture = new Texture2D(1, 1);
        texture.SetPixel(0, 0, color);
        texture.Apply();
        return texture;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.55f);
        Gizmos.DrawWireSphere(transform.position, activateDistance);
        Gizmos.DrawLine(transform.position, transform.position + Vector3.up * plateWorldOffsetY);
    }
}
