using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PourStreamVisual))]
public sealed class FaucetWashVisual : MonoBehaviour
{
    [SerializeField] private Transform handle;
    [SerializeField] private Vector3 openHandleEuler = new Vector3(30f, 0f, 0f);
    [SerializeField, Min(.01f)] private float openSeconds = .22f;
    [SerializeField, Min(.01f)] private float closeSeconds = .28f;

    [SerializeField] private Transform nozzle;
    [SerializeField] private Transform basin;
    [SerializeField] private Color waterColor = new Color(.73f, .86f, .93f, .64f);

    private PourStreamVisual _water;
    private Quaternion _closedRotation;
    private float _opening;
    private bool _running;

    private void Awake()
    {
        _water = GetComponent<PourStreamVisual>();
        if (handle) _closedRotation = handle.localRotation;
    }

    internal void SetRunning(bool running)
    {
        if (isActiveAndEnabled) _running = running;
    }

    private void LateUpdate()
    {
        if (!_running && _opening <= 0f) return;

        float duration = _running ? openSeconds : closeSeconds;
        _opening = Mathf.MoveTowards(_opening, _running ? 1f : 0f, Time.deltaTime / duration);
        float flow = Mathf.SmoothStep(0f, 1f, _opening);
        if (handle)
            handle.localRotation = _closedRotation * Quaternion.Slerp(Quaternion.identity,
                Quaternion.Euler(openHandleEuler), flow);

        if (flow > .02f && nozzle && basin)
        {
            Vector3 outlet = nozzle.TransformPoint(Vector3.back);
            float basinHeight = basin.TransformPoint(Vector3.up * .5f).y;
            _water.ShowFaucet(outlet, -nozzle.forward, basinHeight, waterColor, flow);
        }
        else
        {
            _water.Hide();
        }
    }

    private void OnDisable()
    {
        _running = false;
        _opening = 0f;
        if (handle) handle.localRotation = _closedRotation;
        if (_water) _water.Hide();
    }
}
