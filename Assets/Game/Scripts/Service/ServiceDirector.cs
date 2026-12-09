using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum FuelResult { Underfilled, Accepted, Perfect, Overfilled }
public enum OrderStage { None, Arriving, Refueling, AwaitingItem, Departing }

/// <summary>
/// Рабочая смена: очередь заказов дня (2 обычные машины + сюжетные гости по расписанию),
/// заправка у колонок (зажать ЛКМ, пороги 75%, 91% и 110%), цикл магазина
/// (товар с полки → на стойку → подтвердить), реакция клиента, квота, переход к вечеру.
/// День 1 полностью: легковушка 35 л, микроавтобус 50 л, Дядя Котлета 80 л + двойной кофе.
/// </summary>
[DisallowMultipleComponent]
public sealed class ServiceDirector : MonoBehaviour
{
    private const float MinimumAcceptedFuelRatio = 0.75f;
    private const float GoodFuelRatio = 0.91f;
    private const float OverfilledFuelRatio = 1.10f;

    public class Order
    {
        public string id;
        public string displayName;
        public float liters;
        public string item;
        public bool isGuest;
        public int pumpIndex;

        /// <summary>С какой стороны островка встаёт машина (влияет на место парковки).</summary>
        public TruckArrivalController.PumpSide side;
    }

    /// <summary>Текущая стадия выполнения заказа.</summary>
    public OrderStage CurrentStage { get; private set; } = OrderStage.None;

    /// <summary>Текущий заказ смены; null — смена не идёт.</summary>
    public Order CurrentOrder { get; private set; }

    /// <summary>
    /// Номер колонки (1..4), к которой встал текущий посетитель; 0 — никого нет.
    /// Плашка «[E] Заправить» показывается только у этой колонки: остальные стоят
    /// пустые, и подходить к ним незачем.
    /// </summary>
    public int OrderPumpNumber => CanRefuel && CurrentOrder != null ? CurrentOrder.pumpIndex + 1 : 0;

    /// <summary>
    /// Заказ ещё можно заправлять: машина у колонки и топливо по нему не выдано.
    /// Открытый диалог здесь не проверяется намеренно: пока он идёт, весь мир
    /// заперт InteractionLock, поэтому к колонке всё равно не подойти. Зато плашка
    /// «[E] Заправить» не мигает и не пропадает, когда посетитель заговорил с игроком.
    /// </summary>
    public bool CanRefuel =>
        CurrentStage == OrderStage.Refueling &&
        truckArrival != null &&
        truckArrival.IsParked;
      
    /// <summary>Часы: каждая обслуженная машина сдвигает время, таймера нет.</summary>
    public string Clock => CurrentState == "morning" ? "08:00" : CurrentState == "evening" ? "18:00" : clockText;

    private string CurrentState = "morning";
    private readonly List<Order> queue = new List<Order>();
    private string clockText = "09:00";
    private int servedCount;
    private int plannedOrders = 1;
    private DialogueManager dialogue;
    private Coroutine arrivalRoutine;
    private Coroutine completeDialogueRoutine;
    private TruckArrivalController truckArrival;

    private const float MinArrivalDelay = 2.5f;
    private const float MaxArrivalDelay = 5.5f;

    /// <summary>Курсор по колонкам: каждый следующий заказ встаёт к следующей колонке,
    /// поэтому подряд идущие машины не толпятся у одного и того же островка.</summary>
    private int nextPump;

    /// <summary>Товар, взятый с полки (в «лапах» до подтверждения на стойке).</summary>
    public string CarriedGood { get; private set; }

    /// <summary>
    /// Заказ, посетитель которого уже поздоровался. Приветствие показывается один
    /// раз за заказ: выход из магазина и возвращение во двор не должны повторять
    /// реплику — машина всё ещё стоит, но знакомство уже состоялось.
    /// </summary>
    private string greetingShownFor;

    /// <summary>
    /// Товар уже выдан на кассе, но заказ ещё не закрыт (идёт реплика клиента).
    /// Нужен, чтобы стакан кофе не появлялся обратно на стойке в этот промежуток.
    /// </summary>
    public bool ItemDelivered { get; private set; }

    private readonly List<GameObject> runtimePumps = new List<GameObject>();
    private readonly List<GameObject> runtimeShop = new List<GameObject>();

    public static ServiceDirector Instance { get; private set; }

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    public event System.Action<Order> OrderChanged;

    /// <summary>День, на который оформлена подписка; null — подписки нет.</summary>
    private DayLoopManager dayManager;

    private void Start()
    {
        Instance = this;
        dialogue = StoryDirector.Instance != null ? StoryDirector.Instance.Dialogue : null;

        SceneManager.sceneLoaded += OnSceneLoaded;
        truckArrival = gameObject.AddComponent<TruckArrivalController>();
        BindDayManager();
        EnsurePumps(SceneManager.GetActiveScene());
        EnsureShop(SceneManager.GetActiveScene());
    }

    private void Update()
    {
        // GameSystems с DayLoopManager живёт в сцене станции и появляется позже,
        // если сессия началась в интерьере: подписка из Start тогда ни к чему не приводит,
        // и машины молча перестают приезжать. Поэтому следим за появлением менеджера.
        if (dayManager != DayLoopManager.Instance)
        {
            BindDayManager();
        }

        // Страховка: если заказ ждёт подъезда во дворе, а корутина и машина по какой-то
        // причине не активны (например, подъезд прервался входом в магазин), перезапускаем.
        if (CurrentOrder != null &&
            CurrentStage == OrderStage.Arriving &&
            arrivalRoutine == null &&
            truckArrival != null &&
            !truckArrival.IsActive &&
            CanCarArrive)
        {
            StartArrivalRoutine(CurrentOrder);
        }
    }

    private void OnDestroy()
    {
        Instance = null;
        UnbindDayManager();
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    /// <summary>
    /// Подпить на текущий DayLoopManager (идемпотентно). Если смена уже идёт —
    /// догоняем её состояние: подписка могла случиться после PhaseChanged.
    /// </summary>
    private void BindDayManager()
    {
        DayLoopManager current = DayLoopManager.Instance;
        if (current == dayManager)
        {
            return;
        }

        UnbindDayManager();
        dayManager = current;
        if (dayManager == null)
        {
            return;
        }

        dayManager.PhaseChanged += OnPhaseChanged;
        dayManager.DayStarted += OnDayStarted;

        if (dayManager.CurrentState == DayLoopManager.DayState.WorkShift && CurrentState != "shift")
        {
            OnPhaseChanged(dayManager.CurrentDay, DayLoopManager.DayState.WorkShift);
        }
    }

    private void UnbindDayManager()
    {
        if (dayManager == null)
        {
            return;
        }

        dayManager.PhaseChanged -= OnPhaseChanged;
        dayManager.DayStarted -= OnDayStarted;
        dayManager = null;
    }

    private void OnDayStarted(int day)
    {
        CurrentState = "morning";
        queue.Clear();
        StopArrivalRoutine();
        StopCompleteDialogueRoutine();
        truckArrival?.CancelArrival();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        BindDayManager();
        EnsurePumps(scene);
        EnsureShop(scene);

        if (CurrentOrder == null || truckArrival == null)
        {
            return;
        }

        bool isInterior = scene.name.ToLowerInvariant().Contains("interior");
        if (isInterior)
        {
            // В интерьере машина во дворе не существует.
            // Если машина ещё не встала у колонки во дворе — сбрасываем подъезд.
            if (CurrentStage == OrderStage.Arriving)
            {
                truckArrival.CancelArrival();
            }
            return;
        }

        // Вернулись во двор станции:
        // Если подъезд был отменён при уходе в помещение — запускаем его заново.
        if (CurrentStage == OrderStage.Arriving)
        {
            if (arrivalRoutine == null && !truckArrival.IsActive)
            {
                StartArrivalRoutine(CurrentOrder);
            }
            return;
        }

        // Если машина уже приехала (ждёт заправки или товар из магазина) — восстанавливаем её на месте.
        if (CurrentStage == OrderStage.Refueling || CurrentStage == OrderStage.AwaitingItem)
        {
            Transform pump = FindPump(CurrentOrder.pumpIndex);
            if (pump != null && truckArrival.SpawnParked(pump, CurrentOrder.side))
            {
                // Если посетитель этого заказа ещё не здоровался — взводим ожидание подхода,
                // иначе глушим гудок, чтобы уже поприветствовавшая машина не сигналила снова.
                if (CurrentStage == OrderStage.Refueling && greetingShownFor != CurrentOrder.id)
                {
                    ArmGreeting(CurrentOrder);
                }
                else
                {
                    truckArrival.SilenceHonk();
                }
            }
        }
    }

    private void OnPhaseChanged(int day, DayLoopManager.DayState state)
    {
        if (state == DayLoopManager.DayState.WorkShift)
        {
            CurrentState = "shift";
            clockText = "09:00";
            servedCount = 0;
            BuildQueue(day);
            NextOrder();
        }
        else if (state == DayLoopManager.DayState.Evening || state == DayLoopManager.DayState.Morning)
        {
            queue.Clear();
            CurrentState = state == DayLoopManager.DayState.Evening ? "evening" : "morning";
            CurrentOrder = null;
            CurrentStage = OrderStage.None;
            CarriedGood = null;
            ItemDelivered = false;
            greetingShownFor = null;
            StopArrivalRoutine();
            StopCompleteDialogueRoutine();

            if (truckArrival != null && truckArrival.IsActive)
            {
                truckArrival.Depart();
            }
            OrderChanged?.Invoke(null);
        }
    }

    /// <summary>
    /// Машина с заказом может подъехать: смена идёт, записка сторожа прочитана и игрок во дворе.
    /// </summary>
    private bool CanCarArrive =>
        CurrentState == "shift" &&
        DayLoopManager.Instance != null &&
        DayLoopManager.Instance.CurrentState == DayLoopManager.DayState.WorkShift &&
        (DayLoopManager.Instance.CurrentDay != 1 || GameState.IsDayEventDone(KeeperNoteInteractable.ReadEventId)) &&
        !SceneLoadingScreen.IsLoading &&
        !SceneManager.GetActiveScene().name.ToLowerInvariant().Contains("interior");

    private void BuildQueue(int day)
    {
        queue.Clear();
        List<RegularCarDef> cars = DayPlans.GetRegularCars(day);
        List<GuestDef> guests = DayPlans.GetGuests(day);

        // Обычные машины идут по порядку; гость с расписанием after_car_N встаёт сразу после N-й.
        for (int i = 0; i < cars.Count; i++)
        {
            queue.Add(CarOrder(cars[i], i));

            int servedCars = i + 1;
            for (int g = 0; g < guests.Count; g++)
            {
                if (GuestAfterCar(guests[g].schedule) == servedCars)
                {
                    queue.Add(GuestOrder(guests[g]));
                }
            }
        }

        for (int i = 0; i < guests.Count; i++)
        {
            if (guests[i].schedule == "after_quota")
            {
                queue.Add(GuestOrder(guests[i]));
            }
        }

        plannedOrders = Mathf.Max(1, queue.Count);
    }

    /// <summary>Номер машины, после которой встаёт гость: 0 — гость ждёт конца квоты.</summary>
    private static int GuestAfterCar(string schedule)
    {
        if (string.IsNullOrEmpty(schedule))
        {
            return 0;
        }

        if (schedule == "after_first_car")
        {
            return 1;
        }

        const string prefix = "after_car_";
        if (schedule.StartsWith(prefix) && int.TryParse(schedule.Substring(prefix.Length), out int number))
        {
            return number;
        }

        return 0;
    }

    private Order CarOrder(RegularCarDef car, int index)
    {
        // Колонки идут по кругу: четыре колонки — четыре разные машины подряд.
        // Сторону парковки (внутреннюю или внешнюю) выбирает сам подъезд.
        int pump = TakeNextPump();

        return new Order
        {
            id = "car_" + index,
            displayName = car.displayName,
            liters = car.liters,
            isGuest = false,
            pumpIndex = pump,
            side = TruckArrivalController.PumpSide.Auto,
        };
    }

    private int TakeNextPump()
    {
        int count = Mathf.Max(1, ScenePumpCount());
        int pump = nextPump % count;
        nextPump++;
        return pump;
    }

    private static int ScenePumpCount()
    {
        int count = FindScenePumps().Count;
        return count > 0 ? count : FallbackPumpPositions.Length;
    }

    private Order GuestOrder(GuestDef guest)
    {
        // У гостя по сценарию колонка не закреплена: встаёт к следующей по очереди,
        // чтобы не совпадать с машиной, которая только что уехала.
        int pump = guest.pumpIndex >= 0 ? guest.pumpIndex : TakeNextPump();
        return new Order { id = guest.id, displayName = guest.displayName, liters = guest.liters, item = guest.item, isGuest = true, pumpIndex = pump, side = TruckArrivalController.PumpSide.Auto };
    }

    private void StartArrivalRoutine(Order order)
    {
        StopArrivalRoutine();
        if (order != null)
        {
            arrivalRoutine = StartCoroutine(WaitForCarArrivalRoutine(order));
        }
    }

    private void StopArrivalRoutine()
    {
        if (arrivalRoutine != null)
        {
            StopCoroutine(arrivalRoutine);
            arrivalRoutine = null;
        }
    }

    private void StopCompleteDialogueRoutine()
    {
        if (completeDialogueRoutine != null)
        {
            StopCoroutine(completeDialogueRoutine);
            completeDialogueRoutine = null;
        }
    }

    private void NextOrder()
    {
        CarriedGood = null;
        ItemDelivered = false;
        // Новый посетитель — новый разговор.
        greetingShownFor = null;
        CurrentOrder = queue.Count > 0 ? queue[0] : null;
        CurrentStage = CurrentOrder != null ? OrderStage.Arriving : OrderStage.None;

        StopArrivalRoutine();
        StopCompleteDialogueRoutine();

        if (CurrentOrder != null)
        {
            Debug.Log($"[Snowpaw Station] Заказ: {CurrentOrder.displayName} — {CurrentOrder.liters:0} л{(CurrentOrder.item != null ? $", {Goods.DisplayName(CurrentOrder.item)}" : "")}.");
            OrderChanged?.Invoke(CurrentOrder);

            StartArrivalRoutine(CurrentOrder);
        }
    }

    private System.Collections.IEnumerator WaitForCarArrivalRoutine(Order order)
    {
        while (CurrentOrder == order && CurrentStage == OrderStage.Arriving)
        {
            // 1. Ждём, пока игрок выйдет во двор станции, экран загрузки скроется и закроются диалоги.
            while (CurrentOrder == order &&
                   CurrentStage == OrderStage.Arriving &&
                   (!CanCarArrive || DialogueManager.IsActive))
            {
                yield return null;
            }

            if (CurrentOrder != order || CurrentStage != OrderStage.Arriving)
            {
                break;
            }

            // 2. Случайное время ожидания между машинами во дворе.
            float targetDelay = Random.Range(MinArrivalDelay, MaxArrivalDelay);
            float elapsed = 0f;

            while (elapsed < targetDelay && CurrentOrder == order && CurrentStage == OrderStage.Arriving)
            {
                if (!CanCarArrive || DialogueManager.IsActive)
                {
                    // Если игрок ушёл в магазин или открыл диалог во время ожидания — сбрасываем паузу,
                    // чтобы после возвращения во двор машина не появилась мгновенно.
                    elapsed = 0f;
                    yield return null;
                    continue;
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (CurrentOrder != order || CurrentStage != OrderStage.Arriving)
            {
                break;
            }

            if (!CanCarArrive || DialogueManager.IsActive)
            {
                continue;
            }

            Transform pump = FindPump(order.pumpIndex);
            if (pump == null)
            {
                EnsurePumps(SceneManager.GetActiveScene());
                pump = FindPump(order.pumpIndex);
                if (pump == null)
                {
                    Debug.LogError($"[Snowpaw Station] Не найдена колонка №{order.pumpIndex + 1} для подъезда машины.");
                    yield return null;
                    continue;
                }
            }

            // 3. Запускаем физический подъезд машины (без задержки внутри контроллера).
            // Обычный посетитель приезжает на случайной модели из Assets/NpcCars,
            // сюжетный гость — пока на заглушке: у него будет своя машина.
            // На площадке могла остаться машина прошлого заказа (игрок ушёл в магазин
            // посреди смены): без уборки Begin вернёт false, и очередь навсегда
            // застрянет в Arriving — ровно так и ломался каждый следующий посетитель.
            if (truckArrival.IsActive)
            {
                truckArrival.CancelArrival();
            }

            string carModel = NpcCarModels.RandomVisitorPath();
            // Сторона места берётся из заказа: так все шесть точек под навесом получают машину.
            if (truckArrival.Begin(carModel, pump, () =>
            {
                if (CurrentOrder != order || CurrentStage != OrderStage.Arriving)
                {
                    return;
                }

                CurrentStage = OrderStage.Refueling;
                // Приветствие не выскакивает через весь двор: посетитель заговорит,
                // когда игрок сам подойдёт к машине.
                ArmGreeting(order);
            }, null, order.side))
            {
                break;
            }

            Debug.LogWarning($"[Snowpaw Station] Не удалось запустить подъезд машины для заказа '{order.displayName}'.");
            yield return new WaitForSeconds(1f);
        }

        arrivalRoutine = null;
    }

    /// <summary>
    /// Вешает на стоящую машину ожидание подхода игрока. Повторный вызов на уже
    /// стоящую машину безопасен: компонент один, колбэк перезаписывается.
    ///
    /// Если посетитель этого заказа уже поздоровался, второй раз не взводим: игрок
    /// может зайти в магазин и вернуться, а заказ всё ещё будет в Refueling — без
    /// этой проверки приветствие повторялось на каждом возвращении во двор.
    /// </summary>
    private void ArmGreeting(Order order)
    {
        if (order == null || dialogue == null || greetingShownFor == order.id)
        {
            return;
        }

        Transform car = truckArrival != null ? truckArrival.ParkedCar : null;
        if (car == null)
        {
            return;
        }

        // Дистанцию подхода считаем от колонки заказа, а не от борта машины:
        // колонка — та точка, куда игрок идёт, и радиус от неё не зависит от длины кузова.
        Transform pump = FindPump(order.pumpIndex);

        VisitorCarGreeting.Attach(car, delegate
        {
            // Пока игрок шёл, заказ мог закончиться (смена, сброс) — тогда молчим.
            if (CurrentOrder == null || CurrentOrder.id != order.id || CurrentStage != OrderStage.Refueling)
            {
                return;
            }

            // Реплика одноразовая: отметку ставим до показа, чтобы повторный заход
            // в магазин посреди того же заказа уже не здоровался заново.
            greetingShownFor = order.id;
            ShowGreeting(order);
        }, pump);
    }

    private void ShowGreeting(Order order)
    {
        if (dialogue == null || order == null)
        {
            return;
        }

        // С гостем поговорили — машина больше не сигналит. Раньше она продолжала
        // гудеть после диалога (особенно у сюжетных гостей, которые стоят долго).
        if (truckArrival != null)
        {
            truckArrival.SilenceHonk();
        }

        switch (order.id)
        {
            case "kotleta": dialogue.Show(StoryDialogues.KotletaGreeting()); break;
            case "courier": dialogue.Show(StoryDialogues.CourierGreeting()); break;
            case "danila": dialogue.Show(StoryDialogues.DanilaGreeting()); break;
            case "red_pickup": dialogue.Show(StoryDialogues.PickupArrival()); break;
            default: dialogue.Show(StoryDialogues.RegularCarGreeting(order.liters)); break;
        }
    }

    // ================= ЗАПРАВКА =================

    /// <summary>Колонка отпустила liters л. Проверяем долю заказа и показываем реакцию.</summary>
    public void OnFuelDelivered(float liters)
    {
        Order order = CurrentOrder;
        if (order == null || CurrentStage != OrderStage.Refueling)
        {
            return;
        }

        FuelResult result = Classify(liters, order.liters);
        Debug.Log($"[Snowpaw Station] Налито {liters:0.0} л из {order.liters:0} — {result}.");

        if (dialogue != null)
        {
            DialogueScript reaction = order.id switch
            {
                "kotleta" => StoryDialogues.KotletaFuelReaction(result),
                "courier" => StoryDialogues.CourierFuelReaction(result),
                "danila" => StoryDialogues.DanilaFuelReaction(result),
                _ => StoryDialogues.RegularCarResult(result),
            };
            dialogue.Show(reaction);
        }

        if (result == FuelResult.Underfilled)
        {
            Debug.Log($"[Snowpaw Station] Заправка не завершена: налито только {liters:0.0} л из {order.liters:0}. Нужно не менее {MinimumAcceptedFuelRatio:P0}. Заказ остаётся текущим.");
            return;
        }

        AdvanceClock();

        // Клиент, который просит ещё и товар (Дядя Котлета — кофе), остаётся у колонки:
        // машина уезжает только после выдачи товара, в CompleteOrder.
        bool awaitsItem = order.isGuest && !string.IsNullOrEmpty(order.item);

        if (awaitsItem)
        {
            CurrentStage = OrderStage.AwaitingItem;
            Debug.Log($"[Snowpaw Station] Ждём товар: {Goods.DisplayName(order.item)} (полка → стойка → подтвердить).");

            // Подсказка после заправки: товар берут на полке и отдают на стойке — всё по [E].
            DialogueScript hint = DialogueBuilder.Create("item_hint", "[Магазин]");
            hint.Note($"Нужен {Goods.DisplayName(order.item)} на полке в магазине.");
            if (dialogue != null)
            {
                dialogue.Show(hint);
            }
        }
        else
        {
            CompleteOrder();
        }
    }

    private FuelResult Classify(float actual, float requested)
    {
        float ratio = actual / requested;
        if (ratio < MinimumAcceptedFuelRatio) return FuelResult.Underfilled;
        if (ratio < GoodFuelRatio) return FuelResult.Accepted;
        return ratio < OverfilledFuelRatio ? FuelResult.Perfect : FuelResult.Overfilled;
    }

    private void AdvanceClock()
    {
        servedCount++;
        // Часы идут от 09:00 к 18:00 ровно за всю запланированную очередь,
        // иначе длинная смена упиралась бы в 19:00 и позже.
        int total = Mathf.Max(1, plannedOrders);
        int hours = Mathf.Clamp(Mathf.RoundToInt(9f * servedCount / total), 0, 9);
        clockText = (9 + hours) + ":00";
    }

    // ================= МАГАЗИН =================

    /// <summary>Взять товар с полки. Один товар за раз, и только тот, что просят.</summary>
    public bool TakeGood(string goodId)
    {
        if (CurrentOrder == null || CurrentStage != OrderStage.AwaitingItem || ItemDelivered || !string.IsNullOrEmpty(CarriedGood))
        {
            return false;
        }

        if (CurrentOrder.item != goodId)
        {
            // Взять с полки что попало нельзя: клиент ждёт конкретный товар.
            return false;
        }

        CarriedGood = goodId;
        Debug.Log($"[Snowpaw Station] Товар в лапах: {Goods.DisplayName(goodId)}. Несите на стойку.");
        return true;
    }

    /// <summary>Подтвердить товар на стойке (рычаг кассы): товар выдан клиенту.</summary>
    public void ConfirmOnCounter()
    {
        if (CurrentOrder == null || CurrentStage != OrderStage.AwaitingItem)
        {
            return;
        }

        if (CarriedGood != CurrentOrder.item)
        {
            Debug.Log($"[Snowpaw Station] Не тот товар: нужен {Goods.DisplayName(CurrentOrder.item)}.");
            return;
        }

        bool kettleHot = StationHeatSystem.Active != null && StationHeatSystem.Active.CurrentHeat >= 25f;
        CarriedGood = null;
        ItemDelivered = true;

        if (dialogue != null)
        {
            switch (CurrentOrder.id)
            {
                case "kotleta":
                    dialogue.Show(StoryDialogues.KotletaItemReaction(kettleHot), delegate { OnItemReactionDone(); });
                    return;
                default:
                    CompleteOrder();
                    return;
            }
        }

        CompleteOrder();
    }

    private void OnItemReactionDone()
    {
        if (StoryDirector.Instance != null)
        {
            StoryDirector.Instance.Dialogue.Show(StoryDialogues.KotletaFarewell());
        }

        CompleteOrder();
    }

    internal bool CanSkipCurrentOrder =>
        DayLoopManager.Instance != null &&
        DayLoopManager.Instance.CurrentState == DayLoopManager.DayState.WorkShift && CurrentOrder != null;

    internal void SkipRemainingShift(DayLoopManager loop)
    {
        dialogue?.DiscardForDaySkip();
        truckArrival?.CancelArrival();
        loop.SkipRemainingShift();
    }

    internal bool TrySkipCurrentOrder()
    {
        if (!CanSkipCurrentOrder)
        {
            return false;
        }

        dialogue?.DiscardForDaySkip();
        StopArrivalRoutine();
        StopCompleteDialogueRoutine();

        truckArrival?.CancelArrival();
        CarriedGood = null;
        ItemDelivered = false;
        if (CurrentStage == OrderStage.Departing && (queue.Count == 0 || queue[0] != CurrentOrder))
        {
            // Заказ уже засчитан, но машина ещё уезжает перед запуском следующего.
            NextOrder();
            return true;
        }

        if (CurrentStage == OrderStage.Arriving || CurrentStage == OrderStage.Refueling)
        {
            AdvanceClock();
        }

        FinishCompletedOrder(CurrentOrder);
        return true;
    }

    private void CompleteOrder()
    {
        if (CurrentOrder == null || CurrentStage == OrderStage.Departing)
        {
            return;
        }

        CurrentStage = OrderStage.Departing;
        if (DialogueManager.IsActive)
        {
            StopCompleteDialogueRoutine();
            completeDialogueRoutine = StartCoroutine(WaitForDialogueThenComplete(CurrentOrder));
            return;
        }

        FinishCompletedOrder(CurrentOrder);
    }

    private System.Collections.IEnumerator WaitForDialogueThenComplete(Order order)
    {
        // К следующему кадру DialogueManager успеет открыть реплику из очереди.
        do
        {
            yield return null;
        }
        while (CurrentOrder == order && CurrentStage == OrderStage.Departing && DialogueManager.IsActive);

        completeDialogueRoutine = null;

        if (CurrentOrder == order && CurrentStage == OrderStage.Departing)
        {
            FinishCompletedOrder(order);
        }
    }

    private void FinishCompletedOrder(Order done)
    {
        if (queue.Count > 0 && queue[0].id == done.id)
        {
            queue.RemoveAt(0);
        }

        // DayLoopManager живёт только во дворе станции. Заказ же закрывают в магазине —
        // на кассе, где его нет. Без этой проверки подсчёт посетителей падал
        // с NullReferenceException и очередь заказов обрывалась навсегда.
        DayLoopManager loop = DayLoopManager.Instance;
        if (loop != null)
        {
            if (done.isGuest)
            {
                loop.NotifyGuestServed(done.id);
            }
            else
            {
                loop.NotifyRegularCarServed();
            }
        }

        bool shiftIsOn = loop == null || loop.CurrentState == DayLoopManager.DayState.WorkShift;
        if (shiftIsOn)
        {
            if (truckArrival != null && truckArrival.IsActive)
            {
                truckArrival.Depart(NextOrder);
            }
            else
            {
                NextOrder();
            }
        }
    }

    // Заглушки дня 3 (красный пикап) — следующий этап.
    public void MarkPickupWarmed() { }
    public void MarkPickupDone() { }

    // ================= КОЛОНКИ / МАГАЗИН В РАНТАЙМЕ =================

    // Четыре колонки заправки: два острова по две колонки, координаты из меша gas_station.fbx.
    // Сцена уже содержит объекты FuelPump_1..4; таблица — запасной вариант, если их нет.
    private static readonly Vector3[] FallbackPumpPositions =
    {
        new Vector3(-6.12f, PumpGroundY, -2.87f),
        new Vector3(-6.12f, PumpGroundY, 2.97f),
        new Vector3(0.91f, PumpGroundY, -2.87f),
        new Vector3(0.91f, PumpGroundY, 2.97f),
    };

    /// <summary>Верх снежного пола: на нём стоят колонки и остальные объекты двора.</summary>
    private const float PumpGroundY = 0.5f;

    /// <summary>Радиус, в котором у колонки появляется табличка «[E] ...».</summary>
    private const float PumpPromptDistance = 2.2f;

    /// <summary>Колонки — только на улице (не в интерьере магазина).</summary>
    private void EnsurePumps(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded || scene.name.ToLowerInvariant().Contains("interior"))
        {
            return;
        }

        // Находим существующие колонки в активной сцене...
        List<GameObject> pumps = FindScenePumps();
        int created = 0;
        for (int i = pumps.Count; i < FallbackPumpPositions.Length; i++)
        {
            GameObject pump = new GameObject("FuelPump_" + (i + 1));
            pump.transform.position = FallbackPumpPositions[i];

            // Колонка — только точка взаимодействия: меш колонки уже есть в gas_station.fbx,
            // поэтому своего коллайдера у неё нет (иначе луч прицела ловил бы пустышку).
            pump.layer = 0;
            FuelPumpInteractable fuel = pump.AddComponent<FuelPumpInteractable>();
            fuel.Setup(i + 1);
            ProximityInteractable proximity = pump.AddComponent<ProximityInteractable>();
            proximity.Setup(PumpPromptDistance);
            runtimePumps.Add(pump);
            created++;
        }

        for (int i = 0; i < pumps.Count; i++)
        {
            FuelPumpInteractable fuel = pumps[i].GetComponent<FuelPumpInteractable>();
            if (fuel == null)
            {
                fuel = pumps[i].AddComponent<FuelPumpInteractable>();
                fuel.Setup(i + 1);
            }

            // Колонки в сцене могли быть расставлены вручную: доводим до нужного вида.
            ProximityInteractable proximity = pumps[i].GetComponent<ProximityInteractable>();
            if (proximity == null)
            {
                proximity = pumps[i].AddComponent<ProximityInteractable>();
            }

            proximity.Setup(PumpPromptDistance);
        }

        if (created > 0)
        {
            Debug.Log($"[Snowpaw Station] Создано колонок в рантайме: {created} (сцена не правится).");
        }
    }

    private static List<GameObject> FindScenePumps()
    {
        List<GameObject> result = new List<GameObject>();
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene scene = SceneManager.GetSceneAt(s);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                continue;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                // Колонки сцены — это FuelPump_1..4. Меш колонок внутри gas_station.fbx
                // (stat_fuel_dispenser_mirror) по имени не матчится, поэтому лишних объектов не будет.
                CollectByName(roots[i].transform, result, t =>
                {
                    string n = t.name.ToLowerInvariant();
                    return n.StartsWith("fuelpump_") || n.Contains("колонк") || n.Contains("runtimefuelpump");
                });
            }
        }

        result.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private static Transform FindPump(int pumpIndex)
    {
        List<GameObject> pumps = FindScenePumps();
        if (pumpIndex >= 0 && pumpIndex < pumps.Count)
        {
            return pumps[pumpIndex].transform;
        }

        string expectedName = "RuntimeFuelPump_" + (pumpIndex + 1);
        GameObject namedPump = GameObject.Find(expectedName);
        return namedPump != null ? namedPump.transform : null;
    }

    /// <summary>
    /// Точка магазина: в интерьере это корень новой модели, на улице — старая
    /// киосковая постройка (по имени «shop»/«kassa»).
    /// </summary>
    private static GameObject FindStationAnchor()
    {
        Transform interiorRoot = InteriorShopAnchors.FindRoot();
        if (interiorRoot != null)
        {
            return interiorRoot.gameObject;
        }

        List<GameObject> found = new List<GameObject>();
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene scene = SceneManager.GetSceneAt(s);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                continue;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                CollectByName(roots[i].transform, found, t => t.name.ToLowerInvariant().Contains("shop") || t.name.ToLowerInvariant().Contains("kassa"));
            }
        }

        return found.Count > 0 ? found[0] : null;
    }

    private static void CollectByName(Transform root, List<GameObject> sink, System.Predicate<Transform> match)
    {
        if (match(root))
        {
            sink.Add(root.gameObject);
            return;
        }

        for (int i = 0; i < root.childCount; i++)
        {
            CollectByName(root.GetChild(i), sink, match);
        }
    }

    /// <summary>
    /// Магазин живёт только в интерьерной сцене. Полка и стойка — не рантайм-кубы,
    /// а сама новая модель магазина (shop_interior_joined): интерактивные компоненты
    /// вешаются на её меши, поэтому подсказки висят на настоящих стеллаже и прилавке,
    /// а не на невидимых кубах, оставшихся от старого интерьера.
    /// </summary>
    private void EnsureShop(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded || !scene.name.ToLowerInvariant().Contains("interior"))
        {
            return;
        }

        // После выхода из магазина объекты уничтожены вместе со сценой, но остаются в списке:
        // чистим мёртвые ссылки, иначе при повторном заходе полка и стойка не создаются.
        runtimeShop.RemoveAll(go => go == null);

        if (runtimeShop.Count > 0)
        {
            return;
        }

        Renderer counter = InteriorShopAnchors.FindMesh(InteriorShopAnchors.CashDeskMesh);
        if (counter == null)
        {
            Debug.LogWarning(
                "[Snowpaw Station] Модель магазина не найдена: стойка с кассой не подключена.");
            return;
        }

        // На стеллажах стоит по товару-заглушке, каждый сам решает, показывать ли
        // подсказку (см. ShopGoodItem); на кассе — один общий маркер.
        AttachShopMarker(counter.gameObject, counter.gameObject.AddComponent<ShopCounterInteractable>());
        EnsureShopGoods();
        runtimeShop.Add(counter.gameObject);
        Debug.Log("[Snowpaw Station] Магазин подключён к модели интерьера: полки + стойка с кассой.");
    }

    /// <summary>
    /// Товары-заглушки на стеллажах shelf1 и shelf2. Стоят там всегда, независимо
    /// от заказа: ассортимент должен быть виден сразу, а не появляться из воздуха.
    /// Взять конкретный товар можно только под заказ — это решает ShopGoodItem.
    /// </summary>
    private void EnsureShopGoods()
    {
        int made = 0;
        for (int i = 0; i < ShopGoods.All.Length; i++)
        {
            if (ShopGoods.EnsureOne(ShopGoods.All[i]) != null)
            {
                made++;
            }
        }

        Debug.Log($"[Snowpaw Station] Товары на полках: {made} из {ShopGoods.All.Length}.");
    }

    /// <summary>
    /// Вешает маркер близости на меш модели. Слой не меняется: геометрия магазина
    /// участвует в проверке земли и столкновениях, и перенос её в слой Interactable
    /// выбил бы из них пол и стойки.
    /// </summary>
    private static void AttachShopMarker(GameObject target, IInteractable interactable)
    {
        if (interactable == null)
        {
            return;
        }

        // Меши модели импортированы статикой: без коллайдера габариты берутся из рендерера,
        // поэтому маркеру этого достаточно.
        ProximityInteractable.EnsureOn(target, 2.2f);
    }
}

/// <summary>Стойка с рычагом кассы: E — подтвердить товар (товар → клиенту).</summary>
[DisallowMultipleComponent]
public sealed class ShopCounterInteractable : MonoBehaviour, IInteractable
{
    public string GetInteractPrompt()
    {
        ServiceDirector service = ServiceDirector.Instance;

        // Стойка нужна только когда есть что подтверждать: без товара в лапах
        // подсказка на кассе бессмысленна и просто висит на виду.
        if (service == null || string.IsNullOrEmpty(service.CarriedGood) || service.ItemDelivered)
        {
            return "";
        }

        return $"пробить товар: {Goods.DisplayName(service.CarriedGood)} (касса)";
    }

    public void Interact()
    {
        ServiceDirector.Instance?.ConfirmOnCounter();
    }
}
