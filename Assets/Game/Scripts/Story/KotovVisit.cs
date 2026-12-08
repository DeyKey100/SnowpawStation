using System.Collections;
using StarterAssets;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Вечерний визит Котова, проверка взгляда и открытка у порога.</summary>
[DisallowMultipleComponent]
public sealed class KotovVisit : MonoBehaviour
{
    private const string StationScene = "StationMain";
    private const string DoorPath = "gas_station/Door_Enter";
    private const float GazeDotThreshold = 0.55f;
    private const float BreakAfterSeconds = 0.9f;
    private const float TurnDuration = 0.8f;
    private const float ExitConfirmSeconds = 0.15f; // столько Котов должен пробыть вне кадра, чтобы исчезнуть
    private const float SpawnDoorDistance = 1.94f; // было 1.44: на полметра дальше от двери, stat_shop не задевается
    private const float DialogueAimHeightRatio = 0.6f;
    private const string TurnLockId = "kotov_turn";

    public enum VisitState { Waiting, InProgress, Vanished, Done }
    public VisitState State { get; private set; } = VisitState.Waiting;

    private DialogueManager dialogue;
    private DayLoopManager dayLoop;
    private Transform stationDoor;
    private KotovInteractable kotov;
    private Transform dialogueAimTarget;
    private GameObject doorstepLetter;
    private bool pendingDoorstepLetter;
    private int pendingVisitDay;
    private int visitDay;
    private float lookedAwayTimer;
    private Coroutine turnAway;
    private Coroutine exitWatch;
    private static readonly Plane[] FrustumPlanes = new Plane[6];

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
        StopTurnAway();
        RemoveKotov();
    }

    private void OnDisable()
    {
        StopExitWatch();
        StopTurnAway();
    }

    private void OnDayStarted(int day)
    {
        bool wasTalking = IsVisitDialogueActive;
        State = VisitState.Waiting;
        pendingVisitDay = 0;
        visitDay = 0;
        pendingDoorstepLetter = false;
        StopTurnAway();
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
            StopTurnAway();
            RemoveKotov();
            stationDoor = null;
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
        GameObject prefab = Resources.Load<GameObject>("Kotov");
        if (prefab == null || stationDoor == null)
        {
            pendingVisitDay = 0;
            Debug.LogError("[Snowpaw Station] Для визита Котова нужен префаб Kotov и Door_Enter.");
            return;
        }

        // В стороне от точки выхода из магазина и от линии прохода в дверь.
        Vector3 position = stationDoor.position + stationDoor.forward * SpawnDoorDistance + stationDoor.right * 1.17f;
        position = OnGround(position);
        Vector3 towardDoor = Vector3.ProjectOnPlane(stationDoor.position - position, Vector3.up);
        GameObject actor = Instantiate(prefab, position, Quaternion.LookRotation(towardDoor));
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
        SetDialogueCameraLookAtKotov();
        dialogue.Show(StoryDialogues.KotovVisit(visitDay));
    }

    private void SetDialogueCameraLookAtKotov()
    {
        if (kotov == null || kotov.Model == null)
        {
            return;
        }

        if (dialogueAimTarget == null)
        {
            GameObject targetObject = new GameObject("KotovDialogueAimTarget");
            dialogueAimTarget = targetObject.transform;
            dialogueAimTarget.SetParent(kotov.Model.transform, false);
        }

        Bounds modelBounds = kotov.Model.localBounds;
        dialogueAimTarget.localPosition = new Vector3(
            modelBounds.center.x,
            modelBounds.center.y + modelBounds.extents.y * DialogueAimHeightRatio,
            modelBounds.center.z);

        CameraZoneTrigger[] triggers = FindObjectsByType<CameraZoneTrigger>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < triggers.Length; i++)
        {
            if (triggers[i] != null && triggers[i].SetLookAtOverride(dialogueAimTarget))
            {
                return;
            }
        }
    }

    private void RestoreDialogueCameraLookAt()
    {
        CameraZoneTrigger[] triggers = FindObjectsByType<CameraZoneTrigger>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < triggers.Length; i++)
        {
            if (triggers[i] != null) triggers[i].SetLookAtOverride(null);
        }

        dialogueAimTarget = null;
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
        RestoreDialogueCameraLookAt();
        dialogue.Abort();
        if (leavePostcard)
        {
            // «Отвести взгляд»: Котов молчит, камеру разворачивает, он исчезает, открытка — у порога.
            StartTurnAway(SpawnDoorstepLetter);
        }
        else
        {
            RemoveKotov();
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
                string turnLine = StoryDialogues.KotovTurnAwayLine(visitDay);
                if (!string.IsNullOrEmpty(turnLine))
                {
                    tail.Say("КОТОВ", turnLine);
                }
                dialogue.Show(tail);
                return;
            }
        }
        else if (finished.id != "kotov_gaze")
        {
            return;
        }

        RestoreDialogueCameraLookAt();
        State = VisitState.Done;
        GameState.SetGazeHeld(visitDay, true);
        // Котов больше не уходит сам: стоит на месте и исчезает, только когда игрок
        // полностью перестанет видеть его (ушёл из кадра или отвернулся).
        StartWatchingForExit();
    }

    private void StartTurnAway(System.Action afterVanish)
    {
        StopTurnAway();
        if (kotov == null)
        {
            afterVanish?.Invoke();
            return;
        }
        turnAway = StartCoroutine(TurnAwayAndVanish(afterVanish));
    }

    private void StopTurnAway()
    {
        if (turnAway != null)
        {
            StopCoroutine(turnAway);
            turnAway = null;
        }
        PlayerControlLock.Remove(TurnLockId);
    }

    /// <summary>Ждёт, пока Котов целиком выйдет из кадра, и только тогда убирает его.</summary>
    private void StartWatchingForExit()
    {
        StopExitWatch();
        if (kotov == null)
        {
            return;
        }
        exitWatch = StartCoroutine(VanishWhenOutOfView());
    }

    private void StopExitWatch()
    {
        if (exitWatch != null)
        {
            StopCoroutine(exitWatch);
            exitWatch = null;
        }
    }

    private IEnumerator VanishWhenOutOfView()
    {
        float outsideTimer = 0f;
        while (kotov != null)
        {
            Camera camera = Camera.main;
            Renderer model = kotov.Model;
            if (camera == null || !camera.isActiveAndEnabled || model == null)
            {
                outsideTimer = 0f;
                yield return null;
                continue;
            }

            if (IsFullyOutOfView(camera, model))
            {
                outsideTimer += Time.deltaTime;
                if (outsideTimer >= ExitConfirmSeconds)
                {
                    RemoveKotov();
                    break;
                }
            }
            else
            {
                outsideTimer = 0f;
            }

            yield return null;
        }

        exitWatch = null;
    }

    private static bool IsFullyOutOfView(Camera camera, Renderer model)
    {
        GeometryUtility.CalculateFrustumPlanes(camera, FrustumPlanes);
        return !GeometryUtility.TestPlanesAABB(FrustumPlanes, model.bounds);
    }

    /// <summary>Насильно разворачивает камеру игрока спиной к Котову, после чего Котов исчезает.</summary>
    private IEnumerator TurnAwayAndVanish(System.Action afterVanish)
    {
        FirstPersonController player = FindAnyObjectByType<FirstPersonController>();
        if (player != null && kotov != null)
        {
            // Полный замок: мышь не спорит с поворотом (FirstPersonController.LateUpdate пропускает CameraRotation).
            PlayerControlLock.Add(TurnLockId);
            FirstPersonController.CameraFacing start = player.CaptureFacing();
            Vector3 away = Vector3.ProjectOnPlane(player.transform.position - kotov.transform.position, Vector3.up);
            float targetYaw = away.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg
                : start.BaseYaw + 180f;

            for (float elapsed = 0f; elapsed < TurnDuration && player != null; elapsed += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, elapsed / TurnDuration);
                player.ApplyCutsceneFacing(new FirstPersonController.CameraFacing(
                    Mathf.LerpAngle(start.BaseYaw, targetYaw, k), 0f, Mathf.Lerp(start.Pitch, 0f, k)));
                yield return null;
            }
            if (player != null)
            {
                player.ApplyCutsceneFacing(new FirstPersonController.CameraFacing(targetYaw, 0f, 0f));
                player.RestoreCameraCorridor();
            }
        }

        RemoveKotov();
        PlayerControlLock.Remove(TurnLockId);
        turnAway = null;
        afterVanish?.Invoke();
    }

    private void RemoveKotov()
    {
        RestoreDialogueCameraLookAt();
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
        StopTurnAway();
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
