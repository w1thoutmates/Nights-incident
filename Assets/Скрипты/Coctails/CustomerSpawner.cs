using System.Collections.Generic;
using UnityEngine;

public class CustomerSpawner : MonoBehaviour
{
    public enum OrderStartMode { Nearby, Interact }

    [System.Serializable]
    public sealed class LoungeSeat
    {
        public Transform anchor;
        public Renderer chair;
        [Min(0), Tooltip("Height from the anchor to the cushion in chair-local units.")]
        public float seatHeight = .55f;
        public Transform approach;
        public Transform conversationTable;
        public BoxCollider glassSurface;

        public float WorldSeatHeight => chair.transform.TransformVector(Vector3.up * seatHeight).y;

        public bool IsUsable
        {
            get
            {
                if (!anchor || !anchor.gameObject.activeInHierarchy || !chair ||
                    !chair.enabled || !chair.gameObject.activeInHierarchy) return false;

                Vector3 seat = anchor.position + Vector3.up * WorldSeatHeight;
                return chair.bounds.Contains(seat);
            }
        }
    }

    [Header("Customers")]
    public Customer[] customerPrefabs;
    public BarSeat[] seats;
    public RecipeData[] availableRecipes;
    [SerializeField] private CashPayment cashPaymentPrefab;
    [SerializeField] private BoxCollider counterGlassSurface;

    [Header("Departure Tips")]
    [SerializeField, Range(0f, 1f)] private float departureTipChance = .3f;
    [SerializeField, Min(1)] private int minDepartureTip = 1;
    [SerializeField, Min(1)] private int maxDepartureTip = 3;

    internal BoxCollider CounterGlassSurface => counterGlassSurface;

    [Header("Routes")]
    public SimpleDoor entranceDoor;
    public Transform[] entryPath;
    public Transform menuLookTarget;
    public Transform[] servicePath;
    public Transform[] loungePath;
    public LoungeSeat[] loungeSpots;
    public Transform[] exitPath;
    public Transform exitDoorApproach;
    public Transform[] leftDeparturePath;
    public Transform[] rightDeparturePath;

    [Header("Shift")]
    public float minInterval = 15f;
    public float maxInterval = 30f;
    public bool spawnFirstImmediately = true;
    [Min(1)] public int maxVisitors = 5;
    [Min(0)] public float menuPause = 2.5f;
    [Min(0)] public float minDrinkTime = 28f;
    [Min(0)] public float maxDrinkTime = 55f;
    [Min(0)] public float conversationTime = 85f;
    public OrderStartMode orderStartMode;
    [Min(0.5f)] public float automaticOrderDistance = 3f;

    [Header("Visitor Gaze")]
    [SerializeField, Min(0f), Tooltip("Maximum eye-to-eye distance for visitors to look at the player. Set to zero to disable.")]
    private float playerLookDistance = 3.55f;

    private static CustomerSpawner _active;
    private readonly List<Customer> _visitors = new List<Customer>();
    private readonly HashSet<Transform> _loungeReservations = new HashSet<Transform>();
    private readonly Dictionary<Customer, Customer> _visitorPrefabs = new Dictionary<Customer, Customer>();
    private readonly HashSet<Customer> _plannedGuestsInside = new HashSet<Customer>();
    private ShiftPreset.PlannedVisit[] _plannedVisits;
    private List<RecipeData> _shiftMenu;
    private BarPhone _phone;
    private readonly HashSet<IngredientData> _availableIngredients = new();
    private bool _usesShiftSchedule;
    private int _nextVisit;
    private int _serviceLimit;
    private int _plannedArrivalInterval;
    private Customer _traveller;
    private Customer _activeOrder;
    private Customer _paymentGuest;
    private FirstPersonController _bartender;
    private float _timer;
    private bool _leaveLeft;

    public static bool IsCustomerDialogueActive => _active &&
        (_active._paymentGuest || (_active._activeOrder && _active._activeOrder.IsOrdering));
    public static RecipeData ActiveRecipe => _active && _active._activeOrder && _active._activeOrder.CanServe
        ? _active._activeOrder.order : null;
    internal bool UsesManualOrder => orderStartMode == OrderStartMode.Interact;

    internal int CompanyWaitSeconds { get; private set; }
    internal int ConversationSeconds { get; private set; }
    internal int PlannedServedCount { get; private set; }
    private readonly HashSet<Container> _guestGlasses = new HashSet<Container>();
    internal IReadOnlyCollection<Container> GuestGlasses => _guestGlasses;
    internal int PlannedGuestCount => _plannedVisits?.Length ?? 0;
    internal bool PlannedShiftDrained => _plannedVisits != null && _nextVisit == _plannedVisits.Length &&
        PlannedServedCount == _plannedVisits.Length && _plannedGuestsInside.Count == 0;
    internal bool DialogueInProgress => _paymentGuest || (GameManager.Instance &&
        GameManager.Instance.dialogueManager && GameManager.Instance.dialogueManager.isDialogueActive);
    internal bool HasVisitorRoutes => entryPath != null && entryPath.Length >= 2 && entryPath[0] &&
        exitPath != null && exitPath.Length > 0 && seats != null && System.Array.Exists(seats, seat => seat && seat.isActiveAndEnabled);

    private bool ServicePaused => _usesShiftSchedule && (_plannedVisits == null || PlannedServedCount >= _serviceLimit);

    internal void UseShiftSchedule(BarPhone phone)
    {
        _usesShiftSchedule = true;
        _phone = phone;
    }

    internal void PrepareShift(ShiftPreset preset)
    {
        _plannedVisits = preset.ResolveVisits();
        _shiftMenu = preset.menu;
        _plannedArrivalInterval = preset.arrivalInterval.value;
        CompanyWaitSeconds = preset.companyWait.value;
        ConversationSeconds = preset.conversation.value;
        _nextVisit = 0;
        _serviceLimit = 0;
        PlannedServedCount = 0;
        _guestGlasses.Clear();
        _timer = spawnFirstImmediately ? 1.5f : NextInterval();
    }

    // Stop taking orders at the next story cue, including during the payment dialogue.
    internal void AllowServiceUntil(int servedGuests) => _serviceLimit = servedGuests;

    internal void MarkServed(Customer customer)
    {
        if (_plannedGuestsInside.Contains(customer)) PlannedServedCount++;
    }

    internal void MarkOutside(Customer customer) => _plannedGuestsInside.Remove(customer);

    internal void TrackGuestGlass(Container glass) => _guestGlasses.Add(glass);

    private void OnEnable()
    {
        _active = this;
        _timer = spawnFirstImmediately ? 1.5f : NextInterval();
    }

    private void Start()
    {
        _bartender = FindFirstObjectByType<FirstPersonController>();
    }

    private void OnDisable()
    {
        if (_active == this) _active = null;
        if (_activeOrder) ReleaseOrder(_activeOrder);
        if (_paymentGuest) EndPaymentDialogue(_paymentGuest, true);

        if (_bartender) _bartender.EndDialogueFocus();

        foreach (Customer customer in _visitors)
            if (customer) Destroy(customer.gameObject);
        _visitors.Clear();
        _plannedGuestsInside.Clear();
        _visitorPrefabs.Clear();
        _loungeReservations.Clear();
        _activeOrder = null;
        _traveller = null;
    }

    private void Update()
    {
        if (_paymentGuest || (_activeOrder && _activeOrder.IsOrdering))
        {
            DialogueManager dialogue = GameManager.Instance ? GameManager.Instance.dialogueManager : null;
            if (!dialogue || !dialogue.isDialogueActive)
            {
                if (_paymentGuest) EndPaymentDialogue(_paymentGuest, false);
                if (_activeOrder && _activeOrder.IsOrdering) FinishOrder(_activeOrder);
            }
        }

        if (ServicePaused || (_phone && _phone.BlocksService) || (_usesShiftSchedule && _nextVisit >= PlannedGuestCount)) return;

        _timer -= Time.deltaTime;
        int guestsInside = _usesShiftSchedule ? _plannedGuestsInside.Count : _visitors.Count;
        if (_timer > 0f || _traveller || guestsInside >= maxVisitors || !HasVisitorRoutes ||
            (entranceDoor && entranceDoor.isDoorLocked)) return;

        BarSeat seat = GetFreeSeat();
        if (!seat) return;

        if (_usesShiftSchedule)
        {
            ShiftPreset.PlannedVisit visit = _plannedVisits[_nextVisit];
            RecipeData recipe = visit.Recipe ? visit.Recipe : ChooseAvailableRecipe();
            if (!recipe)
            {
                _timer = 1f;
                return;
            }
            SpawnVisitor(seat, visit.Guest, recipe, _nextVisit, visit.DrinkSeconds);
            _nextVisit++;
        }
        else
        {
            if (customerPrefabs == null || customerPrefabs.Length == 0 ||
                availableRecipes == null || availableRecipes.Length == 0) return;

            Customer prefab = PickVisitorPrefab();
            RecipeData recipe = availableRecipes[Random.Range(0, availableRecipes.Length)];
            if (prefab && recipe)
            {
                int guestIndex = 0;
                while (_visitors.Exists(guest => guest && guest.GuestIndex == guestIndex))
                    guestIndex++;
                SpawnVisitor(seat, prefab, recipe, guestIndex, null);
            }
        }
        _timer = NextInterval();
    }

    private RecipeData ChooseAvailableRecipe()
    {
        if (!_phone || !_phone.isActiveAndEnabled) return _shiftMenu[Random.Range(0, _shiftMenu.Count)];
        _availableIngredients.Clear();
        foreach (Bottle bottle in FindObjectsByType<Bottle>(FindObjectsSortMode.None))
            if (bottle.isActiveAndEnabled && bottle.HasLiquidForPour())
                _availableIngredients.Add(bottle.ingredient);

        RecipeData choice = null;
        int candidates = 0;
        foreach (RecipeData recipe in _shiftMenu)
        {
            if (!recipe.entries.TrueForAll(entry => _availableIngredients.Contains(entry.ingredient))) continue;
            if (Random.Range(0, ++candidates) == 0) choice = recipe;
        }
        return choice;
    }

    private void SpawnVisitor(BarSeat seat, Customer prefab, RecipeData recipe, int guestIndex, int? plannedDrinkSeconds)
    {
        Transform entrance = entryPath[0];
        Customer customer = Instantiate(prefab, entrance.position, entrance.rotation);
        customer.name = prefab.name;
        _visitors.Add(customer);
        ClaimRoute(customer);
        if (plannedDrinkSeconds.HasValue) _plannedGuestsInside.Add(customer);
        else _visitorPrefabs.Add(customer, prefab);
        customer.BeginVisit(this, seat, recipe, guestIndex, plannedDrinkSeconds);
    }

    internal bool TryGetPlayerLookDirection(Transform visitor, Vector3 eyes, out Vector3 direction)
    {
        direction = Vector3.zero;
        if (playerLookDistance <= 0f || !_bartender) return false;

        GameObject playerEyes = _bartender.CinemachineCameraTarget;
        if (!playerEyes || !playerEyes.activeInHierarchy) return false;

        Vector3 playerPosition = playerEyes.transform.position;
        direction = playerPosition - eyes;
        if (direction.sqrMagnitude > playerLookDistance * playerLookDistance ||
            Vector3.Dot(visitor.forward, direction) <= 0f)
            return false;

        return !Physics.Linecast(playerPosition, eyes, out RaycastHit hit,
                   Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
               hit.collider.transform.IsChildOf(visitor);
    }

    internal bool CanBeginOrder(Customer customer, bool automatic)
    {
        if (ServicePaused || _activeOrder || _paymentGuest || !_bartender || !_bartender.isActiveAndEnabled || !_bartender.Grounded)
            return false;
        if (_bartender.interaction && _bartender.interaction.IsHoldingItem) return false;
        if (GameManager.Instance && GameManager.Instance.dialogueManager &&
            GameManager.Instance.dialogueManager.isDialogueActive) return false;

        Camera camera = Camera.main;
        if (!camera) return false;
        Vector3 offset = customer.FocusPosition - camera.transform.position;
        if (offset.sqrMagnitude > automaticOrderDistance * automaticOrderDistance) return false;
        if (Vector3.Dot(customer.transform.forward, -offset) < 0.1f) return false;
        if (automatic && Vector3.Dot(camera.transform.forward, offset.normalized) < 0.35f) return false;
        if (Physics.Linecast(camera.transform.position, customer.FocusPosition, out RaycastHit hit,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            !hit.collider.transform.IsChildOf(customer.transform))
            return false;
        return true;
    }

    internal bool TryBeginOrder(Customer customer, bool automatic)
    {
        if (!CanBeginOrder(customer, automatic)) return false;
        _activeOrder = customer;
        customer.BeginOrderDialogue();
        _bartender.BeginDialogueFocus(customer);
        DialogueManager dialogue = GameManager.Instance ? GameManager.Instance.dialogueManager : null;
        if (dialogue && dialogue.subText)
            dialogue.StartDialogue(customer.order.GetOrderDialogue(), onComplete: () => FinishOrder(customer));
        else
            FinishOrder(customer);
        return true;
    }

    private void FinishOrder(Customer customer)
    {
        if (_activeOrder != customer || !customer) return;
        if (_bartender) _bartender.EndDialogueFocus();
        customer.FinishOrderDialogue();
        if (GameManager.Instance && GameManager.Instance.objectiveManager)
            GameManager.Instance.objectiveManager.ShowRecipeObjective(customer.order, customer.GuestLabel);
    }

    internal bool IsPaymentDialogueFor(Customer customer) => _paymentGuest == customer;

    internal bool TryPlacePayment(BarSeat seat, int amount)
    {
        return seat && seat.TryPlacePayment(cashPaymentPrefab, amount);
    }

    internal int RollDepartureTip()
    {
        if (!cashPaymentPrefab || departureTipChance <= 0f ||
            (departureTipChance < 1f && Random.value >= departureTipChance)) return 0;
        return Random.Range(minDepartureTip, Mathf.Max(minDepartureTip, maxDepartureTip) + 1);
    }

    internal void BeginPaymentDialogue(Customer customer, RecipeData servedRecipe, int paid)
    {
        DialogueManager dialogue = GameManager.Instance ? GameManager.Instance.dialogueManager : null;
        if (!dialogue || !dialogue.isActiveAndEnabled || !dialogue.subText) return;

        _paymentGuest = customer;
        if (_bartender) _bartender.BeginDialogueFocus(customer);
        dialogue.StartDialogue(servedRecipe.GetPaymentDialogue(paid),
            onComplete: () => EndPaymentDialogue(customer, false));
    }

    private void EndPaymentDialogue(Customer customer, bool stopDialogue)
    {
        if (_paymentGuest != customer) return;
        _paymentGuest = null;
        if (_bartender) _bartender.EndDialogueFocus();
        if (stopDialogue && GameManager.Instance && GameManager.Instance.dialogueManager)
            GameManager.Instance.dialogueManager.StopDialogue();
    }

    internal void ReleaseOrder(Customer customer)
    {
        if (_activeOrder != customer) return;
        if (customer.IsOrdering)
        {
            if (_bartender) _bartender.EndDialogueFocus();
            if (GameManager.Instance && GameManager.Instance.dialogueManager)
                GameManager.Instance.dialogueManager.StopDialogue();
        }
        if (GameManager.Instance && GameManager.Instance.objectiveManager)
            GameManager.Instance.objectiveManager.ClearRecipeObjective(customer.order);
        _activeOrder = null;
    }

    internal bool ClaimRoute(Customer customer)
    {
        if (_traveller && _traveller != customer) return false;
        _traveller = customer;
        return true;
    }

    internal void ReleaseRoute(Customer customer)
    {
        if (_traveller == customer) _traveller = null;
    }

    internal bool HasPotentialCompany(Customer guest)
    {
        if (_nextVisit < PlannedGuestCount) return true;
        foreach (Customer candidate in _plannedGuestsInside)
            if (candidate && candidate != guest && candidate.CanStillComeToLounge) return true;
        return false;
    }

    internal Customer ConversationPartner(Customer guest)
    {
        foreach (Customer candidate in _visitors)
        {
            if (!candidate || candidate == guest || !candidate.LoungeSpot || !candidate.IsOpenToConversation) continue;
            if (guest.LoungeTable || candidate.LoungeTable)
            {
                if (guest.LoungeTable && guest.LoungeTable == candidate.LoungeTable)
                    return candidate;
            }
            else if ((candidate.transform.position - guest.transform.position).sqrMagnitude <= 4f)
                return candidate;
        }
        return null;
    }

    internal LoungeSeat ClaimLoungeSpot(Customer guest, out List<Vector3> route)
    {
        route = null;
        if (loungeSpots == null) return null;

        LoungeSeat chosen = null;
        float totalWeight = 0f;
        bool chosenWithCompany = false;
        foreach (LoungeSeat spot in loungeSpots)
        {
            if (spot == null || !spot.IsUsable || _loungeReservations.Contains(spot.anchor)) continue;
            bool hasCompany = spot.conversationTable &&
                _visitors.Exists(visitor => visitor && visitor != guest && visitor.LoungeTable == spot.conversationTable);
            if (chosenWithCompany && !hasCompany) continue;
            List<Vector3> candidate = guest.FindLoungeRoute(spot, out float length);
            if (candidate == null) continue;

            if (hasCompany && !chosenWithCompany)
            {
                chosen = null;
                totalWeight = 0f;
                chosenWithCompany = true;
            }
            float weight = 1f / Mathf.Max(1f, length);
            totalWeight += weight;
            if (chosen != null && Random.value * totalWeight >= weight) continue;
            chosen = spot;
            route = candidate;
        }

        if (chosen != null) _loungeReservations.Add(chosen.anchor);
        return chosen;
    }

    internal void ReleaseLoungeSpot(Transform spot)
    {
        if (spot) _loungeReservations.Remove(spot);
    }

    internal Transform[] NextDeparturePath()
    {
        _leaveLeft = !_leaveLeft;
        Transform[] path = _leaveLeft ? leftDeparturePath : rightDeparturePath;
        return path != null && path.Length > 0 ? path : _leaveLeft ? rightDeparturePath : leftDeparturePath;
    }

    internal void Unregister(Customer customer, Transform loungeSpot)
    {
        EndPaymentDialogue(customer, true);
        ReleaseOrder(customer);
        ReleaseRoute(customer);
        ReleaseLoungeSpot(loungeSpot);
        _visitors.Remove(customer);
        _plannedGuestsInside.Remove(customer);
        _visitorPrefabs.Remove(customer);
    }

    private Customer PickVisitorPrefab()
    {
        Customer unused = null;
        Customer fallback = null;
        int unusedCount = 0;
        int count = 0;
        foreach (Customer prefab in customerPrefabs)
        {
            if (!prefab) continue;
            if (Random.Range(0, ++count) == 0) fallback = prefab;
            if (!_visitorPrefabs.ContainsValue(prefab) && Random.Range(0, ++unusedCount) == 0)
                unused = prefab;
        }
        return unused ? unused : fallback;
    }

    private float NextInterval() => _usesShiftSchedule ? _plannedArrivalInterval :
        Random.Range(minInterval, Mathf.Max(minInterval, maxInterval));

    private BarSeat GetFreeSeat()
    {
        if (seats == null) return null;
        foreach (BarSeat seat in seats)
            if (seat && seat.isActiveAndEnabled && seat.IsFree) return seat;
        return null;
    }
}
