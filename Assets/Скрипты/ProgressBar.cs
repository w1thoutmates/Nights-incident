using UnityEngine;
using UnityEngine.UI;

public class ProgressBar : MonoBehaviour
{
    [SerializeField] private Slider slider;
    [SerializeField, Min(.01f)] private float fadeDuration = .18f;

    private CanvasGroup _group;
    private bool _visible;

    private void Awake()
    {
        if (!TryGetComponent(out _group)) _group = gameObject.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.interactable = false;
        _group.blocksRaycasts = false;
    }

    private void OnDisable()
    {
        _visible = false;
        _group.alpha = 0f;
    }

    public void Show(float progress)
    {
        slider.SetValueWithoutNotify(Mathf.Lerp(slider.minValue, slider.maxValue, progress));
        _visible = true;
        gameObject.SetActive(true);
    }

    public void Hide() => _visible = false;

    private void LateUpdate()
    {
        _group.alpha = Mathf.MoveTowards(_group.alpha, _visible ? 1f : 0f,
            Time.unscaledDeltaTime / Mathf.Max(.01f, fadeDuration));
        if (!_visible && _group.alpha == 0f) gameObject.SetActive(false);
    }
}
