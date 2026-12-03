using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Car : MonoBehaviour
{
    private struct WheelPose
    {
        public Quaternion RestRotation;
        public Vector3 Axle;
        public Vector3 Center;
        public Vector3 MeshCenter;
        public float Radius;
        public float Angle;
    }

    [SerializeField] private Transform[] wheelMeshes;
    [Tooltip("Rotation that aligns the imported model with an upright, forward-facing route pose.")]
    [SerializeField] private Vector3 modelRotation;
    [SerializeField, Min(0.1f)] private float maxSpeed = 8f;

    private Transform[] route1;
    private Transform[] route2;
    private Transform[] route;
    private Rigidbody body;
    private Quaternion modelToRoute;
    private Vector3 roadAnchor;
    private WheelPose[] wheelPoses;
    private Vector3 routePosition;
    private int nextPoint;
    private float restartAt;
    private bool isRunning;
    private AudioSource engineAudio;
    private AudioLowPassFilter engineFilter;
    private bool wheelsMoving;
    private bool heavyVehicle;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        modelToRoute = Quaternion.Euler(modelRotation);
        heavyVehicle = gameObject.name.StartsWith("Bus", System.StringComparison.Ordinal);
        PrepareWheels();
    }

    private void PrepareWheels()
    {
        int count = wheelMeshes?.Length ?? 0;
        wheelPoses = new WheelPose[count];

        Vector3 centers = Vector3.zero;
        float bottom = float.PositiveInfinity;
        int wheelCount = 0;
        Vector3 axle = transform.rotation * (Quaternion.Inverse(modelToRoute) * Vector3.right);
        Vector3 up = transform.rotation * (Quaternion.Inverse(modelToRoute) * Vector3.up);

        for (int i = 0; i < count; i++)
        {
            Transform wheel = wheelMeshes[i];
            if (wheel == null || !wheel.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                continue;

            Bounds bounds = filter.sharedMesh.bounds;
            // The shortest mesh axis is the axle. Imported wheels can lie flat in the prefab.
            Vector3 size = bounds.size;
            Vector3 meshAxle = size.x <= size.y && size.x <= size.z ? Vector3.right
                : size.y <= size.z ? Vector3.up : Vector3.forward;
            Vector3 center = wheel.TransformPoint(bounds.center);
            wheel.rotation = Quaternion.FromToRotation(wheel.TransformDirection(meshAxle), axle) * wheel.rotation;
            wheel.position += center - wheel.TransformPoint(bounds.center);
            Vector3 localUp = wheel.InverseTransformDirection(up);
            Vector3 scale = wheel.lossyScale;
            Vector3 extents = Vector3.Scale(bounds.extents, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            float radius = Mathf.Abs(localUp.x) * extents.x
                         + Mathf.Abs(localUp.y) * extents.y
                         + Mathf.Abs(localUp.z) * extents.z;
            wheelPoses[i] = new WheelPose
            {
                RestRotation = wheel.localRotation,
                Axle = meshAxle,
                Center = wheel.parent.InverseTransformPoint(center),
                MeshCenter = Vector3.Scale(bounds.center, wheel.localScale),
                Radius = radius
            };

            Vector3 offset = Quaternion.Inverse(transform.rotation) * (center - transform.position);
            centers += offset;
            bottom = Mathf.Min(bottom, (modelToRoute * offset).y - radius);
            wheelCount++;
        }

        if (wheelCount > 0)
        {
            roadAnchor = modelToRoute * (centers / wheelCount);
            roadAnchor.y = bottom;
            roadAnchor = Quaternion.Inverse(modelToRoute) * roadAnchor;
        }
    }

    public void SetRoutes(Transform[] r1, Transform[] r2)
    {
        route1 = r1;
        route2 = r2;
    }

    public void StartCar(bool isRouteOne = true)
    {
        if (isRunning) return;

        route = isRouteOne ? route1 : route2;
        if (route == null || route.Length < 2 || System.Array.Exists(route, point => point == null))
        {
            Debug.LogWarning("[Car] A route needs at least two assigned waypoints.", this);
            return;
        }

        isRunning = true;
        RestartRoute(0);
    }

    public void StopCar()
    {
        isRunning = false;
        StopEngineAudio();
    }

    internal bool PrepareDeparture(int waypoint)
    {
        if (route == null || waypoint < 0 || waypoint >= route.Length - 1) return false;
        StopCar();
        RestartRoute(waypoint);
        return true;
    }

    internal void ResumeRoute() => isRunning = true;

    private void RestartRoute(int waypoint)
    {
        StopEngineAudio();
        routePosition = route[waypoint].position;
        nextPoint = waypoint + 1;
        Quaternion rotation = GetModelRotation(route[nextPoint].position - routePosition, route[waypoint].rotation);
        Vector3 position = routePosition - rotation * roadAnchor;
        transform.SetPositionAndRotation(position, rotation);
        body.position = position;
        body.rotation = rotation;
    }

    private void OnDisable() => StopEngineAudio();

    private void StopEngineAudio()
    {
        wheelsMoving = false;
        if (engineAudio) engineAudio.Stop();
    }

    private void LateUpdate()
    {
        BarSoundscape audio = BarSoundscape.For(this);
        if (!audio)
        {
            if (engineAudio && engineAudio.isPlaying) engineAudio.Stop();
            return;
        }

        Vector3 position = transform.position + transform.rotation * roadAnchor + Vector3.up * .55f;
        audio.UpdateCarEngine(transform, position, wheelsMoving, heavyVehicle, ref engineAudio, ref engineFilter);
    }

    private void FixedUpdate()
    {
        if (!isRunning) return;
        if (nextPoint == route.Length)
        {
            wheelsMoving = false;
            if (Time.fixedTime >= restartAt)
                RestartRoute(0);
            return;
        }

        Vector3 target = route[nextPoint].position;
        Quaternion rotation = GetModelRotation(target - routePosition, body.rotation * Quaternion.Inverse(modelToRoute));
        Vector3 nextPosition = Vector3.MoveTowards(routePosition, target, maxSpeed * Time.fixedDeltaTime);
        float distance = Vector3.Distance(routePosition, nextPosition);
        wheelsMoving = distance > .0001f;

        body.MovePosition(nextPosition - rotation * roadAnchor);
        body.MoveRotation(rotation);
        RollWheels(distance);
        routePosition = nextPosition;

        if (nextPosition == target)
        {
            nextPoint++;
            if (nextPoint == route.Length)
                restartAt = Time.fixedTime + Random.Range(45f, 180f);
        }
    }

    private Quaternion GetModelRotation(Vector3 direction, Quaternion fallbackHeading)
    {
        direction.y = 0f;
        Quaternion heading = direction.sqrMagnitude > 0.000001f
            ? Quaternion.LookRotation(direction, Vector3.up)
            : fallbackHeading;
        return heading * modelToRoute;
    }

    private void RollWheels(float distance)
    {
        for (int i = 0; i < wheelPoses.Length; i++)
        {
            ref WheelPose pose = ref wheelPoses[i];
            if (pose.Radius <= 0f) continue;

            pose.Angle = Mathf.Repeat(pose.Angle + distance / pose.Radius * Mathf.Rad2Deg, 360f);
            Quaternion rotation = pose.RestRotation * Quaternion.AngleAxis(pose.Angle, pose.Axle);
            wheelMeshes[i].SetLocalPositionAndRotation(pose.Center - rotation * pose.MeshCenter, rotation);
        }
    }
}
