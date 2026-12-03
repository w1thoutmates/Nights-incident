using UnityEngine;

[System.Serializable]
public sealed class GlassWashMotion
{
    [SerializeField] private GameObject spongePrefab;
    [SerializeField] private Vector3 glassPosition = new Vector3(.10f, -.02f, .41f);
    [SerializeField, Min(.01f)] private float spongeScale = .8f;
    [SerializeField, Min(1)] private int scrubCycles = 3;

    private readonly HeldItemClearance _spongeClearance = new HeldItemClearance();
    private Transform _sponge;
    private Bounds _spongeBounds;
    private float _blend;
    private float _phase;

    internal void BlendGlassPose(float? progress, float dt, Transform eye, ref Vector3 center, ref Quaternion rotation)
    {
        _blend = Mathf.MoveTowards(_blend, progress.HasValue ? 1f : 0f, dt / .16f);
        if (progress.HasValue) _phase = progress.Value * scrubCycles * 2f * Mathf.PI;
        if (_blend <= 0f) return;

        float weight = Mathf.SmoothStep(0f, 1f, _blend);
        center = Vector3.Lerp(center, glassPosition, weight);
        Quaternion tilt = Quaternion.Euler(12f + 6f * Mathf.Sin(_phase), 24f * Mathf.Sin(_phase * .5f), -22f);
        rotation = Quaternion.Slerp(rotation, eye.rotation * tilt, weight);
    }

    internal void ShowSponge(Camera camera, Transform glass, Bounds glassBounds, LayerMask obstacles)
    {
        if (!spongePrefab) return;

        Transform eye = camera.transform;
        if (!_sponge)
        {
            _sponge = Object.Instantiate(spongePrefab, eye, false).transform;
            _sponge.name = "Washing sponge";
            _sponge.localScale *= spongeScale;
            _spongeBounds = _spongeClearance.Begin(_sponge, eye.root);
        }

        // The pad's local up points into the glass, and its long edge follows the stroke.
        Vector3 axis = glass.up;
        Vector3 side = Vector3.ProjectOnPlane(-eye.right - .45f * eye.forward, axis).normalized;
        Vector3 outward = Quaternion.AngleAxis(30f * Mathf.Cos(_phase), axis) * side;
        Quaternion orientation = Quaternion.LookRotation(axis, -outward);
        float radius = Mathf.Max(
            glass.TransformVector(Vector3.right * glassBounds.extents.x).magnitude,
            glass.TransformVector(Vector3.forward * glassBounds.extents.z).magnitude);
        float halfHeight = glass.TransformVector(Vector3.up * glassBounds.extents.y).magnitude;
        float spongeThickness = _sponge.TransformVector(Vector3.up * _spongeBounds.extents.y).magnitude;
        Vector3 center = glass.TransformPoint(glassBounds.center) +
            outward * (radius + spongeThickness - .003f) +
            axis * (halfHeight * .55f * Mathf.Sin(_phase));
        center += eye.TransformDirection(new Vector3(-.12f, -.10f, 0f)) * (1f - _blend);

        if (!_spongeClearance.TryResolve(camera, center, orientation, obstacles, out Vector3 safeCenter) ||
            (safeCenter - center).sqrMagnitude > .0004f)
        {
            HideSponge();
            return;
        }

        _sponge.rotation = orientation;
        _sponge.position = safeCenter - _sponge.TransformVector(_spongeBounds.center);
        if (!_sponge.gameObject.activeSelf) _sponge.gameObject.SetActive(true);
    }

    internal void HideSponge()
    {
        if (_sponge && _sponge.gameObject.activeSelf) _sponge.gameObject.SetActive(false);
    }

    internal void Reset()
    {
        _blend = _phase = 0f;
        HideSponge();
    }
}
