using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Random = UnityEngine.Random;

public static class Economy
{
    public static event Action<int> OnMoneyChanged;
    public static event Action<int> OnCashCollected;
    public static event Action<int> OnEarningsAdded;

    internal static void CollectCash(int amount)
    {
        AddEarnings(amount);
        OnCashCollected?.Invoke(amount);
    }

    internal static void AddEarnings(int amount)
    {
        Money += amount;
        OnEarningsAdded?.Invoke(amount);
    }

    private static int _money;
    public static int Money
    {
        get => _money;
        set
        {
            if (_money == value) return;
            _money = value;
            OnMoneyChanged?.Invoke(_money);
        }
    }
}

[RequireComponent(typeof(Collider))]
public class Customer : MonoBehaviour
{
    private enum VisitPhase { Travelling, WaitingToOrder, Ordering, WaitingForDrink, Drinking }

    public RecipeData order;
    public bool showRecipeHint = true;
    public TMP_Text orderLabel;
    public float patience = 90f;
    [Range(0f, 1f)] public float minScoreToPay = 0.3f;

    [Header("Visitor")]
    [Min(0.1f)] public float walkSpeed = 1.45f;
    [Min(30)] public float turnSpeed = 440f;
    [SerializeField, Min(0.1f)] private float walkAcceleration = 4.5f;
    public Transform eyeTarget;
    public VisitorPose pose;

    public BarSeat Seat { get; set; }
    internal int GuestIndex { get; private set; }
    public string GuestLabel => $"Гость №{GuestIndex + 1}";
    internal Transform LoungeSpot => _phase == VisitPhase.Drinking && _loungeSeat != null && _loungeSeat.IsUsable
        ? _loungeSeat.anchor : null;
    internal Transform LoungeTable => LoungeSpot ? _loungeSeat.conversationTable : null;
    internal Vector3 SocialFocus => FocusPosition;
    internal bool CanStillComeToLounge => !_leaving && _phase != VisitPhase.Drinking;
    internal bool IsOpenToConversation => !_leaving && (!_isPlanned || (_spawner.ConversationSeconds > 0 &&
        (!_conversationUntil.HasValue || Time.time < _conversationUntil.Value)));
    public bool IsServed { get; private set; }
    public bool IsOrdering => _spawner && _phase == VisitPhase.Ordering;
    public bool CanStartOrder => _spawner && _spawner.UsesManualOrder &&
        _phase == VisitPhase.WaitingToOrder && _spawner.CanBeginOrder(this, false);
    public bool CanServe => !IsServed && order && (!_spawner || _phase == VisitPhase.WaitingForDrink);
    public Vector3 FocusPosition => (pose ? pose.EyePosition : null) ??
        (eyeTarget ? eyeTarget.position : transform.position + Vector3.up * 1.57f);

    private CustomerSpawner _spawner;
    private Transform[] _streetPath;
    private bool _isPlanned;
    private int _plannedDrinkSeconds;
    private float? _conversationUntil;
    private bool _leaving;
    private VisitPhase _phase;
    private float _elapsed;
    private RecipeData _shownOrder;
    private CustomerSpawner.LoungeSeat _loungeSeat;
    private Chair _occupiedChair;
    private Container _servedGlass;
    private readonly List<Collider> _servedGlassColliders = new List<Collider>();
    private (bool kinematic, bool gravity, RigidbodyInterpolation interpolation) _servedGlassPhysics;
    private SimpleDoor _passageDoor;
    private AudioSource _stepAudio;

    internal void BeginVisit(CustomerSpawner spawner, BarSeat seat, RecipeData recipe, int guestIndex,
        int? plannedDrinkSeconds, Transform[] streetPath)
    {
        _spawner = spawner;
        _streetPath = streetPath;
        if (pose) pose.Spawner = spawner;
        _isPlanned = plannedDrinkSeconds.HasValue;
        _plannedDrinkSeconds = plannedDrinkSeconds.GetValueOrDefault();
        GuestIndex = guestIndex;
        Seat = seat;
        order = recipe;
        seat.Occupant = this;
        if (orderLabel) orderLabel.text = string.Empty;
        StartCoroutine(Visit());
    }

    private void Update()
    {
        if (!_spawner)
        {
            if (_shownOrder != order) RefreshLabel();
            if (CanServe && (_elapsed += Time.deltaTime) >= patience) Destroy(gameObject);
            return;
        }

        if (_phase == VisitPhase.WaitingToOrder && !_spawner.UsesManualOrder)
            _spawner.TryBeginOrder(this, true);
    }

    public bool TryStartOrder() => CanStartOrder && _spawner.TryBeginOrder(this, false);

    internal void BeginOrderDialogue() => _phase = VisitPhase.Ordering;
    internal void FinishOrderDialogue() => _phase = VisitPhase.WaitingForDrink;

    public bool TryServe(Container glass)
    {
        if (!CanServe || !glass || glass.isShaker || glass.IsDirty || glass.Total < 1f) return false;
        RecipeData servedRecipe = order;
        if (glass.GetRecipeMismatch(servedRecipe) != null) return false;

        float score = glass.Evaluate(servedRecipe);
        int totalPaid = score >= minScoreToPay ? Mathf.RoundToInt(servedRecipe.price * score) : 0;

        if (totalPaid > 0 && (!_spawner || !_spawner.TryPlacePayment(Seat, totalPaid)))
            return false;

        IsServed = true;
        if (_spawner)
        {
            _spawner.ReleaseOrder(this);
            _spawner.MarkServed(this);
        }
        order = null;
        RefreshLabel();
        if (_spawner) _spawner.BeginPaymentDialogue(this, servedRecipe, totalPaid);
        else Destroy(gameObject, 1f);
        return true;
    }

    internal void FaceDialoguePartner(Vector3 position)
    {
        Vector3 direction = Vector3.ProjectOnPlane(position - transform.position, Vector3.up);
        if (direction.sqrMagnitude <= 0.0004f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction),
            turnSpeed * Time.unscaledDeltaTime);
    }

    public void TakeServedGlass(Container glass)
    {
        if (!glass) return;
        if (!_spawner)
        {
            Destroy(glass.gameObject);
            return;
        }

        _servedGlass = glass;
        glass.GetComponentsInChildren(false, _servedGlassColliders);
        for (int i = _servedGlassColliders.Count - 1; i >= 0; i--)
        {
            Collider collider = _servedGlassColliders[i];
            if (collider.enabled) collider.enabled = false;
            else _servedGlassColliders.RemoveAt(i);
        }
        if (glass.TryGetComponent(out Rigidbody body))
        {
            _servedGlassPhysics = (body.isKinematic, body.useGravity, body.interpolation);
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.None;
        }

        if (pose) pose.HoldGlass(glass.transform);
        else
        {
            glass.transform.SetParent(transform, true);
            glass.transform.SetLocalPositionAndRotation(new Vector3(.16f,1.02f,.18f), Quaternion.identity);
        }
    }

    private IEnumerator Visit()
    {
        BarSeat serviceSeat = Seat;
        Transform[] entryPath = _spawner.entryPath;
        int outsideApproach = FindWaypoint(entryPath, _spawner.entryDoorApproach);
        int insideApproach = FindWaypoint(entryPath, _spawner.exitDoorApproach);
        if (outsideApproach < 0) outsideApproach = 0;
        if (insideApproach <= outsideApproach) insideApproach = entryPath.Length - 1;
        var sidewalk = new List<Vector3>(_streetPath.Length + 1);
        for (int i = _streetPath.Length - 1; i >= 0; i--)
            if (_streetPath[i]) sidewalk.Add(_streetPath[i].position);
        sidewalk.Add(entryPath[0].position);
        yield return WalkRoute(sidewalk);
        yield return ClaimRoute();
        yield return WalkPath(entryPath, 1, outsideApproach + 1);
        yield return OpenDoor();
        yield return WalkPath(entryPath, outsideApproach + 1, insideApproach + 1);
        CloseDoor();

        List<Vector3> serviceRoute;
        while ((serviceRoute = FindIndoorRoute(transform.position, serviceSeat.Position, out _)) == null)
            yield return new WaitForSeconds(.25f);
        yield return WalkRoute(serviceRoute);
        yield return TurnTowards(serviceSeat.Rotation * Vector3.forward);
        _spawner.FinishArrival(this);

        if (_spawner.menuLookTarget)
        {
            if (pose) pose.MenuLookTarget = _spawner.menuLookTarget.position;
            yield return TurnTowards(_spawner.menuLookTarget.position - transform.position);
        }
        yield return new WaitForSeconds(_spawner.menuPause);
        if (pose) pose.MenuLookTarget = null;
        yield return TurnTowards(serviceSeat.Rotation * Vector3.forward);

        _phase = VisitPhase.WaitingToOrder;
        float deadline = Time.time + patience;
        yield return new WaitUntil(() => _phase != VisitPhase.WaitingToOrder || (!_isPlanned && Time.time >= deadline));
        if (_phase != VisitPhase.WaitingToOrder)
        {
            yield return new WaitUntil(() => _phase == VisitPhase.WaitingForDrink);
            deadline = Time.time + patience;
            yield return new WaitUntil(() => IsServed || (!_isPlanned && Time.time >= deadline));
            if (!IsServed) _spawner.ReleaseOrder(this);
        }
        order = null;

        if (IsServed)
        {
            yield return new WaitWhile(() => _spawner.IsPaymentDialogueFor(this));
            _phase = VisitPhase.Travelling;
            yield return ClaimRoute();
            _loungeSeat = _spawner.ClaimLoungeSpot(this, out List<Vector3> loungeRoute);
            if (_loungeSeat != null)
            {
                ReleaseSeat();
                yield return WalkRoute(loungeRoute);
                yield return TurnTowards(_loungeSeat.anchor.forward);
            }
            _spawner.ReleaseRoute(this);

            _phase = VisitPhase.Drinking;
            if (_loungeSeat != null && _loungeSeat.IsUsable)
            {
                if (!_loungeSeat.chair.TryGetComponent(out _occupiedChair))
                    _occupiedChair = _loungeSeat.chair.gameObject.AddComponent<Chair>();
                _occupiedChair.isChairOccupied = true;
            }
            if (pose)
            {
                pose.IsDrinking = true;
                pose.IsSeated = _loungeSeat != null && _loungeSeat.IsUsable;
                if (pose.IsSeated) pose.SeatHeight = _loungeSeat.WorldSeatHeight;
            }

            float drinkSeconds = _isPlanned ? _plannedDrinkSeconds :
                Random.Range(_spawner.minDrinkTime, Mathf.Max(_spawner.minDrinkTime, _spawner.maxDrinkTime));
            float drinkUntil = Time.time + drinkSeconds;
            float leaveAt = drinkUntil;
            float waitUntil = drinkUntil + _spawner.CompanyWaitSeconds;
            while (true)
            {
                float now = Time.time;
                Transform loungeSpot = LoungeSpot;
                Customer partner = loungeSpot && IsOpenToConversation ? _spawner.ConversationPartner(this) : null;
                if (now >= leaveAt && (!_isPlanned || _conversationUntil.HasValue ||
                    !loungeSpot || !IsOpenToConversation || now >= waitUntil || (!partner && !_spawner.HasPotentialCompany(this))))
                    break;

                if (partner && !_conversationUntil.HasValue)
                {
                    float conversationSeconds = _isPlanned ? _spawner.ConversationSeconds : _spawner.conversationTime;
                    _conversationUntil = now + conversationSeconds;
                    leaveAt = Mathf.Max(leaveAt, _conversationUntil.Value);
                }
                if (pose)
                {
                    pose.IsDrinking = now < drinkUntil;
                    pose.LookTarget = partner ? partner.SocialFocus : (Vector3?)null;
                    pose.DrinkingPartner = partner ? partner.pose : null;
                    float? readySince = pose.ConversationReadySince;
                    float? partnerReadySince = partner && partner.pose ? partner.pose.ConversationReadySince : null;
                    pose.IsTalking = readySince.HasValue && partnerReadySince.HasValue &&
                        ((Mathf.FloorToInt((Time.time - Mathf.Max(readySince.Value, partnerReadySince.Value)) / 5f) & 1) ==
                        (GuestIndex < partner.GuestIndex ? 0 : 1));
                }
                yield return null;
            }

            if (pose)
            {
                pose.IsDrinking = false;
                pose.DrinkingPartner = null;
                pose.IsTalking = false;
                pose.LookTarget = null;
                yield return new WaitWhile(() => pose && pose.IsFinishingGesture);
            }
        }

        _leaving = true;
        if (IsServed) LeaveGlass(serviceSeat);
        yield return Depart();
        yield return new WaitWhile(InPlayerView);
        Destroy(gameObject);
    }

    private IEnumerator Depart()
    {
        int tip = IsServed ? _spawner.RollDepartureTip() : 0;
        Transform[] exitPath = _spawner.exitPath;
        int doorApproach = Mathf.Max(0, FindWaypoint(exitPath, _spawner.exitDoorApproach));
        Vector3 insideDoor = exitPath[doorApproach].position;
        Vector3 start = _loungeSeat != null ? ChairApproach(_loungeSeat) : transform.position;
        List<Vector3> toDoor;
        while (true)
        {
            yield return ClaimRoute();
            toDoor = FindIndoorRoute(start, insideDoor, out _);
            if (toDoor != null) break;
            _spawner.ReleaseRoute(this);
            yield return new WaitForSeconds(.25f);
        }

        BarSeat tipSeat = null;
        List<Vector3> toTip = null;
        if (tip > 0)
            tipSeat = FindTipSeat(start, insideDoor, ref toDoor, out toTip);

        _phase = VisitPhase.Travelling;
        if (pose && pose.IsSeated)
        {
            pose.IsSeated = false;
            yield return new WaitWhile(() => pose && pose.isActiveAndEnabled && pose.IsStandingUp);
        }
        if (_loungeSeat != null)
        {
            yield return WalkRoute(new[] { start });
            ClearChairOccupancy();
            _spawner.ReleaseLoungeSpot(_loungeSeat.anchor);
            _loungeSeat = null;
        }
        if (tipSeat)
        {
            yield return WalkRoute(toTip);
            yield return TurnTowards(tipSeat.Rotation * Vector3.forward);
            _spawner.TryPlacePayment(tipSeat, tip);
        }
        ReleaseSeat();

        yield return WalkRoute(toDoor);
        yield return OpenDoor();
        int outsideApproach = FindWaypoint(exitPath, _spawner.entryDoorApproach);
        if (outsideApproach <= doorApproach) outsideApproach = exitPath.Length - 1;
        yield return WalkPath(exitPath, doorApproach + 1, outsideApproach + 1);
        CloseDoor();
        yield return WalkPath(exitPath, outsideApproach + 1, exitPath.Length);
        if (_isPlanned) _spawner.MarkOutside(this);
        _spawner.ReleaseRoute(this);
        yield return WalkPath(_streetPath, 0, _streetPath.Length);
    }

    private BarSeat FindTipSeat(Vector3 from, Vector3 insideDoor, ref List<Vector3> toDoor, out List<Vector3> toTip)
    {
        toTip = null;
        if (_spawner.seats == null) return null;

        BarSeat nearest = null;
        float shortest = float.PositiveInfinity;
        foreach (BarSeat seat in _spawner.seats)
        {
            if (!seat || !seat.isActiveAndEnabled || !seat.HasCashPoint || (!seat.IsFree && seat.Occupant != this))
                continue;

            List<Vector3> candidate = FindIndoorRoute(from, seat.Position, out float distance);
            if (candidate == null || distance >= shortest) continue;
            List<Vector3> exit = FindIndoorRoute(seat.Position, insideDoor, out float exitDistance);
            if (exit == null || distance + exitDistance >= shortest) continue;

            toTip = candidate;
            toDoor = exit;
            nearest = seat;
            shortest = distance + exitDistance;
        }
        return nearest;
    }

    private void LeaveGlass(BarSeat serviceSeat)
    {
        Container glass = _servedGlass;
        _servedGlass = null;
        if (pose) pose.ReleaseGlass();
        if (!glass) return;

        glass.MarkDirty();
        if (_isPlanned) _spawner.TrackGuestGlass(glass);
        glass.transform.SetParent(null, true);
        glass.transform.rotation = Quaternion.identity;
        Bounds bounds = glass.TryGetComponent(out Renderer renderer)
            ? renderer.bounds
            : new Bounds(glass.transform.position, Vector3.one * .1f);

        BoxCollider surface = _loungeSeat?.glassSurface;
        Vector3 position;
        if (surface && surface.enabled && surface.gameObject.activeInHierarchy)
            position = FindGlassPosition(surface, transform.position, bounds);
        else if (_spawner.CounterGlassSurface && serviceSeat)
            position = FindGlassPosition(_spawner.CounterGlassSurface, serviceSeat.GlassRestPreference, bounds);
        else
            position = transform.position + transform.forward * .4f;

        glass.transform.position += position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        if (glass.TryGetComponent(out Rigidbody body))
        {
            body.position = glass.transform.position;
            body.rotation = glass.transform.rotation;
            body.isKinematic = _servedGlassPhysics.kinematic;
            body.useGravity = _servedGlassPhysics.gravity;
            body.interpolation = _servedGlassPhysics.interpolation;
        }
        foreach (Collider collider in _servedGlassColliders)
            if (collider) collider.enabled = true;
        _servedGlassColliders.Clear();
    }

    private static Vector3 FindGlassPosition(BoxCollider surface, Vector3 preference, Bounds glass)
    {
        Transform table = surface.transform;
        Vector3 half = surface.size * .5f;
        Vector3 preferred = table.InverseTransformPoint(preference) - surface.center;
        preferred.x = Mathf.Clamp(preferred.x, -half.x * .65f, half.x * .65f);
        preferred.y = half.y;
        preferred.z = Mathf.Clamp(preferred.z, -half.z * .65f, half.z * .65f);
        Vector3 origin = table.TransformPoint(surface.center + preferred) + Vector3.up * .01f;
        float spacing = Mathf.Max(glass.size.x, glass.size.z) + .025f;

        Physics.SyncTransforms();
        for (int ring = 0; ring <= 3; ring++)
        for (int x = -ring; x <= ring; x++)
        for (int z = -ring; z <= ring; z++)
        {
            if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) != ring) continue;
            Vector3 point = origin + (table.right * x + table.forward * z) * spacing;
            Vector3 offset = table.InverseTransformPoint(point) - surface.center;
            if (Mathf.Abs(offset.x) > half.x * .7f || Mathf.Abs(offset.z) > half.z * .7f) continue;

            Collider[] contacts = Physics.OverlapBox(point + Vector3.up * glass.extents.y, glass.extents,
                Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (Array.TrueForAll(contacts, hit => hit == surface || (hit.isTrigger && !hit.GetComponent<CashPayment>())))
                return point;
        }
        return origin + Vector3.up * glass.size.y;
    }

    private IEnumerator ClaimRoute()
    {
        while (!_spawner.ClaimRoute(this)) yield return null;
    }

    private IEnumerator OpenDoor()
    {
        SimpleDoor door = _spawner.entranceDoor;
        if (!door || !door.isActiveAndEnabled) yield break;
        door.BeginVisitorPassage();
        _passageDoor = door;
        yield return new WaitUntil(() => !door || !door.isActiveAndEnabled || door.ReadyForPassage);
    }

    private void CloseDoor()
    {
        if (_passageDoor) _passageDoor.EndVisitorPassage();
        _passageDoor = null;
    }

    private IEnumerator WalkPath(Transform[] path, int start, int end)
    {
        var points = new List<Vector3>(end - start);
        for (int i = start; i < end; i++)
            if (path[i]) points.Add(path[i].position);
        yield return WalkRoute(points);
    }

    private static int FindWaypoint(Transform[] path, Transform point) => point ? Array.IndexOf(path, point) : -1;

    private Vector3 ChairApproach(CustomerSpawner.LoungeSeat spot)
    {
        if (spot.approach) return spot.approach.position;
        Vector3 chairPosition = spot.anchor.position;
        Transform[] aisle = _spawner.loungePath;
        if (aisle != null)
        {
            for (int i = aisle.Length - 1; i >= 0; i--)
                if (aisle[i]) return Vector3.MoveTowards(chairPosition, aisle[i].position, .8f);
        }
        return chairPosition;
    }

    internal List<Vector3> FindLoungeRoute(CustomerSpawner.LoungeSeat spot, out float length)
    {
        Vector3 chair = spot.anchor.position;
        Vector3 approach = ChairApproach(spot);
        List<Vector3> route = FindIndoorRoute(transform.position, approach, out length);
        if (route == null || !CanWalkBetween(approach, chair, spot.chair.transform))
        {
            length = float.PositiveInfinity;
            return null;
        }

        route.Add(chair);
        length += Vector3.Distance(approach, chair);
        return route;
    }

    private List<Vector3> FindIndoorRoute(Vector3 start, Vector3 destination, out float length)
    {
        Physics.SyncTransforms();
        length = Vector3.Distance(start, destination);
        if (CanWalkBetween(start, destination)) return new List<Vector3> { destination };

        // Any two clear points can connect, regardless of which way the guest is travelling.
        var points = new List<Vector3> { start, destination };
        void Add(Vector3 point)
        {
            if (!points.Contains(point)) points.Add(point);
        }
        void AddPath(Transform[] path, int first)
        {
            if (path == null) return;
            for (int i = first; i < path.Length; i++)
                if (path[i]) Add(path[i].position);
        }
        int indoorEntry = FindWaypoint(_spawner.entryPath, _spawner.exitDoorApproach);
        if (indoorEntry >= 0) AddPath(_spawner.entryPath, indoorEntry);
        AddPath(_spawner.servicePath, 0);
        AddPath(_spawner.loungePath, 0);
        if (_spawner.loungeSpots != null)
            foreach (CustomerSpawner.LoungeSeat spot in _spawner.loungeSpots)
                if (spot != null && spot.approach && spot.approach.gameObject.activeInHierarchy)
                    Add(spot.approach.position);

        int count = points.Count;
        var distances = new float[count];
        var previous = new int[count];
        var visited = new bool[count];
        Array.Fill(distances, float.PositiveInfinity);
        distances[0] = 0f;
        for (int step = 0; step < count; step++)
        {
            int current = -1;
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (visited[i] || distances[i] >= best) continue;
                current = i;
                best = distances[i];
            }
            if (current < 0 || current == 1) break;

            visited[current] = true;
            for (int next = 1; next < count; next++)
            {
                if (visited[next]) continue;
                float distance = best + Vector3.Distance(points[current], points[next]);
                if (distance >= distances[next] || !CanWalkBetween(points[current], points[next])) continue;
                distances[next] = distance;
                previous[next] = current;
            }
        }

        length = distances[1];
        if (float.IsPositiveInfinity(length)) return null;
        var route = new List<Vector3>();
        for (int i = 1; i != 0; i = previous[i]) route.Add(points[i]);
        route.Reverse();
        return route;
    }

    private bool CanWalkBetween(Vector3 from, Vector3 to, Transform destinationChair = null)
    {
        Vector3 offset = to - from;
        float distance = offset.magnitude;
        if (distance <= .01f) return true;

        Bounds body = GetComponent<Collider>().bounds;
        float radius = Mathf.Min(body.extents.x, body.extents.z);
        if (destinationChair) radius = Mathf.Min(radius, .10f);
        Vector3 bottom = from + Vector3.up * (radius + .10f);
        Vector3 top = from + Vector3.up * Mathf.Max(radius + .10f, body.size.y - radius);
        foreach (RaycastHit hit in Physics.CapsuleCastAll(bottom, top, radius, offset / distance, distance,
                     Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(transform)) continue;
            if (destinationChair && hit.collider.transform.IsChildOf(destinationChair)) continue;
            return false;
        }
        return true;
    }

    private IEnumerator WalkRoute(IReadOnlyList<Vector3> points)
    {
        float speed = 0f;
        float stepDistance = 0f;
        BarSoundscape audio = BarSoundscape.For(this);
        for (int i = 0; i < points.Count; i++)
        {
            Vector3 destination = points[i];
            float cornerSpeed = 0f;
            if (i + 1 < points.Count)
            {
                Vector3 incoming = Vector3.ProjectOnPlane(destination - transform.position, Vector3.up).normalized;
                Vector3 outgoing = Vector3.ProjectOnPlane(points[i + 1] - destination, Vector3.up).normalized;
                cornerSpeed = walkSpeed * Mathf.Lerp(.25f, 1f, Mathf.Clamp01(Vector3.Dot(incoming, outgoing)));
            }

            while ((destination - transform.position).sqrMagnitude > .0001f)
            {
                float dt = Time.deltaTime;
                Vector3 offset = destination - transform.position;
                Vector3 forward = Vector3.ProjectOnPlane(offset, Vector3.up);
                float alignment = 1f;
                if (forward.sqrMagnitude > .0001f)
                {
                    Quaternion target = Quaternion.LookRotation(forward);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * dt);
                    alignment = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.4f, .95f,
                        Vector3.Dot(transform.forward, forward.normalized)));
                }

                float brakingSpeed = Mathf.Sqrt(cornerSpeed * cornerSpeed + 2f * walkAcceleration * offset.magnitude);
                float targetSpeed = Mathf.Min(walkSpeed, brakingSpeed);
                speed = Mathf.MoveTowards(speed, targetSpeed, walkAcceleration * dt);
                float step = Mathf.Min(offset.magnitude, speed * alignment * dt);
                Vector3 movement = offset.normalized * step;
                transform.position += movement;
                if (audio && (!pose || !pose.HasAnimatedWalk))
                    audio.Step(transform, transform.position, movement, false, 1f, .72f,
                        ref stepDistance, ref _stepAudio);
                if (pose)
                {
                    movement.y = 0f;
                    pose.MoveSpeed = dt > 0f ? movement.magnitude / dt : 0f;
                }
                yield return null;
            }
            transform.position = destination;
        }
        if (pose) pose.MoveSpeed = 0f;
    }

    private IEnumerator TurnTowards(Vector3 direction)
    {
        direction = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (direction.sqrMagnitude <= .0004f) yield break;
        Quaternion target = Quaternion.LookRotation(direction);
        while (Quaternion.Angle(transform.rotation, target) > 1f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
            yield return null;
        }
        transform.rotation = target;
    }

    private bool InPlayerView()
    {
        Camera camera = Camera.main;
        if (!camera) return false;
        Vector3 viewport = camera.WorldToViewportPoint(FocusPosition);
        if (viewport.z <= 0f || viewport.x < -.08f || viewport.x > 1.08f || viewport.y < -.08f || viewport.y > 1.08f)
            return false;

        Vector3 offset = FocusPosition - camera.transform.position;
        if (!Physics.Raycast(camera.transform.position, offset.normalized, out RaycastHit hit, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return true;
        return hit.collider.transform.IsChildOf(transform);
    }

    private void ReleaseSeat()
    {
        if (Seat && Seat.Occupant == this) Seat.Occupant = null;
        Seat = null;
    }

    private void ClearChairOccupancy()
    {
        if (_occupiedChair) _occupiedChair.isChairOccupied = false;
        _occupiedChair = null;
    }

    private void OnDestroy()
    {
        ClearChairOccupancy();
        CloseDoor();
        ReleaseSeat();
        if (_spawner) _spawner.Unregister(this, _loungeSeat?.anchor);
    }

    private void RefreshLabel()
    {
        _shownOrder = order;
        if (orderLabel)
            orderLabel.text = !_spawner && showRecipeHint && order ? order.GetRecipeText() : string.Empty;
    }
}
