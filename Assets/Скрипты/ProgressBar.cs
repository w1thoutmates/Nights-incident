using UnityEngine;
using UnityEngine.UI;

public class ProgressBar : MonoBehaviour
{
    [SerializeField] private Slider slider;

    public void Show(float progress)
    {
        slider.SetValueWithoutNotify(Mathf.Lerp(slider.minValue, slider.maxValue, progress));
        gameObject.SetActive(true);
    }

    public void Hide() => gameObject.SetActive(false);
}
