using UnityEngine;

[DisallowMultipleComponent]
public sealed class CobwebSpiderMotion : MonoBehaviour
{
    [SerializeField] private Transform web;
    [SerializeField] private Vector3[] route;
    [SerializeField] private Vector3 surfaceNormal = Vector3.up;
    [SerializeField, Min(0f)] private float surfaceOffset = 0.003f;
    [SerializeField, Min(0f)] private float speed = 0.045f;
    [SerializeField, Min(0f)] private float turnSpeed = 540f;
    [SerializeField, Range(0f, 1f)] private float startPhase;

    private Vector3[] _points;
    private Vector3 _normal;
    private int _segment;
    private float _distance;
    private float _length;

    private void Awake()
    {
        if (!web || route == null || route.Length < 3)
        {
            enabled = false;
            return;
        }

        _normal = web.worldToLocalMatrix.transpose.MultiplyVector(surfaceNormal).normalized;
        _points = new Vector3[route.Length];
        for (int i = 0; i < route.Length; i++)
            _points[i] = web.TransformPoint(route[i]) + _normal * surfaceOffset;

        for (int i = 0; i < _points.Length; i++)
            _length += Vector3.Distance(_points[i], _points[(i + 1) % _points.Length]);

        if (_length < 0.001f || _normal == Vector3.zero)
        {
            enabled = false;
            return;
        }

        Advance(_length * startPhase, 360f);
    }

    private void Update()
    {
        Advance(speed * Time.deltaTime, turnSpeed * Time.deltaTime);
    }

    private void Advance(float distance, float turnAngle)
    {
        _distance += Mathf.Repeat(distance, _length);
        for (int i = 0; i <= _points.Length; i++)
        {
            int next = (_segment + 1) % _points.Length;
            Vector3 direction = _points[next] - _points[_segment];
            float segmentLength = direction.magnitude;
            if (segmentLength > 0f && _distance < segmentLength)
            {
                transform.position = _points[_segment] + direction * (_distance / segmentLength);
                Quaternion facing = Quaternion.LookRotation(direction, _normal);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, turnAngle);
                return;
            }

            _distance -= segmentLength;
            _segment = next;
        }
    }
}
