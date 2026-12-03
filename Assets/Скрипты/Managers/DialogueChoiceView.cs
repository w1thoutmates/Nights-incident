using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal sealed class DialogueChoiceView
{
    private static readonly Color RowColor = new Color32(17, 16, 15, 235);
    private static readonly Color SelectedColor = new Color32(111, 111, 111, 30);
    private static readonly Color Accent = new Color32(234, 180, 95, 255);
    private const float HorizontalPadding = 22f;
    private const float VerticalPadding = 12f;
    private const float RowSpacing = 7f;

    private sealed class ChoiceRow
    {
        public Image Background;
        public Image Indicator;
        public TextMeshProUGUI Label;
    }

    private readonly List<ChoiceRow> _rows = new List<ChoiceRow>();
    private ScrollRect _scroll;
    private int _selected;
    private float _layoutWidth = -1f;

    public int ChosenIndex { get; private set; } = -1;
    public bool IsVisible => _scroll && _scroll.gameObject.activeInHierarchy;

    public bool Show(TextMeshProUGUI style, RectTransform area, float fontSize, IReadOnlyList<DialogueChoice> choices)
    {
        Canvas canvas = area ? area.GetComponentInParent<Canvas>() : null;
        if (!canvas || !canvas.isActiveAndEnabled || !area.gameObject.activeInHierarchy || choices.Count == 0) return false;
        if (!canvas.TryGetComponent<GraphicRaycaster>(out _)) canvas.gameObject.AddComponent<GraphicRaycaster>();
        if (!EventSystem.current)
            Debug.LogWarning("Диалог: для выбора мышью нужен EventSystem. Доступны W/S, стрелки, E и Enter.", canvas);

        Hide();
        RectTransform panel = Stretch("Dialogue Choices", area);
        RectTransform viewport = Stretch("Viewport", panel);
        viewport.gameObject.AddComponent<RectMask2D>();
        viewport.gameObject.AddComponent<Image>().color = Color.clear;

        RectTransform content = NewRect("Responses", viewport);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;

        _scroll = panel.gameObject.AddComponent<ScrollRect>();
        _scroll.viewport = viewport;
        _scroll.content = content;
        _scroll.horizontal = false;
        _scroll.movementType = ScrollRect.MovementType.Clamped;
        _scroll.scrollSensitivity = fontSize;

        for (int i = 0; i < choices.Count; i++)
            AddRow(content, style.font, fontSize, choices[i].Text, i);
        SetHighlight(_rows[0], true);
        return true;
    }

    public float Reflow(float width)
    {
        RectTransform content = _scroll.content;
        if (Mathf.Approximately(_layoutWidth, width)) return content.sizeDelta.y;
        _layoutWidth = width;
        float textWidth = Mathf.Max(1f, width - 2f * HorizontalPadding);
        float offset = 0f;
        for (int i = 0; i < _rows.Count; i++)
        {
            TextMeshProUGUI label = _rows[i].Label;
            RectTransform row = _rows[i].Background.rectTransform;
            float height = Mathf.Max(52f, Mathf.Ceil(label.GetPreferredValues(label.text, textWidth, 0f).y)
                + 2f * VerticalPadding);
            row.anchoredPosition = new Vector2(0f, -offset);
            row.sizeDelta = new Vector2(0f, height);
            offset += height + RowSpacing;
        }
        content.sizeDelta = new Vector2(0f, offset - RowSpacing);
        return content.sizeDelta.y;
    }

    private void AddRow(RectTransform parent, TMP_FontAsset font, float fontSize, string text, int index)
    {
        RectTransform row = NewRect($"Response {index + 1}", parent);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = Vector2.one;
        row.pivot = new Vector2(0.5f, 1f);

        Image background = row.gameObject.AddComponent<Image>();
        background.color = RowColor;

        Button button = row.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => Choose(index));

        RectTransform indicatorRect = NewRect("Selection", row);
        indicatorRect.anchorMin = Vector2.zero;
        indicatorRect.anchorMax = Vector2.up;
        indicatorRect.offsetMin = Vector2.zero;
        indicatorRect.offsetMax = new Vector2(4f, 0f);
        Image indicator = indicatorRect.gameObject.AddComponent<Image>();
        indicator.color = Accent;
        indicator.raycastTarget = false;
        indicator.enabled = false;

        RectTransform labelRect = Stretch("Label", row);
        labelRect.offsetMin = new Vector2(HorizontalPadding, VerticalPadding);
        labelRect.offsetMax = new Vector2(-HorizontalPadding, -VerticalPadding);
        var label = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
        label.raycastTarget = false;
        if (font) label.font = font;
        label.fontSize = fontSize;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.text = text;
        _rows.Add(new ChoiceRow { Background = background, Indicator = indicator, Label = label });
    }

    public void ReadKeyboard()
    {
        if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
            SelectRow((_selected + _rows.Count - 1) % _rows.Count);
        else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
            SelectRow((_selected + 1) % _rows.Count);

        if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            Choose(_selected);
    }

    private void SelectRow(int index)
    {
        SetHighlight(_rows[_selected], false);
        _selected = index;
        ChoiceRow selected = _rows[index];
        SetHighlight(selected, true);

        float viewportHeight = _scroll.viewport.rect.height;
        RectTransform content = _scroll.content;
        float hiddenHeight = content.rect.height - viewportHeight;
        if (hiddenHeight <= 0f) return;

        RectTransform selectedRect = selected.Background.rectTransform;
        float top = -selectedRect.anchoredPosition.y;
        float bottom = top + selectedRect.rect.height;
        float scrollOffset = content.anchoredPosition.y;
        if (top < scrollOffset) scrollOffset = top;
        else if (bottom > scrollOffset + viewportHeight)
            scrollOffset = Mathf.Min(top, bottom - viewportHeight);
        _scroll.StopMovement();
        _scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(scrollOffset / hiddenHeight);
    }

    private static void SetHighlight(ChoiceRow row, bool selected)
    {
        row.Background.color = selected ? SelectedColor : RowColor;
        row.Indicator.enabled = selected;
    }

    private void Choose(int index)
    {
        if (ChosenIndex < 0) ChosenIndex = index;
    }

    public void Hide()
    {
        if (_scroll)
        {
            _scroll.gameObject.SetActive(false);
            Object.Destroy(_scroll.gameObject);
        }
        _scroll = null;
        _rows.Clear();
        _layoutWidth = -1f;
        _selected = 0;
        ChosenIndex = -1;
    }

    private static RectTransform Stretch(string name, RectTransform parent)
    {
        RectTransform rect = NewRect(name, parent);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static RectTransform NewRect(string name, RectTransform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }
}
