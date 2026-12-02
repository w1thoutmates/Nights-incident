using TMPro;
using UnityEngine;

internal sealed class DialoguePanel
{
    private const float ScreenInset = 100f;
    private const float ElementGap = 8f;
    private readonly RectTransform _canvas;
    private readonly RectTransform _root;
    private readonly TextMeshProUGUI _line;
    private readonly TextMeshProUGUI _speaker;
    private readonly Vector2 _anchorOffset;
    private Vector2 _canvasSize;

    public RectTransform Choices { get; }
    public bool NeedsResize => _canvas && _canvasSize != _canvas.rect.size;

    public DialoguePanel(Canvas canvas, TextMeshProUGUI line, TextMeshProUGUI speaker, RectTransform choices,
        RectTransform root = null)
    {
        _canvas = (RectTransform)canvas.transform;
        _root = root ? root : NewRect("DialoguePanel", _canvas);
        _anchorOffset = root ? root.anchoredPosition : new Vector2(0f, ScreenInset);
        _root.anchorMin = _root.anchorMax = _root.pivot = new Vector2(0.5f, 0f);
        _line = line;
        _speaker = speaker;
        Choices = choices ? choices : NewRect("Choices", _root);
        Attach(_line.rectTransform);
        if (_speaker) Attach(_speaker.rectTransform);
        Attach(Choices);
        _line.raycastTarget = false;
        if (_speaker) _speaker.raycastTarget = false;
        if (Choices.TryGetComponent<TMP_Text>(out var placeholder)) placeholder.raycastTarget = false;
    }

    public void Reflow(float preferredWidth, DialogueChoiceView choices)
    {
        if (!_canvas || !_root || !Choices) return;
        _canvasSize = _canvas.rect.size;
        float width = Mathf.Max(1f, Mathf.Min(preferredWidth, _canvasSize.x * 0.9f));
        float inset = Mathf.Clamp(_anchorOffset.y, 0f, _canvasSize.y * 0.4f);
        float availableHeight = Mathf.Max(1f, _canvasSize.y - inset - 16f);
        _root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);

        float height = ArrangeLabel(_speaker, width, 0f);
        height = ArrangeLabel(_line, width, height);

        float choicesHeight = choices != null && choices.IsVisible
            ? Mathf.Min(choices.Reflow(width), availableHeight * 0.35f)
            : 0f;
        if (choicesHeight > 0f && height > 0f) height += ElementGap;
        Place(Choices, height, choicesHeight);
        height += choicesHeight;

        float scale = height > availableHeight ? availableHeight / height : 1f;
        _root.sizeDelta = new Vector2(width, height);
        float horizontalRoom = Mathf.Max(0f, (_canvasSize.x - width * scale) * 0.5f);
        _root.anchoredPosition = new Vector2(Mathf.Clamp(_anchorOffset.x, -horizontalRoom, horizontalRoom), inset);
        _root.localScale = new Vector3(scale, scale, 1f);
    }

    private static float ArrangeLabel(TMP_Text label, float width, float top)
    {
        if (!label) return top;
        float height = string.IsNullOrEmpty(label.text)
            ? 0f : Mathf.Ceil(label.GetPreferredValues(label.text, width, 0f).y);
        if (height > 0f && top > 0f) top += ElementGap;
        Place(label.rectTransform, top, height);
        return top + height;
    }

    private void Attach(RectTransform element)
    {
        if (element.parent != _root) element.SetParent(_root, false);
        element.anchorMin = new Vector2(0f, 1f);
        element.anchorMax = Vector2.one;
        element.pivot = new Vector2(0.5f, 1f);
        element.localRotation = Quaternion.identity;
        element.localScale = Vector3.one;
    }

    private static void Place(RectTransform element, float top, float height)
    {
        element.sizeDelta = new Vector2(0f, height);
        element.anchoredPosition = new Vector2(0f, -top);
    }

    private static RectTransform NewRect(string name, RectTransform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }
}
