using System.Collections.Generic;
using TMPro;
using UnityEngine;

// After Cinemachine so the object and the stream use the camera pose for this frame.
[DefaultExecutionOrder(150)]
public class InteractionSystem : MonoBehaviour
{
    [Header("Interaction")]
    [SerializeField, Min(0.25f)] private float interactionDistance = 3f;
    [SerializeField, Min(0.25f)] private float pourDistance = 1.6f;
    [SerializeField, Range(0f, 0.06f)] private float rimAimRadius = 0.028f;
    [SerializeField, Min(0f)] private float throwForce = 6f;
    [SerializeField] private KeyCode interactionKeyBind = KeyCode.E;
    [SerializeField] private KeyCode throwKeyBind = KeyCode.G;
    [SerializeField] private KeyCode serveKeyBind = KeyCode.F;
    [SerializeField] private LayerMask interactionLayer;

    [Header("References")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private TextMeshProUGUI interactionText;
    [SerializeField] private AudioSource source;
    [SerializeField] private PourStreamVisual pourStream;
    [SerializeField] private FloatingItemMotion itemMotion = new FloatingItemMotion();

    private readonly List<Collider> _heldColliders = new List<Collider>();
    private readonly RaycastHit[] _aimHits = new RaycastHit[24];
    private readonly RaycastHit[] _rimHits = new RaycastHit[12];
    private GameObject _heldObject;
    private Rigidbody _heldBody;
    private Usable _heldVessel;
    private Container _aimedReceiver;
    private RigidbodyInterpolation _interpolation;
    private bool _originalKinematic;
    private bool _originalGravity;
    private bool _wantPour;
    private bool _wantShake;
    private float _throwTime;
    private bool _chargingThrow;

#if UNITY_EDITOR
    private bool _debugForcePour;
    private bool _debugForceShake;
#endif

    public bool IsHoldingItem => _heldObject != null;
    private void Start()
    {
        if (!playerCamera) playerCamera = Camera.main;
        if (!pourStream && !TryGetComponent(out pourStream))
            pourStream = gameObject.AddComponent<PourStreamVisual>();
    }

    private void OnDisable()
    {
        if (pourStream) pourStream.Hide();
        ReleaseHeldItem();
        SetPrompt(string.Empty, false);
    }

    private void Update()
    {
        if (!playerCamera) return;

        bool hitSomething = CastFromCamera(interactionDistance, out RaycastHit hit);
        if (!_heldObject)
        {
            HandlePickup(hitSomething, hit);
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

        if (hitSomething && hit.collider.CompareTag("PlaceOn"))
        {
            SetPrompt("Press '" + interactionKeyBind + "' to place " + _heldObject.name, true);
            if (Input.GetKeyDown(interactionKeyBind))
            {
                PlaceItem(hit.point);
                return;
            }
        }
        else if (hitSomething && heldContainer != null && hit.collider.GetComponentInParent<Customer>() is Customer customer)
        {
            SetPrompt("Press '" + serveKeyBind + "' to serve", true);
            if (Input.GetKeyDown(serveKeyBind) && customer.TryServe(heldContainer))
            {
                GameObject served = _heldObject;
                ReleaseHeldItem();
                Destroy(served);
                return;
            }
        }
        else
        {
            string prompt = "Tap '" + throwKeyBind + "' to drop   |   Hold to throw";
            if (_heldVessel is Bottle) prompt += "\nLMB - pour";
            if (heldContainer != null) prompt += heldContainer.isShaker
                ? "\nLMB - shake   |   RMB - pour"
                : "\nLMB / RMB - pour";
            SetPrompt(prompt, _aimedReceiver != null);
        }

        HandleThrow();
    }

    private void LateUpdate()
    {
        if (!_heldObject || !playerCamera)
        {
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

        float dt = Time.deltaTime;
        float flow = itemMotion.Apply(
            _heldObject.transform, _heldVessel, receiver, playerCamera, pouring, shaking, dt, out bool poseVisible);

        if (shaking && poseVisible) shaker.AdvanceShake(dt);
        bool received = pourStream && pourStream.ShowPour(_heldVessel, receiver, flow);
        if (received && receiver != null)
        {
            _heldVessel.PourTo(receiver, dt * flow);
            if (!_heldVessel.HasLiquidForPour()) pourStream.Hide();
        }
    }

    private bool CastFromCamera(float distance, out RaycastHit hit)
    {
        Transform eye = playerCamera.transform;
        return Physics.Raycast(eye.position, eye.forward, out hit, distance, interactionLayer, QueryTriggerInteraction.Ignore);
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

    private void HandlePickup(bool hitSomething, RaycastHit hit)
    {
        if (hitSomething && hit.collider.CompareTag("Pickable"))
        {
            Usable vessel = hit.collider.GetComponentInParent<Usable>();
            GameObject item = vessel != null ? vessel.gameObject
                : hit.rigidbody != null ? hit.rigidbody.gameObject : hit.collider.gameObject;
            SetPrompt("Press '" + interactionKeyBind + "' to take " + item.name, true);
            if (Input.GetKeyDown(interactionKeyBind)) PickUpItem(item);
            return;
        }

        if (hitSomething && hit.collider.CompareTag("Door") &&
            hit.collider.GetComponentInParent<SimpleDoor>() is SimpleDoor door)
        {
            SetPrompt("Press '" + interactionKeyBind + "' to use door", true);
            if (Input.GetKeyDown(interactionKeyBind)) door.ToggleDoorState();
            return;
        }

        SetPrompt(string.Empty, false);
    }

    private void PickUpItem(GameObject item)
    {
        if (!item || !playerCamera) return;

        _heldObject = item;
        _heldVessel = item.GetComponentInChildren<Usable>();
        _heldBody = item.GetComponent<Rigidbody>();
        if (_heldBody)
        {
            _interpolation = _heldBody.interpolation;
            _originalKinematic = _heldBody.isKinematic;
            _originalGravity = _heldBody.useGravity;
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
        if (interactionText) interactionText.text = message;
        if (CrosshairController.Instance) CrosshairController.Instance.UpdateCrosshair(crosshairActive);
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
