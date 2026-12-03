using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public sealed class PourStreamVisual : MonoBehaviour
{
    private const int Segments = 16;
    private const int Sides = 6;
    private const int Droplets = 6;
    private const int TubeVertices = (Segments + 1) * (Sides + 1);
    private const int VerticesPerDrop = 6;
    private static readonly int LiquidColor = Shader.PropertyToID("_LiquidColor");
    private static readonly int FlowScroll = Shader.PropertyToID("_FlowScroll");
    private static readonly int[] DropTriangles =
    {
        0, 4, 2, 2, 4, 1, 1, 4, 3, 3, 4, 0,
        0, 2, 5, 2, 1, 5, 1, 3, 5, 3, 0, 5
    };

    [Header("Дуга")]
    [SerializeField, Range(0f, 90f)] private float minimumTilt = 25f;
    [SerializeField, Min(0.1f)] private float gravity = 9.81f;
    [SerializeField, Min(0.05f)] private float launchSpeed = 0.85f;
    [SerializeField, Range(0.1f, 1f)] private float freeFlightTime = 0.6f;
    [SerializeField] private LayerMask surfaceLayers = ~0;

    [Header("Струя")]
    [SerializeField] private Material streamMaterial;
    [SerializeField, Range(0, 31)] private int renderLayer;
    [SerializeField, Min(0.001f)] private float streamRadius = 0.006f;
    [SerializeField, Min(0f)] private float scrollSpeed = 4f;
    [SerializeField, Range(0.1f, 1f)] private float opacity = 0.94f;

    [Header("Всплеск")]
    [SerializeField, Min(0f)] private float splashRadius = 0.024f;
    [SerializeField, Min(0f)] private float splashHeight = 0.019f;
    [SerializeField, Min(0f)] private float dropletSize = 0.003f;
    [SerializeField, Min(0.05f)] private float splashPeriod = 0.21f;

    private readonly Vector3[] _path = new Vector3[Segments + 1];
    private readonly Vector3[] _vertices = new Vector3[TubeVertices + Droplets * VerticesPerDrop];
    private readonly Vector2[] _uv = new Vector2[TubeVertices + Droplets * VerticesPerDrop];
    private readonly Vector2[] _profile = new Vector2[Sides + 1];
    private readonly RaycastHit[] _hits = new RaycastHit[16];

    private Usable _source;
    internal bool IsPouring => _source != null;
    private Container _target;
    private int _collisionMask;
    private Mesh _mesh;
    private MeshRenderer _renderer;
    private MaterialPropertyBlock _properties;

    private void Awake()
    {
        _collisionMask = surfaceLayers.value;
        if (streamMaterial == null) streamMaterial = Resources.Load<Material>("PourStream");
        if (streamMaterial == null)
        {
            Debug.LogError("PourStreamVisual: не назначен материал струи.", this);
            enabled = false;
            return;
        }

        _properties = new MaterialPropertyBlock();
        _mesh = new Mesh { name = "Pour Stream" };
        _mesh.MarkDynamic();
        _mesh.SetVertices(_vertices);
        _mesh.SetUVs(0, _uv);
        _mesh.SetIndices(BuildIndices(), MeshTopology.Triangles, 0, false);

        for (int side = 0; side <= Sides; side++)
        {
            float angle = side * (2f * Mathf.PI / Sides);
            _profile[side] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        var visual = new GameObject("Pour Stream") { layer = renderLayer };
        visual.transform.SetParent(transform, false);
        visual.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = visual.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = streamMaterial;
        _renderer.allowOcclusionWhenDynamic = false;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.lightProbeUsage = LightProbeUsage.Off;
        _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        _renderer.enabled = false;
    }

    public void Hide()
    {
        _source = null;
        _target = null;
        if (_renderer != null) _renderer.enabled = false;
    }

    private void OnDisable() => Hide();

    private void OnDestroy()
    {
        if (_renderer != null) Destroy(_renderer.gameObject);
        if (_mesh != null) Destroy(_mesh);
    }

    public bool ShowPour(Usable source, Container target, float flowWeight)
    {
        if (source == null || !source.isActiveAndEnabled || source.VisualPourRate <= 0f ||
            !source.HasLiquidForPour() || flowWeight <= 0.02f)
        {
            Hide();
            return false;
        }

        _source = source;
        _target = target == source ? null : target;
        _source.GetPourOutlet(out Vector3 start, out Vector3 axis, out Vector3 lipDirection);

        if (Vector3.Dot(axis, Vector3.up) > Mathf.Cos(minimumTilt * Mathf.Deg2Rad))
        {
            Hide();
            return false;
        }

        if (lipDirection == Vector3.zero) lipDirection = Vector3.down;
        Vector3 direction = Vector3.Slerp(axis, lipDirection, _source.pourLipInfluence);

        float viscosity = Mathf.Clamp01(_source.VisualPourViscosity);
        float flow = Mathf.Clamp01(flowWeight * _source.VisualPourRate / 40f);
        float speed = launchSpeed * Mathf.Lerp(0.6f, 1f, flow) * Mathf.Lerp(1.15f, 0.7f, viscosity);
        Vector3 velocity = direction * speed;
        Vector3 acceleration = Vector3.down * gravity;
        int points = TraceStream(start, velocity, acceleration, out Vector3 contactNormal, out bool received);
        if (_target != null && !received)
        {
            Hide();
            return false;
        }
        if (_renderer == null || !isActiveAndEnabled) return received;

        Color color = _source.GetLiquidColor();
        color.a *= opacity;
        float scroll = Time.time * scrollSpeed * Mathf.Lerp(1.2f, 0.65f, viscosity);
        float radius = streamRadius * Mathf.Lerp(0.5f, 1f, Mathf.Sqrt(flow)) * Mathf.Lerp(0.8f, 1.55f, viscosity);
        RenderStream(points, radius, contactNormal, color, scroll, flow);
        return received;
    }

    internal void ShowFaucet(Vector3 outlet, Vector3 direction, float surfaceHeight, Color color, float flow)
    {
        if (!_renderer || !isActiveAndEnabled) return;

        float fall = outlet.y - surfaceHeight;
        if (fall <= .001f)
        {
            Hide();
            return;
        }

        Vector3 launch = direction * launchSpeed * Mathf.Lerp(.35f, 1f, flow);
        Vector3 horizontal = Vector3.ProjectOnPlane(launch, Vector3.up);
        float travelTime = (launch.y + Mathf.Sqrt(launch.y * launch.y + 2f * gravity * fall)) / gravity;
        for (int i = 0; i <= Segments; i++)
        {
            float fraction = i / (float)Segments;
            float time = travelTime * fraction;
            float phase = (Time.time - time) * 13f;
            Vector3 ripple = new Vector3(Mathf.PerlinNoise(phase, 1.4f) - .5f, 0f,
                Mathf.PerlinNoise(2.7f, phase) - .5f);
            _path[i] = outlet + horizontal * time + Vector3.up * (launch.y * time - .5f * gravity * time * time)
                + ripple * (streamRadius * fraction * 1.6f);
        }

        RenderStream(_path.Length, streamRadius * Mathf.Sqrt(flow), Vector3.up,
            color, Time.time * scrollSpeed, flow, rippling: true);
    }

    private void RenderStream(int points, float radius, Vector3 contactNormal, Color color, float scroll,
        float flow, bool rippling = false)
    {
        _properties.SetColor(LiquidColor, color);
        _properties.SetFloat(FlowScroll, scroll);
        _renderer.SetPropertyBlock(_properties);

        Matrix4x4 toMesh = _renderer.transform.worldToLocalMatrix;
        BuildTube(points, toMesh, radius, contactNormal != Vector3.zero, rippling);
        BuildSplash(_path[points - 1], contactNormal, toMesh, flow, rippling);

        _mesh.SetVertices(_vertices);
        _mesh.SetUVs(0, _uv);
        // The mesh starts with all vertices at the camera origin. Update its
        // culling bounds from the generated geometry before making it visible.
        _mesh.RecalculateBounds();
        _renderer.enabled = true;
    }

    private int TraceStream(Vector3 start, Vector3 launch, Vector3 acceleration,
        out Vector3 contactNormal, out bool received)
    {
        Container receiver = _target != null && _target.isActiveAndEnabled ? _target : null;
        Matrix4x4 toOpening = Matrix4x4.identity;
        Vector3 openingNormal = Vector3.zero;
        float entryTime = 0f;
        float contactHeight = 0f;
        int entrySegment = Segments - 5;
        Vector3 velocity = launch;
        if (receiver != null)
        {
            Matrix4x4 opening = receiver.PourOutletToWorld;
            toOpening = opening.inverse;
            openingNormal = toOpening.transpose.MultiplyVector(Vector3.up).normalized;
            Vector3 delta = opening.MultiplyPoint3x4(Vector3.zero) - start;

            // Preserve the game's crosshair targeting, solving the visual launch
            // velocity to enter the rim on a descending ballistic arc.
            if (delta.y <= 0f && toOpening.MultiplyPoint3x4(start).y > 0.001f &&
                Vector3.Dot(openingNormal, Vector3.up) > 0.2f)
            {
                float fallSpeed = Mathf.Min(launch.y, -0.15f);
                entryTime = Mathf.Max(0.045f, (fallSpeed + Mathf.Sqrt(fallSpeed * fallSpeed - 2f * gravity * delta.y)) / gravity);
                velocity = (delta - 0.5f * acceleration * (entryTime * entryTime)) / entryTime;

                if (Vector3.Dot(velocity + acceleration * entryTime, openingNormal) >= 0f)
                {
                    entryTime = 0f;
                    velocity = launch;
                }
                else
                {
                    contactHeight = receiver.GetPourContactHeight(toOpening);
                }
            }
        }

        bool aimed = entryTime > 0f;
        float outletBlendTime = 3f * entryTime / entrySegment;
        _path[0] = start;
        contactNormal = Vector3.zero;
        received = false;

        for (int i = 1; i <= Segments; i++)
        {
            float time = freeFlightTime * i / Segments;
            if (aimed)
            {
                time = i <= entrySegment
                    ? entryTime * i / entrySegment
                    : entryTime + 0.3f * (i - entrySegment) / (Segments - entrySegment);
            }

            Vector3 previous = _path[i - 1];
            Vector3 next = start + velocity * time + 0.5f * acceleration * (time * time);
            if (aimed && time < outletBlendTime)
            {
                // Keep the first part tangent to the outlet before steering to the gameplay target.
                float blend = 1f - time / outletBlendTime;
                next += (launch - velocity) * (time * blend * blend);
            }
            Vector3 clipNormal = Vector3.zero;
            bool hitReceiver = false;

            if (aimed && i == entrySegment && contactHeight >= -0.0001f)
            {
                clipNormal = openingNormal;
                hitReceiver = true;
            }

            if (aimed && i > entrySegment &&
                ClipInside(previous, next, toOpening, receiver.pourOpeningRadius, contactHeight,
                    out float hitFraction, out Vector3 localNormal))
            {
                next = Vector3.Lerp(previous, next, hitFraction);
                clipNormal = toOpening.transpose.MultiplyVector(localNormal).normalized;
                hitReceiver = true;
            }

            if (TryHitWorld(previous, next, aimed ? receiver : null, out RaycastHit hit))
            {
                next = hit.point;
                clipNormal = hit.normal;
                hitReceiver = false;
            }

            _path[i] = next;
            if (clipNormal == Vector3.zero) continue;

            contactNormal = clipNormal;
            received = hitReceiver;
            return i + 1;
        }

        return _path.Length;
    }

    private static bool ClipInside(
        Vector3 start, Vector3 end, Matrix4x4 toOpening, float radius, float height,
        out float fraction, out Vector3 normal)
    {
        Vector3 a = toOpening.MultiplyPoint3x4(start);
        Vector3 b = toOpening.MultiplyPoint3x4(end);
        fraction = 1f;
        normal = Vector3.zero;

        if (b.y <= height)
        {
            fraction = Mathf.InverseLerp(a.y, b.y, height);
            normal = Vector3.up;
        }

        Vector2 radialA = new Vector2(a.x, a.z);
        Vector2 radialB = new Vector2(b.x, b.z);
        if (radialB.sqrMagnitude > radius * radius)
        {
            Vector2 step = radialB - radialA;
            float along = Vector2.Dot(radialA, step);
            float discriminant = along * along + step.sqrMagnitude * (radius * radius - radialA.sqrMagnitude);
            float wall = step.sqrMagnitude > 1e-10f
                ? Mathf.Clamp01((-along + Mathf.Sqrt(Mathf.Max(0f, discriminant))) / step.sqrMagnitude)
                : 0f;
            if (wall < fraction)
            {
                fraction = wall;
                Vector2 radial = radialA + step * wall;
                normal = new Vector3(-radial.x, 0f, -radial.y).normalized;
                if (normal == Vector3.zero) normal = Vector3.up;
            }
        }

        return normal != Vector3.zero;
    }

    private bool TryHitWorld(Vector3 start, Vector3 end, Container receiver, out RaycastHit nearest)
    {
        Vector3 delta = end - start;
        float distance = delta.magnitude;
        nearest = default;
        if (distance < 0.0001f) return false;

        Vector3 direction = delta / distance;
        if (!Physics.Raycast(start, direction, out nearest, distance, _collisionMask, QueryTriggerInteraction.Ignore))
            return false;
        if (!IgnoreCollider(nearest.collider.transform, receiver)) return true;

        float closest = float.PositiveInfinity;
        int count = Physics.RaycastNonAlloc(start, direction, _hits, distance, _collisionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];
            if (hit.distance >= closest || IgnoreCollider(hit.collider.transform, receiver)) continue;
            nearest = hit;
            closest = hit.distance;
        }
        return closest < float.PositiveInfinity;
    }

    private bool IgnoreCollider(Transform colliderTransform, Container receiver)
    {
        return colliderTransform.IsChildOf(_source.transform) ||
            (receiver != null && colliderTransform.IsChildOf(receiver.transform));
    }

    private void BuildTube(int points, Matrix4x4 toMesh, float radius, bool contact, bool rippling)
    {
        Vector3 side = Vector3.zero;
        float distance = 0f;
        for (int i = 0; i <= Segments; i++)
        {
            int index = Mathf.Min(i, points - 1);
            Vector3 center = _path[index];
            if (i > 0 && i < points) distance += Vector3.Distance(_path[i - 1], center);

            Vector3 tangent = (_path[Mathf.Min(index + 1, points - 1)] - _path[Mathf.Max(index - 1, 0)]).normalized;
            if (tangent == Vector3.zero) tangent = Vector3.down;

            // Transport the previous frame of the tube along the arc to avoid a twist near vertical.
            side = Vector3.ProjectOnPlane(side, tangent);
            if (side.sqrMagnitude < 0.001f) side = Vector3.Cross(tangent, Vector3.right);
            if (side.sqrMagnitude < 0.001f) side = Vector3.Cross(tangent, Vector3.forward);
            side.Normalize();

            Vector3 other = Vector3.Cross(tangent, side);
            float t = index / (points - 1f);
            float width = i >= points ? 0f : radius * Mathf.Lerp(1f, 0.72f, t);
            if (rippling) width *= 1f + .42f * t * (Mathf.PerlinNoise(distance * 145f - Time.time * 17f, .7f) - .5f);
            if (i == points - 1) width *= contact ? 0f : 0.35f;

            for (int s = 0; s <= Sides; s++)
            {
                int vertex = i * (Sides + 1) + s;
                Vector3 offset = (side * _profile[s].x + other * _profile[s].y) * width;
                _vertices[vertex] = toMesh.MultiplyPoint3x4(center + offset);
                _uv[vertex] = new Vector2(s / (float)Sides, distance);
            }
        }
    }

    private void BuildSplash(Vector3 point, Vector3 normal, Matrix4x4 toMesh, float flow, bool rippling)
    {
        Vector3 right = Vector3.Cross(normal, Vector3.forward).normalized;
        if (right == Vector3.zero) right = Vector3.right;
        Vector3 forward = Vector3.Cross(right, normal);
        float strength = rippling ? Mathf.Sqrt(flow) : Mathf.Lerp(0.5f, 1f, flow);

        for (int i = 0; i < Droplets; i++)
        {
            float phase = Mathf.Repeat(Time.time / splashPeriod + i / (float)Droplets, 1f);
            float height = 4f * phase * (1f - phase);
            Vector3 radial = right * _profile[i].x + forward * _profile[i].y;
            Vector3 center = point + strength * (radial * (splashRadius * phase) + normal * (splashHeight * height));
            float size = normal == Vector3.zero ? 0f : dropletSize * strength * height;
            int first = TubeVertices + i * VerticesPerDrop;
            _vertices[first] = toMesh.MultiplyPoint3x4(center + right * size);
            _vertices[first + 1] = toMesh.MultiplyPoint3x4(center - right * size);
            _vertices[first + 2] = toMesh.MultiplyPoint3x4(center + forward * size);
            _vertices[first + 3] = toMesh.MultiplyPoint3x4(center - forward * size);
            _vertices[first + 4] = toMesh.MultiplyPoint3x4(center + normal * (1.35f * size));
            _vertices[first + 5] = toMesh.MultiplyPoint3x4(center - normal * (0.65f * size));
            for (int vertex = 0; vertex < VerticesPerDrop; vertex++)
                _uv[first + vertex] = new Vector2(2f, vertex == 4 ? 1f : 0f);
        }
    }

    private static int[] BuildIndices()
    {
        int[] indices = new int[Segments * Sides * 6 + Droplets * DropTriangles.Length];
        int next = 0;
        for (int i = 0; i < Segments; i++)
        {
            for (int side = 0; side < Sides; side++)
            {
                int a = i * (Sides + 1) + side;
                int b = a + Sides + 1;
                indices[next++] = a;
                indices[next++] = a + 1;
                indices[next++] = b;
                indices[next++] = a + 1;
                indices[next++] = b + 1;
                indices[next++] = b;
            }
        }

        for (int i = 0; i < Droplets; i++)
        {
            foreach (int corner in DropTriangles)
                indices[next++] = TubeVertices + i * VerticesPerDrop + corner;
        }
        return indices;
    }
}
