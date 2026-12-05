using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Вечерний визит Котова, проверка взгляда и открытка у порога.</summary>
[DisallowMultipleComponent]
public sealed class KotovVisit : MonoBehaviour
{
    private const string StationScene = "StationMain";
    private const string DoorPath = "gas_station/Door_Enter";
    private const string PineName = "Pine_Quest";
    private const float GazeDotThreshold = 0.55f;
    private const float BreakAfterSeconds = 0.9f;
    private const float TurnDuration = 0.8f;
    private const float WalkSpeed = 1.15f;
    private const float PineStoppingDistance = 2.5f;
    private const float OffscreenSeconds = 0.35f;

    public enum VisitState { Waiting, InProgress, Vanished, Done }
    public VisitState State { get; private set; } = VisitState.Waiting;

    private DialogueManager dialogue;
    private DayLoopManager dayLoop;
    private Transform stationDoor;
    private Transform pine;
    private KotovInteractable kotov;
    private GameObject doorstepLetter;
    private bool pendingDoorstepLetter;
    private int pendingVisitDay;
    private int visitDay;
    private float lookedAwayTimer;
    private bool departing;
    private float offscreenTimer;
    private readonly Plane[] viewPlanes = new Plane[6];

    private static bool AtStation => SceneManager.GetActiveScene().name == StationScene;

    private void Start()
    {
        dialogue = StoryDirector.Instance.Dialogue;
        dialogue.DialogueFinished += OnDialogueFinished;
        BindDayLoop();
        SceneManager.activeSceneChanged += OnActiveSceneChanged;
    }

    /// <summary>
    /// GameSystems с DayLoopManager может появиться позже (старт из интерьера):
    /// без подписки визит Котова не назначается и ночной гость не приходит.
    /// </summary>
    private void BindDayLoop()
    {
        DayLoopManager current = DayLoopManager.Instance;
        if (current == dayLoop)
        {
            return;
        }

        if (dayLoop != null)
        {
            dayLoop.PhaseChanged -= OnPhaseChanged;
            dayLoop.DayStarted -= OnDayStarted;
        }

        dayLoop = current;
        if (dayLoop == null)
        {
            return;
        }

        dayLoop.PhaseChanged += OnPhaseChanged;
        dayLoop.DayStarted += OnDayStarted;
        OnPhaseChanged(dayLoop.CurrentDay, dayLoop.CurrentState);
    }

    private void OnDestroy()
    {
        if (dialogue != null)
        {
            dialogue.DialogueFinished -= OnDialogueFinished;
        }
        if (dayLoop != null)
        {
            dayLoop.PhaseChanged -= OnPhaseChanged;
            dayLoop.DayStarted -= OnDayStarted;
        }
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        RemoveKotov();
    }

    private void OnDayStarted(int day)
    {
        bool wasTalking = IsVisitDialogueActive;
        State = VisitState.Waiting;
        pendingVisitDay = 0;
        visitDay = 0;
        pendingDoorstepLetter = false;
        RemoveKotov();
        RemoveDoorstepLetter();
        if (wasTalking)
        {
            dialogue.Abort();
        }
    }

    private void OnActiveSceneChanged(Scene previous, Scene next)
    {
        if (previous.name == StationScene)
        {
            if (State == VisitState.InProgress && IsVisitDialogueActive)
            {
                State = VisitState.Vanished;
                dialogue.Abort();
                ReceiveLetterIfMissing();
            }
            pendingDoorstepLetter |= doorstepLetter != null;
            RemoveDoorstepLetter();
            RemoveKotov();
            stationDoor = null;
            pine = null;
        }

        TryStartPendingVisit();
    }

    private void OnPhaseChanged(int day, DayLoopManager.DayState phase)
    {
        if (phase == DayLoopManager.DayState.Evening && State == VisitState.Waiting)
        {
            pendingVisitDay = day;
            TryStartPendingVisit();
        }
        else if (State == VisitState.Waiting)
        {
            pendingVisitDay = 0;
            RemoveKotov();
        }
    }

    private void TryStartPendingVisit()
    {
        if (pendingVisitDay <= 0 || !AtStation || State != VisitState.Waiting || kotov != null)
        {
            return;
        }

        visitDay = pendingVisitDay;
        if (GameState.HasLetter(visitDay))
        {
            pendingVisitDay = 0;
            State = VisitState.Done;
            return;
        }

        stationDoor = GameObject.Find(DoorPath)?.transform;
        pine = GameObject.Find(PineName)?.transform;
        GameObject prefab = Resources.Load<GameObject>("Kotov");
        if (prefab == null || stationDoor == null || pine == null)
        {
            pendingVisitDay = 0;
            Debug.LogError("[Snowpaw Station] Для визита Котова нужен префаб Kotov, Door_Enter и Pine_Quest.");
            return;
        }

        // В стороне от точки выхода из магазина и от линии прохода в дверь.
        Vector3 position = stationDoor.position + stationDoor.forward * 1.44f + stationDoor.right * 1.17f;
        position = OnGround(position);
        Vector3 towardExit = Vector3.ProjectOnPlane(position - pine.position, Vector3.up);
        GameObject actor = Instantiate(prefab, position, Quaternion.LookRotation(towardExit));
        actor.name = "Kotov";
        if (actor.scene != SceneManager.GetActiveScene())
        {
            SceneManager.MoveGameObjectToScene(actor, SceneManager.GetActiveScene());
        }
        kotov = actor.AddComponent<KotovInteractable>();
        kotov.Setup(this);
        ProximityInteractable.EnsureOn(actor, 2.4f, 10);
        actor.SetActive(true);
    }

    internal bool CanTalkTo(KotovInteractable actor) =>
        actor == kotov && State == VisitState.Waiting && pendingVisitDay > 0 && !GameState.HasLetter(visitDay);

    internal void StartDialogue(KotovInteractable actor)
    {
        if (!CanTalkTo(actor) || DialogueManager.IsActive)
        {
            return;
        }

        pendingVisitDay = 0;
        State = VisitState.InProgress;
        lookedAwayTimer = 0f;
        dialogue.Show(StoryDialogues.KotovVisit(visitDay));
    }

    private bool IsMainVisitDialogue => dialogue != null && dialogue.Current?.id == $"kotov_day{visitDay}";
    private bool IsVisitDialogueActive => IsMainVisitDialogue || (dialogue != null && dialogue.Current?.id == "kotov_gaze");

    private void LateUpdate()
    {
        if (dayLoop != DayLoopManager.Instance)
        {
            BindDayLoop();
        }
        if (pendingDoorstepLetter && AtStation)
        {
            SpawnDoorstepLetter();
        }

        if (kotov == null)
        {
            return;
        }

        Camera camera = Camera.main;
        if (camera == null)
        {
            return;
        }

        if (State == VisitState.InProgress && IsMainVisitDialogue && !AdminPanel.IsOpen)
        {
            TrackGaze(camera);
        }
        else if (departing)
        {
            GeometryUtility.CalculateFrustumPlanes(camera, viewPlanes);
            bool onScreen = GeometryUtility.TestPlanesAABB(viewPlanes, kotov.Model.bounds);
            offscreenTimer = onScreen ? 0f : offscreenTimer + Time.deltaTime;
            if (offscreenTimer >= OffscreenSeconds)
            {
                RemoveKotov();
            }
        }
    }

    private void TrackGaze(Camera camera)
    {
        Vector3 toKotov = (kotov.Model.bounds.center - camera.transform.position).normalized;
        float dot = Vector3.Dot(camera.transform.forward, toKotov);
        lookedAwayTimer = dot < GazeDotThreshold ? lookedAwayTimer + Time.deltaTime : 0f;
        if (lookedAwayTimer >= BreakAfterSeconds)
        {
            BreakGaze();
        }
    }

    public void BreakGaze(bool leavePostcard = false)
    {
        if (State != VisitState.InProgress || !IsMainVisitDialogue)
        {
            return;
        }

        State = VisitState.Vanished;
        RemoveKotov();
        dialogue.Abort();
        if (leavePostcard)
        {
            SpawnDoorstepLetter();
        }
        else
        {
            ReceiveLetterIfMissing();
        }
    }

    public void OnDialogueFinished(DialogueScript finished)
    {
        if (State != VisitState.InProgress)
        {
            return;
        }

        if (finished.id == $"kotov_day{visitDay}")
        {
            string extra = StoryDialogues.KotovGazeHeldLine(visitDay);
            bool needsLetter = !GameState.HasLetter(visitDay);
            if (!string.IsNullOrEmpty(extra) || needsLetter)
            {
                DialogueScript tail = DialogueBuilder.Create("kotov_gaze");
                if (!string.IsNullOrEmpty(extra))
                {
                    tail.Say("КОТОВ", extra);
                }
                if (needsLetter)
                {
                    string label = visitDay == 1 ? "Взять открытку" : "Взять письмо";
                    tail.Choose(DialogueBuilder.Option(label, null, null, $"take_letter_{visitDay}"));
                }
                dialogue.Show(tail);
                return;
            }
        }
        else if (finished.id != "kotov_gaze")
        {
            return;
        }

        State = VisitState.Done;
        GameState.SetGazeHeld(visitDay, true);
        if (kotov != null)
        {
            departing = true;
            offscreenTimer = 0f;
            StartCoroutine(DepartToPine(kotov));
        }
    }

    private IEnumerator DepartToPine(KotovInteractable actor)
    {
        Transform body = actor.transform;
        CharacterController controller = actor.GetComponent<CharacterController>();
        // Граница игровой зоны ограничивает игрока, но Котов уходит за неё к сосне.
        GameObject boundary = GameObject.Find("InvisibleWall1");
        if (boundary != null && boundary.TryGetComponent(out Collider boundaryCollider))
        {
            Physics.IgnoreCollision(controller, boundaryCollider);
        }

        Vector3 toPine = Vector3.ProjectOnPlane(pine.position - body.position, Vector3.up);
        Vector3 destination = body.position + toPine.normalized * (toPine.magnitude - PineStoppingDistance);
        Quaternion start = body.rotation;
        Quaternion end = Quaternion.LookRotation(toPine);
        for (float elapsed = 0f; elapsed < TurnDuration && actor != null && kotov == actor; elapsed += Time.deltaTime)
        {
            body.rotation = Quaternion.Slerp(start, end, Mathf.SmoothStep(0f, 1f, elapsed / TurnDuration));
            yield return null;
        }

        float fallSpeed = 0f;
        float walked = 0f;
        float blockedTime = 0f;
        while (actor != null && kotov == actor)
        {
            Vector3 remaining = Vector3.ProjectOnPlane(destination - body.position, Vector3.up);
            if (remaining.sqrMagnitude < 0.0025f)
            {
                break;
            }
            body.rotation = end;
            Vector3 step = Vector3.ClampMagnitude(remaining, WalkSpeed * Time.deltaTime);
            fallSpeed = controller.isGrounded ? -1f : fallSpeed + Physics.gravity.y * Time.deltaTime;
            Vector3 previous = body.position;
            controller.Move(step + Vector3.up * (fallSpeed * Time.deltaTime));

            // FBX — цельный статичный меш, поэтому шаг передаётся покачиванием корпуса.
            float distanceMoved = Vector3.ProjectOnPlane(body.position - previous, Vector3.up).magnitude;
            walked += distanceMoved;
            actor.SetWalkPose(walked);
            blockedTime = distanceMoved < step.magnitude * 0.1f ? blockedTime + Time.deltaTime : 0f;
            if (blockedTime >= 1f)
            {
                break;
            }
            yield return null;
        }

        if (actor != null && kotov == actor)
        {
            actor.ResetWalkPose();
        }
    }

    private void RemoveKotov()
    {
        departing = false;
        if (kotov != null)
        {
            GameObject actor = kotov.gameObject;
            kotov = null;
            actor.SetActive(false);
            Destroy(actor);
        }
    }

    public bool IsLetterWaiting => doorstepLetter != null;

    private void ReceiveLetterIfMissing()
    {
        if (!GameState.HasLetter(visitDay))
        {
            StoryDirector.Instance.GiveLetter(visitDay);
        }
    }

    private void SpawnDoorstepLetter()
    {
        pendingDoorstepLetter = false;
        if (doorstepLetter != null || GameState.HasLetter(visitDay))
        {
            return;
        }
        if (!AtStation)
        {
            pendingDoorstepLetter = true;
            return;
        }

        stationDoor = GameObject.Find(DoorPath)?.transform;
        if (stationDoor == null)
        {
            return;
        }

        Vector3 position = OnGround(stationDoor.position + stationDoor.forward * 0.9f);
        doorstepLetter = GameObject.CreatePrimitive(PrimitiveType.Cube);
        doorstepLetter.name = "DoorstepLetter";
        doorstepLetter.transform.SetPositionAndRotation(position + Vector3.up * 0.02f, Quaternion.Euler(0f, 25f, 0f));
        doorstepLetter.transform.localScale = new Vector3(0.3f, 0.04f, 0.22f);
        doorstepLetter.layer = LayerMask.NameToLayer("Interactable");
        doorstepLetter.AddComponent<DoorstepLetterInteractable>().Setup(visitDay);
        ProximityInteractable.EnsureOn(doorstepLetter, 2.4f, 10);
    }

    private static Vector3 OnGround(Vector3 position)
    {
        return Physics.Raycast(position + Vector3.up, Vector3.down, out RaycastHit ground, 3f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? ground.point : position;
    }

    public void OnDoorstepLetterTaken(int day)
    {
        RemoveDoorstepLetter();
        if (GameState.GiveLetter(day, Letters.EvaluateClarity(day)))
        {
            dayLoop?.NotifyEveningCompleted();
        }
    }

    internal bool TryTakeDoorstepLetter()
    {
        if (!IsLetterWaiting || DialogueManager.IsActive || dayLoop == null ||
            dayLoop.CurrentState != DayLoopManager.DayState.Evening)
        {
            return false;
        }

        OnDoorstepLetterTaken(visitDay);
        return true;
    }

    internal void SkipVisit(int day)
    {
        State = VisitState.Done;
        pendingVisitDay = 0;
        pendingDoorstepLetter = false;
        RemoveKotov();
        RemoveDoorstepLetter();
        StoryDirector.Instance.GiveLetter(day);
    }

    private void RemoveDoorstepLetter()
    {
        if (doorstepLetter != null)
        {
            doorstepLetter.SetActive(false);
            Destroy(doorstepLetter);
            doorstepLetter = null;
        }
    }
}
