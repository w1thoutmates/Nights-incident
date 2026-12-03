using System.Collections;
using TMPro;
using UnityEngine;

public class MoneyHUD : MonoBehaviour
{
    public TMP_Text moneyText;
    public string format = "Money: {0}";

    [SerializeField] private TMP_FontAsset cashGainFont;
    [SerializeField] private FontStyles cashGainFontStyle = FontStyles.Bold;
    [SerializeField] private Color cashGainColor = new Color(.48f, 1f, .52f);
    [SerializeField, Min(.01f)] private float cashGainDuration = .95f;
    [SerializeField, Min(0f)] private float cashGainRise = 38f;

    private TextMeshProUGUI _cashGain;
    private Coroutine _cashGainAnimation;

    private void OnEnable()
    {
        Economy.OnMoneyChanged += OnMoneyChanged;
        Economy.OnEarningsAdded += ShowCashGain;
        Refresh(Economy.Money);
    }

    private void OnDisable()
    {
        Economy.OnMoneyChanged -= OnMoneyChanged;
        Economy.OnEarningsAdded -= ShowCashGain;
        if (_cashGainAnimation != null)
        {
            StopCoroutine(_cashGainAnimation);
            _cashGainAnimation = null;
        }
        if (_cashGain) _cashGain.gameObject.SetActive(false);
    }

    private void OnMoneyChanged(int money)
    {
        Refresh(money);
    }

    private void Refresh(int money)
    {
        if (moneyText == null) return;
        moneyText.text = string.Format(format, money);
    }

    private void ShowCashGain(int amount)
    {
        if (!moneyText) return;
        if (!_cashGain)
        {
            _cashGain = new GameObject("Cash gain", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            _cashGain.fontSize = moneyText.fontSize * .85f;
            _cashGain.alignment = TextAlignmentOptions.BottomRight;
            _cashGain.raycastTarget = false;

            RectTransform popup = _cashGain.rectTransform;
            popup.SetParent(moneyText.rectTransform, false);
            popup.anchorMin = Vector2.up;
            popup.anchorMax = Vector2.one;
            popup.pivot = new Vector2(1f, 0f);
            popup.sizeDelta = new Vector2(0f, moneyText.rectTransform.rect.height);
        }

        if (_cashGainAnimation != null) StopCoroutine(_cashGainAnimation);
        _cashGain.font = cashGainFont ? cashGainFont : moneyText.font;
        _cashGain.fontSharedMaterial = cashGainFont ? cashGainFont.material : moneyText.fontSharedMaterial;
        _cashGain.fontStyle = cashGainFont ? cashGainFontStyle : moneyText.fontStyle;
        _cashGain.text = $"+{amount}$";
        _cashGain.gameObject.SetActive(true);
        _cashGainAnimation = StartCoroutine(AnimateCashGain());
    }

    private IEnumerator AnimateCashGain()
    {
        float duration = Mathf.Max(.01f, cashGainDuration);
        _cashGain.color = cashGainColor;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            float t = elapsed / duration;
            _cashGain.rectTransform.anchoredPosition = Vector2.up * (-8f + cashGainRise * t);
            _cashGain.alpha = cashGainColor.a * (1f - t * t);
            yield return null;
        }

        _cashGain.gameObject.SetActive(false);
        _cashGainAnimation = null;
    }
}
