using System.Collections.Generic;
using TMPro;
using UnityEngine;

// After Cinemachine so the object and the stream use the camera pose for this frame.
[DefaultExecutionOrder(150)]
public class InteractionSystem : MonoBehaviour
{
    private const float DoseToleranceMl = 0.001f;
    private const float PrecisionPourRangeMl = 8f;
    private const float MinimumPrecisionFlow = 0.18f;

    [Header("Interaction")]
    [SerializeField, Min(0.25f)] private float interactionDistance = 3f;
    [SerializeField, Min(0.25f)] private float pourDistance = 1.6f;
    [SerializeField, Range(0f, 0.06f)] private float rimAimRadius = 0.028f;
    [SerializeField, Min(0f)] private float throwForce = 6f;
    [SerializeField] private KeyCode interactionKeyBind = KeyCode.E;
    [SerializeField] private KeyCode throwKeyBind = KeyCode.G;
    [SerializeField] private LayerMask interactionLayer;

    [Header("References")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private TextMeshProUGUI interactionText;
    [SerializeField] private ProgressBar shakeProgressBar;
    [SerializeField] private AudioSource source;
    [SerializeField] private PourStreamVisual pourStream;
    [SerializeField] private FloatingItemMotion itemMotion = new FloatingItemMotion();

    private readonly List<Collider> _heldColliders = new List<Collider>();
    private readonly RaycastHit[] _aimHits = new RaycastHit[24];
    private readonly RaycastHit[] _rimHits = new RaycastHit[12];
    private readonly List<Renderer> _outlineRenderers = new List<Renderer>();
    private GameObject _outlineTarget;
    private GameObject _heldUseOutlineTarget;
    private GameObject _heldObject;
    private Rigidbody _heldBody;
    private Usable _heldVessel;
    private Container _aimedReceiver;
    private Container _precisionReceiver;
    private RecipeData _precisionRecipe;
    private float _precisionTargetMl;
    private bool _doseComplete;
    private RigidbodyInterpolation _interpolation;
    private bool _originalKinematic;
    private bool _originalGravity;
    private bool _wantPour;
    private bool _wantShake;
    private float _throwTime;
    private bool _chargingThrow;
    private SitDownInteract _seating;

#if UNITY_EDITOR
    private bool _debugForcePour;
    private bool _debugForceShake;
#endif

    public bool IsHoldingItem => _heldObject != null;
    internal bool PhoneControlsLocked { get; set; }

    internal IReadOnlyList<Renderer> OutlineRenderers => _outlineRenderers;

    private void Start()
    {
        TryGetComponent(out _seating);
        if (!playerCamera) playerCamera = Camera.main;
        if (!pourStream && !TryGetComponent(out pourStream))
            pourStream = gameObject.AddComponent<PourStreamVisual>();
    }

    private void OnDisable()
    {
        if (shakeProgressBar) shakeProgressBar.Hide();
        if (_heldVessel is Bottle bottle && bottle && bottle.Home)
            ReturnBottle(bottle);
        else
            ReleaseHeldItem();
        SetOutlineTarget(null);
        SetPrompt(string.Empty, false);
    }

    private void Update()
    {
        if (!playerCamera)
        {
            SetOutlineTarget(null);
            return;
        }
        if (PhoneControlsLocked || DialogueManager.PlayerIsChoosing || CustomerSpawner.IsCustomerDialogueActive)
        {
            _wantPour = _wantShake = _chargingThrow = false;
            SetOutlineTarget(null);
            SetPrompt(string.Empty, false);
            return;
        }

        bool usePressed = Input.GetKeyDown(interactionKeyBind);
        SitDownGameManager seating = _seating ? _seating.Manager : null;
        if (seating && (seating.IsTransitioning || seating.IsSeated))
        {
            if (seating.IsSeated && !seating.IsTransitioning && usePressed)
                seating.Stand();

            SetOutlineTarget(null);
            bool canStand = seating.IsSeated && !seating.IsTransitioning;
            SetPrompt(canStand ? UseHint("Stand up") : string.Empty, canStand);
            return;
        }

        bool hitSomething = CastFromCamera(interactionDistance, out RaycastHit hit, out Transform chair);
        GameObject target = null;
        if (!_heldObject)
        {
            string hint = string.Empty;
            if (chair)
            {
                if (usePressed) seating.Sit(chair);
                else
                {
                    target = chair.gameObject;
                    hint = UseHint("Sit down");
                }
            }
            else if (hitSomething)
            {
                hint = HandlePickup(hit, usePressed, out target);
            }
            SetOutlineTarget(_heldObject || CustomerSpawner.IsCustomerDialogueActive ? null : target);
            SetPrompt(hint, !string.IsNullOrEmpty(hint));
            return;
        }

        Container heldContainer = _heldVessel as Container;
        bool primary = Input.GetMouseButton(0);
        bool secondary = Input.GetMouseButton(1);
        _wantPour = _heldVessel is Bottle ? primary :
            heldContainer != null && (secondary || (primary && !heldContainer.isShaker));
        _wantShake = primary && !secondary && heldContainer != null && heldContainer.isShaker;
#if UNITY_EDITOR
        _wantPour = !_debugForceShake && (_wantPour || _debugForcePour);
        _wantShake = !_wantPour && (_wantShake || _debugForceShake);
#endif

        string useHint = hitSomething ? HandleHeldAim(hit, heldContainer, usePressed, out target) : string.Empty;
        bool hasUseAction = !string.IsNullOrEmpty(useHint);
        if (!_heldObject) useHint = string.Empty;
        string pourHint = _heldObject ? GetPourHint(heldContainer) : string.Empty;
        SetPrompt(JoinHints(useHint, pourHint), _heldObject && (hasUseAction || CanPourIntoAimedReceiver()));

        if (_heldObject && !(_heldVessel is Bottle bottle && bottle.Home))
            HandleThrow();

        _heldUseOutlineTarget = _heldObject ? target : null;
        if (!_heldObject) SetOutlineTarget(null);
    }

    private void LateUpdate()
    {
        if (!_heldObject || !playerCamera)
        {
            if (shakeProgressBar) shakeProgressBar.Hide();
            if (pourStream) pourStream.Hide();
            return;
        }

        bool pouring = _wantPour && _heldVessel != null &&
            _heldVessel.VisualPourRate > 0f && _heldVessel.HasLiquidForPour();
        Container shaker = _heldVessel as Container;
        bool shaking = _wantShake && shaker != null && shaker.isShaker &&
            !shaker.IsShaken && shaker.HasLiquidForPour();

        Transform eye = playerCamera.transform;
        _aimedReceiver = _heldVessel != null ? FindPourTarget(eye) : null;
        Container receiver = pouring ? _aimedReceiver : null;
        float doseRemaining = GetDoseRemaining(receiver);
        if (doseRemaining <= DoseToleranceMl ||
            (receiver && receiver.Total >= receiver.capacity - DoseToleranceMl))
        {
            pouring = false;
            receiver = null;
        }

        float dt = Time.deltaTime;
        float flow = itemMotion.Apply(
            _heldObject.transform, _heldVessel, receiver, playerCamera, pouring, shaking, dt, out bool poseVisible);

        if (shaking && poseVisible) shaker.AdvanceShake(dt);
        if (!float.IsPositiveInfinity(doseRemaining))
            flow *= Mathf.Lerp(MinimumPrecisionFlow, 1f,
                Mathf.SmoothStep(0f, 1f, doseRemaining / PrecisionPourRangeMl));

        bool received = pourStream && pourStream.ShowPour(_heldVessel, receiver, flow);
        if (received && receiver != null)
        {
            float flowTime = Mathf.Min(dt * flow, doseRemaining / _heldVessel.VisualPourRate);
            _heldVessel.PourTo(receiver, flowTime);
            if (_precisionTargetMl > 0f && _heldVessel is Bottle bottle &&
                receiver.GetAmount(bottle.ingredient) >= _precisionTargetMl - DoseToleranceMl)
                _doseComplete = true;
            if (!_heldVessel.HasLiquidForPour()) pourStream.Hide();
        }

        if (shakeProgressBar)
        {
            SitDownGameManager seating = _seating ? _seating.Manager : null;
            if (shaker && shaker.isShaker && !shaker.IsShaken && shaker.HasLiquidForPour() &&
                !CustomerSpawner.IsCustomerDialogueActive &&
                !(seating && (seating.IsTransitioning || seating.IsSeated)))
                shakeProgressBar.Show(shaker.ShakeProgress);
            else
                shakeProgressBar.Hide();
        }

        GameObject target = _heldUseOutlineTarget;
        if (!target && CanPourIntoAimedReceiver()) target = _aimedReceiver.gameObject;
        SetOutlineTarget(CustomerSpawner.IsCustomerDialogueActive ? null : target);
    }

    private float GetDoseRemaining(Container receiver)
    {
        RecipeData recipe = CustomerSpawner.ActiveRecipe;
        if (!_wantPour || !recipe || !(_heldVessel is Bottle bottle) || !bottle.ingredient)
        {
            ResetPrecisionPour();
            return float.PositiveInfinity;
        }
        if (_doseComplete && _precisionRecipe == recipe) return 0f;
        if (!receiver) return float.PositiveInfinity;

        float current = receiver.GetAmount(bottle.ingredient);
        if (_precisionReceiver != receiver || _precisionRecipe != recipe)
        {
            _precisionReceiver = receiver;
            _precisionRecipe = recipe;
            _precisionTargetMl = recipe.RequiredAmount(bottle.ingredient);
            _doseComplete = false;

            // A new press after reaching the recipe target lets the player continue pouring.
            if (current >= _precisionTargetMl - DoseToleranceMl) _precisionTargetMl = 0f;
        }
        return _precisionTargetMl > 0f ? Mathf.Max(0f, _precisionTargetMl - current) : float.PositiveInfinity;
    }

    private void ResetPrecisionPour()
    {
        _precisionReceiver = null;
        _precisionRecipe = null;
        _precisionTargetMl = 0f;
        _doseComplete = false;
    }

    private bool CastFromCamera(float distance, out RaycastHit hit, out Transform chair)
    {
        Transform eye = playerCamera.transform;
        Transform player = eye.root;
        int count = Physics.RaycastNonAlloc(eye.position, eye.forward, _aimHits, distance,
            Physics.DefaultRaycastLayers | interactionLayer.value,
            QueryTriggerInteraction.Collide);
        hit = default;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit candidate = _aimHits[i];
            if (candidate.distance >= nearest || candidate.collider.transform.IsChildOf(player)) continue;

            // Station targets represent actions rather than physical obstacles.
            // A tray with no order lets the same ray reach the counter beneath it.
            BarStation marker = candidate.collider.GetComponent<BarStation>();
            if (marker && !CanUseStationMarker(marker)) continue;
            if (candidate.collider.isTrigger && !marker &&
                (_heldObject || !candidate.collider.TryGetComponent<CashPayment>(out _))) continue;

            hit = candidate;
            nearest = candidate.distance;
        }
        chair = null;
        if (!hit.collider) return false;
        if (!_heldObject && _seating && _seating.TryGetChair(hit.collider, out chair)) return true;
        return (interactionLayer.value & (1 << hit.collider.gameObject.layer)) != 0;
    }

    private bool CanUseStationMarker(BarStation station)
    {
        Container vessel = _heldVessel as Container;
        if (station.bottleSlot)
            return station.bottleSlot == _heldVessel && station.bottleSlot.Home;
        if (station.seat)
        {
            Customer occupant = station.seat.Occupant;
            return occupant && (_heldObject ? CanServe(occupant, vessel) : occupant.CanStartOrder);
        }
        if (station.drain) return vessel && vessel.Total > 0f;
        return station.glassTemplate && (!_heldObject || (vessel && !vessel.isShaker && vessel.Total <= 0.5f));
    }

    private Container FindPourTarget(Transform eye)
    {
        bool hasHit = FindWorldHit(eye.position, eye.forward, pourDistance, out RaycastHit direct);
        Container receiver = hasHit ? GetReceiver(direct.collider) : null;
        if (receiver != null || rimAimRadius <= 0f) return receiver;

        // On a narrow rim the center ray can miss the collider by a few pixels.
        // Use a short sphere cast, then check sight to the candidate's actual surface.
        float distance = hasHit ? Mathf.Min(direct.distance + rimAimRadius, pourDistance) : pourDistance;
        int count = Physics.SphereCastNonAlloc(eye.position, rimAimRadius, eye.forward, _rimHits,
            distance, interactionLayer, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _rimHits[i];
            if (hit.distance >= nearest || hit.distance <= 0f) continue;
            Container candidate = GetReceiver(hit.collider);
            if (candidate == null) continue;

            Vector3 toRim = hit.point - eye.position;
            if (FindWorldHit(eye.position, toRim.normalized, toRim.magnitude + 0.006f, out RaycastHit cover) &&
                GetReceiver(cover.collider) != candidate) continue;

            receiver = candidate;
            nearest = hit.distance;
        }
        return receiver;
    }

    private bool FindWorldHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit hit)
    {
        int count = Physics.RaycastNonAlloc(origin, direction, _aimHits, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Transform player = playerCamera.transform.root;
        hit = default;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit candidate = _aimHits[i];
            if (candidate.distance >= nearest || candidate.collider.transform.IsChildOf(player)) continue;
            nearest = candidate.distance;
            hit = candidate;
        }
        return hit.collider != null;
    }

    private Container GetReceiver(Collider collider)
    {
        if ((interactionLayer.value & (1 << collider.gameObject.layer)) == 0) return null;
        Container container = collider.GetComponentInParent<Container>();
        return container != null && container != _heldVessel && container.isActiveAndEnabled ? container : null;
    }

    private string HandlePickup(RaycastHit hit, bool usePressed, out GameObject target)
    {
        target = null;
        if (hit.collider.TryGetComponent(out CashPayment payment))
        {
            if (usePressed)
            {
                payment.Collect();
                return string.Empty;
            }

            target = payment.gameObject;
            string unit = payment.BillCount == 1 ? "bill" : "bills";
            return UseHint($"Collect ${payment.Amount} ({payment.BillCount} {unit})");
        }

        BarStation station = hit.collider.GetComponentInParent<BarStation>();
        if (station && station.glassTemplate)
        {
            if (usePressed) PickUpItem(station.TakeGlass().gameObject);
            return UseHint("Take a clean glass");
        }

        if (hit.collider.CompareTag("Pickable"))
        {
            Usable vessel = hit.collider.GetComponentInParent<Usable>();
            GameObject item = vessel != null ? vessel.gameObject
                : hit.rigidbody != null ? hit.rigidbody.gameObject : hit.collider.gameObject;
            target = item;
            if (usePressed) PickUpItem(item);
            return UseHint("Take " + ItemName(vessel, item));
        }

        if (hit.collider.CompareTag("Door") &&
            hit.collider.GetComponentInParent<SimpleDoor>() is SimpleDoor door)
        {
            if (door.CanToggle) target = door.gameObject;
            if (usePressed) door.ToggleDoorState();
            return UseHint("Use door");
        }

        Customer customer = GetCustomer(hit.collider, station);
        if (customer && customer.CanStartOrder)
        {
            target = customer.gameObject;
            if (usePressed) customer.TryStartOrder();
            return UseHint("Take order");
        }
        return string.Empty;
    }

    private string HandleHeldAim(RaycastHit hit, Container glass, bool usePressed, out GameObject target)
    {
        target = null;
        BarStation station = hit.collider.GetComponentInParent<BarStation>();
        if (station && station.bottleSlot && station.bottleSlot == _heldVessel && station.bottleSlot.Home)
        {
            if (usePressed)
            {
                ReturnBottle(station.bottleSlot);
                PlayPlacementSound();
            }
            return UseHint("Return bottle to slot");
        }

        Customer customer = GetCustomer(hit.collider, station);
        if (CanServe(customer, glass))
        {
            target = customer.gameObject;
            string drinkName = customer.order.drinkName;
            string guestLabel = customer.GuestLabel;
            string hint = UseHint($"Serve {drinkName} to {guestLabel}");
            string mismatch = glass.GetRecipeMismatch(customer.order);
            if (usePressed) Serve(customer, glass);
            return JoinHints(hint, mismatch);
        }

        if (station && station.drain && glass && glass.Total > 0f)
        {
            if (usePressed) glass.Clear();
            return UseHint(glass.isShaker ? "Empty shaker" : "Empty glass");
        }

        if (station && station.glassTemplate && glass && !glass.isShaker && glass.Total <= 0.5f)
        {
            if (usePressed)
            {
                GameObject returned = _heldObject;
                ReleaseHeldItem();
                Destroy(returned);
            }
            return UseHint("Return empty glass");
        }

        if (hit.collider.CompareTag("PlaceOn") && hit.normal.y > 0.65f)
        {
            string itemName = ItemName(_heldVessel, _heldObject);
            if (usePressed) PlaceItem(hit.point);
            return UseHint("Set down " + itemName);
        }

        return string.Empty;
    }

    private static Customer GetCustomer(Collider collider, BarStation station)
    {
        return station && station.seat ? station.seat.Occupant : collider.GetComponentInParent<Customer>();
    }

    private static bool CanServe(Customer customer, Container glass)
    {
        return customer && customer.CanServe && glass && !glass.isShaker && glass.Total >= 1f;
    }

    private static string ItemName(Usable vessel, GameObject item)
    {
        return vessel is Bottle bottle && bottle.ingredient ? bottle.ingredient.displayName : item.name;
    }

    private bool CanPourIntoAimedReceiver()
    {
        return !_doseComplete && _aimedReceiver && _aimedReceiver.Total < _aimedReceiver.capacity - DoseToleranceMl &&
            _heldVessel && _heldVessel.VisualPourRate > 0f && _heldVessel.HasLiquidForPour();
    }

    private string GetPourHint(Container heldContainer)
    {
        bool canPour = CanPourIntoAimedReceiver();
        string hint = canPour ? KeyHint(_heldVessel is Bottle ? "LMB" : "RMB", "Pour") : string.Empty;
        if (heldContainer && heldContainer.isShaker && heldContainer.HasLiquidForPour() && !heldContainer.IsShaken)
            hint = JoinHints(hint, KeyHint("LMB", "Shake"));

        Container meter = canPour || (_doseComplete && _aimedReceiver == _precisionReceiver)
            ? _aimedReceiver : heldContainer;
        if (meter && meter.HasLiquidForPour())
            hint = JoinHints(hint, meter.GetMeasureText());
        return hint;
    }

    private string UseHint(string action) => KeyHint(interactionKeyBind.ToString(), action);

    private static string KeyHint(string key, string action) => $"<color=#ded4c3>[{key}]</color>  {action}";

    private static string JoinHints(string first, string second)
    {
        if (string.IsNullOrEmpty(first)) return second;
        return string.IsNullOrEmpty(second) ? first : first + "\n" + second;
    }

    private void Serve(Customer customer, Container glass)
    {
        if (!customer.TryServe(glass)) return;
        GameObject served = _heldObject;
        ReleaseHeldItem();
        customer.TakeServedGlass(served);
    }

    private void ReturnBottle(Bottle bottle)
    {
        ReleaseHeldItem();
        bottle.ReturnHome();
    }

    private void PickUpItem(GameObject item)
    {
        if (!item || !playerCamera) return;

        _heldObject = item;
        _heldVessel = item.GetComponentInChildren<Usable>();
        if (_heldVessel is Bottle deliveredBottle) deliveredBottle.ReleaseFromDeliveryPoint();
        _heldBody = item.GetComponent<Rigidbody>();
        if (_heldBody)
        {
            bool docked = _heldVessel is Bottle bottle && bottle.IsDocked;
            _interpolation = _heldBody.interpolation;
            _originalKinematic = !docked && _heldBody.isKinematic;
            _originalGravity = docked || _heldBody.useGravity;
            if (!_heldBody.isKinematic)
            {
                _heldBody.linearVelocity = Vector3.zero;
                _heldBody.angularVelocity = Vector3.zero;
            }
            _heldBody.interpolation = RigidbodyInterpolation.None;
            _heldBody.isKinematic = true;
            _heldBody.useGravity = false;
        }

        item.transform.SetParent(null, true);
        item.GetComponentsInChildren(false, _heldColliders);
        for (int i = _heldColliders.Count - 1; i >= 0; i--)
        {
            Collider collider = _heldColliders[i];
            if (collider.enabled) collider.enabled = false;
            else _heldColliders.RemoveAt(i);
        }

        itemMotion.Begin(item.transform, playerCamera, playerCamera.transform.root);
        if (source && R.Instance && R.Instance.takeClip) source.PlayOneShot(R.Instance.takeClip);
    }

    private void PlaceItem(Vector3 point)
    {
        GameObject item = _heldObject;
        Quaternion rotation = _heldVessel != null ? Quaternion.identity : item.transform.rotation;
        item.transform.SetPositionAndRotation(point, rotation);
        item.transform.position += Vector3.up * (point.y - GetVisualBounds(item).min.y);
        ReleaseHeldItem();

        PlayPlacementSound();
    }

    private void PlayPlacementSound()
    {
        if (source && R.Instance && R.Instance.placeClip) source.PlayOneShot(R.Instance.placeClip);
    }

    private void HandleThrow()
    {
        if (Input.GetKeyDown(throwKeyBind))
        {
            _chargingThrow = true;
            _throwTime = 0f;
        }

        if (!_chargingThrow) return;

        if (Input.GetKeyUp(throwKeyBind))
        {
            ReleaseHeldItem();
            return;
        }

        _throwTime += Time.deltaTime;
        if (_throwTime < 1f) return;

        Rigidbody thrownBody = _heldBody;
        ReleaseHeldItem();
        if (thrownBody && !thrownBody.isKinematic)
            thrownBody.AddForce(playerCamera.transform.forward * throwForce, ForceMode.Impulse);
    }

    private void ReleaseHeldItem()
    {
        if (pourStream) pourStream.Hide();
        itemMotion.Release();

        foreach (Collider collider in _heldColliders)
            if (collider) collider.enabled = true;
        _heldColliders.Clear();

        if (_heldBody)
        {
            // Commit the last animated pose before restoring physics interpolation.
            _heldBody.position = _heldObject.transform.position;
            _heldBody.rotation = _heldObject.transform.rotation;
            _heldBody.isKinematic = _originalKinematic;
            _heldBody.useGravity = _originalGravity;
            _heldBody.interpolation = _interpolation;
        }

        _heldObject = null;
        _heldVessel = null;
        _aimedReceiver = null;
        _heldBody = null;
        ResetPrecisionPour();
        _wantPour = _wantShake = _chargingThrow = false;
#if UNITY_EDITOR
        _debugForcePour = _debugForceShake = false;
#endif
    }

    private static Bounds GetVisualBounds(GameObject item)
    {
        Renderer[] renderers = item.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(item.transform.position, Vector3.zero);

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private void SetPrompt(string message, bool crosshairActive)
    {
        if (interactionText && interactionText.text != message) interactionText.text = message;
        if (CrosshairController.Instance) CrosshairController.Instance.UpdateCrosshair(crosshairActive);
    }

    private void SetOutlineTarget(GameObject target)
    {
        if (ReferenceEquals(_outlineTarget, target)) return;

        _outlineTarget = target;
        _outlineRenderers.Clear();
        if (target) target.GetComponentsInChildren(true, _outlineRenderers);
    }

#if UNITY_EDITOR
    public void DebugHoldItemForTest(GameObject item)
    {
        ReleaseHeldItem();
        PickUpItem(item);
    }

    public void DebugSetPourForTest(bool active) => _debugForcePour = active;
    public void DebugSetShakeForTest(bool active) => _debugForceShake = active;
    public void DebugReleaseForTest() => ReleaseHeldItem();
#endif
}
