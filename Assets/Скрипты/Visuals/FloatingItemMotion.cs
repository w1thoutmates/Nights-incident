using UnityEngine;

[System.Serializable]
public sealed class FloatingItemMotion
{
    // At steep view angles the regular pose can put the body behind the near plane.
    // These positions keep the body on the far side of the opening at a lower tilt.
    private static readonly Vector3[] ClosePourOffsets =
    {
        new Vector3(0.06f, 0.075f, 0.12f),
        new Vector3(0.06f, 0.12f, 0.18f),
        new Vector3(0.13f, 0.085f, 0.16f),
        new Vector3(-0.13f, 0.085f, 0.16f),
        new Vector3(0f, 0.065f, 0.20f),
        new Vector3(0.20f, 0.11f, 0.03f),
        new Vector3(-0.20f, 0.11f, 0.03f)
    };

    [SerializeField] private Vector3 idlePosition = new Vector3(0.25f, -0.16f, 0.62f);
    [SerializeField] private Vector3 freePourOutlet = new Vector3(0.15f, 0.01f, 0.66f);
    [SerializeField, Min(1f)] private float holdDistanceScale = 1f;
    [SerializeField] private Vector3 receiverOffset = new Vector3(0.10f, 0.22f, -0.11f);
    [SerializeField, Range(95f, 155f)] private float pourAngle = 115f;
    [SerializeField, Min(0.05f)] private float pickupDuration = 0.24f;
    [SerializeField, Min(0.05f)] private float pourDuration = 0.32f;
    [SerializeField, Min(0.05f)] private float returnDuration = 0.22f;
    [SerializeField, Min(0f)] private float hoverAmplitude = 0.008f;
    [SerializeField, Range(1f, 8f)] private float shakeFrequency = 3.6f;
    [SerializeField] private Vector3 drinkingCenter = new Vector3(0.06f, -0.085f, 0.29f);
    [SerializeField, Range(0f, 90f)] private float drinkingTilt = 58f;
    [SerializeField] private LayerMask obstacleLayers = ~0;
    [SerializeField] private GlassWashMotion glassWash = new GlassWashMotion();

    private readonly HeldItemClearance _clearance = new HeldItemClearance();
    private Bounds _localBounds;
    private Vector3 _pickupCenter;
    private Quaternion _pickupRotation;
    private Quaternion _propRotation;
    private Quaternion _lastPourRotation;
    private Vector3 _aimedOutlet;
    private Vector3 _aimVelocity;
    private Container _dockedReceiver;
    private int _dockSlot;
    private float _pickup;
    private float _pour;
    private float _shake;
    private float _shakePhase;
    private float _tapBlend;
    private Vector3 _tapRim;

    public void Begin(Transform item, Camera camera, Transform holder)
    {
        Transform eye = camera.transform;
        _localBounds = _clearance.Begin(item, holder);
        _pickupCenter = eye.InverseTransformPoint(item.TransformPoint(_localBounds.center));
        _pickupRotation = Quaternion.Inverse(eye.rotation) * item.rotation;
        _propRotation = Quaternion.Inverse(UprightRotation(eye)) * item.rotation;
        _aimedOutlet = freePourOutlet * holdDistanceScale;
        _aimVelocity = Vector3.zero;
        _dockedReceiver = null;
        _dockSlot = -1;
        _pickup = _pour = _shake = _shakePhase = _tapBlend = 0f;
    }

    public float Apply(Transform item, Usable vessel, Container receiver, Camera camera,
        bool pouring, bool shaking, float? washProgress, float dt, out bool poseVisible,
        Vector3? tapRim = null, float drinkWeight = 0f)
    {
        Transform eye = camera.transform;
        _pickup = Mathf.MoveTowards(_pickup, 1f, dt / pickupDuration);
        _shake = Mathf.MoveTowards(_shake, shaking ? 1f : 0f, dt * (shaking ? 7f : 5f));
        _shakePhase = Mathf.Repeat(_shakePhase + dt * shakeFrequency * 2f * Mathf.PI, 4f * Mathf.PI);

        Quaternion upright = UprightRotation(eye);
        Quaternion facing = vessel is Bottle bottle
            ? upright * Quaternion.AngleAxis(bottle.heldLabelYaw, Vector3.up)
            : upright;
        Vector3 flatForward = upright * Vector3.forward;
        float hover = Mathf.Sin(Time.time * 3.1f) * hoverAmplitude;
        float shakeX = Mathf.Sin(_shakePhase);
        float shakeY = Mathf.Cos(_shakePhase * 1.5f);
        float shakeWeight = Mathf.SmoothStep(0f, 1f, _shake);
        Vector3 idleCenter = idlePosition * holdDistanceScale + new Vector3(
            -0.06f + 0.055f * shakeX, 0.015f + 0.052f * shakeY, 0.027f * shakeX) * shakeWeight;
        idleCenter.y += hover * (1f - shakeWeight);

        Vector3 desiredOutlet = eye.TransformPoint(freePourOutlet * holdDistanceScale);
        Vector3 lean = -eye.right + flatForward * 0.5f;
        float pourRock = Mathf.Sin(Time.time * 5f) * 1.5f;
        Quaternion tilted = PourRotation(facing, lean, pourAngle + pourRock);
        if (_dockedReceiver != receiver)
        {
            _dockedReceiver = receiver;
            _dockSlot = -1;
        }
        if (receiver != null && vessel != null)
        {
            pouring = FindDock(item, vessel, receiver, camera, upright, facing, pourRock, out desiredOutlet, out tilted);
        }
        _pour = Mathf.MoveTowards(_pour, pouring ? 1f : 0f, dt / (pouring ? pourDuration : returnDuration));
        _aimedOutlet = Vector3.SmoothDamp(
            _aimedOutlet, eye.InverseTransformPoint(desiredOutlet), ref _aimVelocity, 0.065f,
            Mathf.Infinity, dt);

        float pourWeight = Mathf.SmoothStep(0f, 1f, _pour);
        Quaternion resting = facing * Quaternion.Euler(
            26f * shakeX * shakeWeight, 13f * shakeY * shakeWeight, (27f + 21f * shakeY) * shakeWeight);
        if (vessel == null) resting *= _propRotation;
        if (!pouring && _pour > 0f) tilted = _lastPourRotation;
        else _lastPourRotation = tilted;
        glassWash.BlendGlassPose(washProgress, dt, eye, ref idleCenter, ref resting);
        Quaternion pose = Quaternion.Slerp(resting, tilted, pourWeight);
        float pickupWeight = Mathf.SmoothStep(0f, 1f, _pickup);
        Quaternion previousRotation = item.rotation;
        item.rotation = Quaternion.Slerp(eye.rotation * _pickupRotation, pose, pickupWeight);

        Vector3 center = eye.TransformPoint(Vector3.Lerp(_pickupCenter, idleCenter, pickupWeight));
        Vector3 centerOffset = item.TransformVector(_localBounds.center);
        if (vessel != null && pourWeight > 0f)
        {
            Vector3 outletOffset = vessel.WorldPourPoint - item.position;
            Vector3 pourCenter = eye.TransformPoint(_aimedOutlet) - outletOffset + centerOffset;
            center = Vector3.Lerp(center, pourCenter, pourWeight * pickupWeight);
        }

        if (tapRim.HasValue) _tapRim = tapRim.Value;
        _tapBlend = Mathf.MoveTowards(_tapBlend, tapRim.HasValue ? 1f : 0f, dt / returnDuration);
        if (_tapBlend > 0f && vessel)
        {
            float tapWeight = Mathf.SmoothStep(0f, 1f, _tapBlend);
            item.rotation = Quaternion.Slerp(item.rotation, upright, tapWeight);
            centerOffset = item.TransformVector(_localBounds.center);
            Vector3 rimOffset = vessel.PourOutletToWorld.MultiplyPoint3x4(Vector3.zero) - item.position;
            center = Vector3.Lerp(center, _tapRim - rimOffset + centerOffset, tapWeight);
        }

        if (drinkWeight > 0f)
        {
            Quaternion drinkRotation = eye.rotation * Quaternion.Euler(-drinkingTilt, 0f, 0f);
            item.rotation = Quaternion.Slerp(item.rotation, drinkRotation, drinkWeight);
            centerOffset = item.TransformVector(_localBounds.center);
            center = Vector3.Lerp(center, eye.TransformPoint(drinkingCenter), drinkWeight);
        }

        poseVisible = _clearance.TryResolve(camera, center, item.rotation, obstacleLayers, out Vector3 safeCenter);
        _clearance.SetStowed(!poseVisible);
        if (!poseVisible)
        {
            glassWash.HideSponge();
            item.rotation = previousRotation;
            return 0f;
        }
        item.position = safeCenter - centerOffset;

        if (washProgress.HasValue)
            glassWash.ShowSponge(camera, item, _localBounds, obstacleLayers);
        else
            glassWash.HideSponge();

        return pouring && _pickup >= 1f ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.96f, _pour)) : 0f;
    }

    public void HideSponge() => glassWash.HideSponge();

    public void Release()
    {
        glassWash.Reset();
        _clearance.Release();
    }

    private bool FindDock(Transform item, Usable vessel, Container receiver, Camera camera, Quaternion upright,
        Quaternion facing, float rock, out Vector3 outlet, out Quaternion rotation)
    {
        Vector3 rim = receiver.PourOutletToWorld.MultiplyPoint3x4(Vector3.zero);
        Matrix4x4 outletToItem = item.worldToLocalMatrix * vessel.PourOutletToWorld;
        Vector3 scale = item.lossyScale;
        if (_dockSlot >= 0 && TrySlot(_dockSlot, out outlet, out rotation)) return true;

        for (int slot = 0; slot <= ClosePourOffsets.Length; slot++)
        {
            if (slot == _dockSlot || !TrySlot(slot, out outlet, out rotation)) continue;
            _dockSlot = slot;
            return true;
        }

        _dockSlot = -1;
        outlet = camera.transform.TransformPoint(freePourOutlet * holdDistanceScale);
        rotation = upright;
        return false;

        bool TrySlot(int slot, out Vector3 point, out Quaternion orientation)
        {
            Vector3 offset = upright * (slot == 0 ? receiverOffset : ClosePourOffsets[slot - 1]);
            point = rim + offset;
            orientation = PourRotation(facing, -offset, slot == 0 ? pourAngle + rock : 100f + rock);
            Matrix4x4 pose = Matrix4x4.TRS(Vector3.zero, orientation, scale);
            Vector3 center = point + pose.MultiplyPoint3x4(_localBounds.center) - vessel.GetPourPoint(pose * outletToItem);

            if (!_clearance.TryResolve(camera, center, orientation, obstacleLayers, out Vector3 safeCenter))
                return false;

            // A retracted pose can be good for holding but can pull the mouth
            // away from this glass. Try the next side before starting the flow.
            return (safeCenter - center).sqrMagnitude <= 0.0004f;
        }
    }

    private static Quaternion PourRotation(Quaternion facing, Vector3 lean, float angle) =>
        Quaternion.AngleAxis(angle, Vector3.Cross(Vector3.up, lean).normalized) * facing;

    private static Quaternion UprightRotation(Transform camera) =>
        Quaternion.LookRotation(Vector3.Cross(camera.right, Vector3.up));
}
