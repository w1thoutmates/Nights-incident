using System.Collections.Generic;
using UnityEngine;

public sealed class HeldItemClearance
{
    private const float Padding = 0.012f;
    private readonly RaycastHit[] _hits = new RaycastHit[24];
    private readonly Collider[] _overlaps = new Collider[24];
    private readonly List<Renderer> _renderers = new List<Renderer>();

    private Transform _holder;
    private Vector3 _halfExtents;
    private bool _stowed;

    public Bounds Begin(Transform item, Transform holder)
    {
        Release();
        _holder = holder;
        Bounds bounds = new Bounds(Vector3.zero, Vector3.one * 0.04f);
        bool hasBounds = false;
        Matrix4x4 worldToItem = item.worldToLocalMatrix;

        foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.forceRenderingOff) _renderers.Add(renderer);
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;

            Bounds local = renderer.localBounds;
            Matrix4x4 toItem = worldToItem * renderer.transform.localToWorldMatrix;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = local.center + Vector3.Scale(local.extents, new Vector3(
                    (corner & 1) == 0 ? -1f : 1f,
                    (corner & 2) == 0 ? -1f : 1f,
                    (corner & 4) == 0 ? -1f : 1f));
                point = toItem.MultiplyPoint3x4(point);
                if (hasBounds) bounds.Encapsulate(point);
                else
                {
                    bounds = new Bounds(point, Vector3.zero);
                    hasBounds = true;
                }
            }
        }

        Vector3 scale = item.lossyScale;
        _halfExtents = Vector3.Scale(bounds.extents,
            new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z))) + Vector3.one * Padding;
        return bounds;
    }

    public bool TryResolve(Camera camera, Vector3 desired, Quaternion rotation, LayerMask layers, out Vector3 center)
    {
        Transform eye = camera.transform;
        Vector3 origin = eye.position;
        Vector3 offset = desired - origin;
        float distance = offset.magnitude;
        center = desired;
        if (distance < Padding) return false;

        Vector3 direction = offset / distance;
        int count = Physics.BoxCastNonAlloc(origin, _halfExtents, direction, _hits, rotation, distance,
            layers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (IsObstacle(_hits[i].collider))
                distance = Mathf.Min(distance, Mathf.Max(0f, _hits[i].distance - Padding));
        }

        center = origin + direction * distance;
        Vector3 localForward = Quaternion.Inverse(rotation) * eye.forward;
        Vector3 absoluteForward = new Vector3(
            Mathf.Abs(localForward.x), Mathf.Abs(localForward.y), Mathf.Abs(localForward.z));
        float near = camera.nearClipPlane + Vector3.Dot(absoluteForward, _halfExtents);
        if (Vector3.Dot(center - origin, eye.forward) < near) return false;

        // A sweep can begin overlapped when the player stands flush against a wall.
        // Check the final volume even when that collider reported no sweep hit.
        count = Physics.OverlapBoxNonAlloc(center, _halfExtents, _overlaps, rotation,
            layers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (IsObstacle(_overlaps[i])) return false;

        return true;
    }

    public void SetStowed(bool stowed)
    {
        if (_stowed == stowed) return;
        _stowed = stowed;
        foreach (Renderer renderer in _renderers)
            if (renderer) renderer.forceRenderingOff = stowed;
    }

    public void Release()
    {
        SetStowed(false);
        _renderers.Clear();
        _holder = null;
    }

    private bool IsObstacle(Collider collider) =>
        collider != null && (_holder == null || !collider.transform.IsChildOf(_holder));
}
