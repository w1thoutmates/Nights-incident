using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static PhoneSkin;

internal sealed class PhoneView
{
    private enum Page { Home, Calls, Chats, Shop }
    private const float Width = 360f;
    private const float Margin = 18f;
    private const float ContentWidth = Width - Margin * 2;

    private readonly BarPhone _phone;
    private readonly TMP_FontAsset _font;
    private readonly PhoneSkin _skin = new();
    private readonly Transform _handset;
    private readonly RectTransform _screen;
    private readonly Image _wallpaper;
    private readonly GraphicRaycaster _raycaster;
    private readonly Canvas _hud;
    private readonly CanvasGroup _banner;
    private readonly TextMeshProUGUI _bannerSender;
    private readonly TextMeshProUGUI _bannerPreview;
    private readonly TextMeshProUGUI _bannerHint;
    private readonly TextMeshProUGUI _notice;
    private readonly TextMeshProUGUI _subtitle;
    private readonly RectTransform _subtitlePanel;
    private readonly TextMeshProUGUI _ringing;
    private readonly Vector3 _shown;
    private readonly Vector3 _hidden;
    private readonly RectTransform _homeControl;
    private RectTransform _content;
    private RectTransform _rows;
    private ScrollRect _scroll;
    private Page _page;
    private PhoneContact _thread;
    private PhoneShop.Listing _confirm;
    private bool _orders;
    private bool _open;
    private bool _showBanner;
    private string _notificationHint;
    private float _bannerProgress;
    private float _noticeRemaining;

    internal PhoneView(BarPhone phone, Camera camera, GameObject handsetPrefab, TMP_FontAsset font, Vector3 offset,
        Vector2 subtitlePosition)
    {
        _phone = phone;
        _font = font ? font : TMP_Settings.defaultFontAsset;
        _shown = offset;
        _handset = UnityEngine.Object.Instantiate(handsetPrefab, camera.transform, false).transform;
        Canvas screen = _handset.GetComponentInChildren<Canvas>();
        screen.worldCamera = camera;
        RectTransform panel = (RectTransform)screen.transform;
        _hidden = offset + Vector3.down * panel.sizeDelta.y * panel.localScale.y * 1.8f;
        _handset.localPosition = _hidden;
        _raycaster = panel.gameObject.AddComponent<GraphicRaycaster>();
        _raycaster.enabled = false;
        Paint(panel, Surface);
        _wallpaper = Paint(Fill(panel, "Обои"), Color.white, _skin.Wallpaper);

        _screen = Fill(panel, "Экраны приложений");
        _homeControl = Anchored(panel, "Домой", new Vector2(0.5f, 0), new Vector2(0.5f, 0),
            Vector2.zero, new Vector2(150, 43));
        Click(_homeControl, () => Navigate(Page.Home));
        Paint(Anchored(_homeControl, "Индикатор Home", new Vector2(0.5f, 0), new Vector2(0.5f, 0),
            new Vector2(0, 14), new Vector2(108, 5)), Ink, _skin.Rounded, Image.Type.Sliced);
        _handset.gameObject.SetActive(false);

        RectTransform hudRect = NewRect("Уведомления телефона", phone.transform);
        _hud = hudRect.gameObject.AddComponent<Canvas>();
        _hud.renderMode = RenderMode.ScreenSpaceOverlay;
        _hud.sortingOrder = 50;
        var scaler = _hud.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1;

        var top = new Vector2(0.5f, 1);
        RectTransform banner = Anchored(hudRect, "Шторка сообщений", top, top, new Vector2(0, 130), new Vector2(580, 128));
        _banner = banner.gameObject.AddComponent<CanvasGroup>();
        _banner.alpha = 0;
        _banner.blocksRaycasts = false;
        _banner.interactable = false;
        Paint(Fill(banner, "Тень", offset: new Vector2(0, -4)), new Color(0, 0, 0, 0.29f), _skin.Rounded, Image.Type.Sliced);
        Paint(Fill(banner, "Карточка"), new Color32(248, 249, 246, 255), _skin.Rounded, Image.Type.Sliced);
        IconTile(Area(banner, 20, 12, 31, 31), Icon.Chat, Green, 24);
        Color bannerInk = new Color32(25, 30, 32, 255);
        Color bannerMuted = new Color32(91, 100, 103, 255);
        Text(Area(banner, 62, 12, 280, 31), "Сообщения", 19, bannerMuted);
        Text(Area(banner, 470, 12, 90, 31), "сейчас", 18, bannerMuted, TextAlignmentOptions.MidlineRight);
        _bannerSender = Text(Area(banner, 20, 48, 540, 33), null, 24, bannerInk, bold: true);
        _bannerPreview = Text(Area(banner, 20, 83, 540, 30), null, 22, bannerInk);
        _bannerSender.overflowMode = _bannerPreview.overflowMode = TextOverflowModes.Ellipsis;
        banner.gameObject.SetActive(false);

        _bannerHint = HudLabel("Чтение сообщения", 126, 660, 43, 24);
        _notice = HudLabel("Подсказка телефона", 183, 660, 43, 24);
        _ringing = HudLabel("Входящий", 126, 650, 54, 25);
        var bottom = new Vector2(0.5f, 0);
        _subtitlePanel = Anchored(hudRect, "Субтитры телефона", bottom, bottom, subtitlePosition, new Vector2(712, 56));
        _subtitle = Text(Fill(_subtitlePanel, "Текст"), null, 36, Color.white, TextAlignmentOptions.Center);
        _subtitle.richText = true;
        _subtitle.geometrySortingOrder = VertexSortingOrder.Reverse;
        _subtitlePanel.gameObject.SetActive(false);

        if (!UnityEngine.Object.FindFirstObjectByType<EventSystem>())
            Debug.LogError("BarPhone: для управления экраном требуется EventSystem.", phone);
    }

    internal void Open(PhoneContact notification)
    {
        _open = true;
        SetHud(_notice, null);
        _noticeRemaining = 0;
        _handset.gameObject.SetActive(true);
        _raycaster.enabled = true;
        _thread = _phone.Calls.State == PhoneCalls.Phase.Idle ? notification : null;
        _page = _phone.Calls.State != PhoneCalls.Phase.Idle ? Page.Calls : _thread ? Page.Chats : Page.Home;
        _confirm = null;
        _orders = false;
        _scroll = null;
    }

    internal void Close()
    {
        _open = false;
        if (_raycaster) _raycaster.enabled = false;
    }

    internal void Animate(float delta)
    {
        if (_handset.gameObject.activeSelf)
        {
            Vector3 target = _open ? _shown : _hidden;
            _handset.localPosition = Vector3.MoveTowards(_handset.localPosition, target, delta * 3);
            if (!_open && _handset.localPosition == _hidden) _handset.gameObject.SetActive(false);
        }

        if (_banner.gameObject.activeSelf)
        {
            _bannerProgress = Mathf.MoveTowards(_bannerProgress, _showBanner ? 1f : 0f, delta * 5);
            _banner.alpha = _bannerProgress;
            ((RectTransform)_banner.transform).anchoredPosition = new Vector2(0,
                Mathf.SmoothStep(130, -14, _bannerProgress));
            if (!_showBanner && _bannerProgress <= 0) _banner.gameObject.SetActive(false);
        }
        if (_noticeRemaining > 0 && (_noticeRemaining -= delta) <= 0) SetHud(_notice, null);
    }

    internal void Dispose()
    {
        if (_handset) UnityEngine.Object.Destroy(_handset.gameObject);
        if (_hud) UnityEngine.Object.Destroy(_hud.gameObject);
        _skin.Dispose();
    }

    internal void ShowNotification(string sender, string preview, KeyCode key)
    {
        _showBanner = true;
        _bannerSender.text = sender;
        _bannerPreview.text = preview;
        _banner.gameObject.SetActive(true);
        _notificationHint = $"[{key}]  Читать сообщение";
        SetHud(_bannerHint, _ringing.transform.parent.gameObject.activeSelf ? null : _notificationHint);
    }

    internal void HideNotification(bool immediate = false)
    {
        _showBanner = false;
        SetHud(_bannerHint, null);
        if (!immediate || !_banner) return;
        _bannerProgress = _banner.alpha = 0;
        _banner.gameObject.SetActive(false);
    }

    internal void ShowNotice(string text)
    {
        _noticeRemaining = 3;
        SetHud(_notice, text);
    }

    internal void SetSubtitle(string text)
    {
        if (!_subtitle) return;
        _subtitle.maxVisibleCharacters = int.MaxValue;
        SetHud(_subtitle, text);
        if (string.IsNullOrEmpty(text)) return;

        const float referenceWidth = 712f;
        float canvasWidth = ((RectTransform)_hud.transform).rect.width;
        float width = canvasWidth > 0 ? Mathf.Min(referenceWidth, canvasWidth * 0.9f) : referenceWidth;
        float height = Mathf.Ceil(_subtitle.GetPreferredValues(text, width, 0).y) + 4;
        _subtitlePanel.sizeDelta = new Vector2(width, height);
    }

    internal void SetRinging(string text)
    {
        SetHud(_ringing, text);
        SetHud(_bannerHint, _showBanner && string.IsNullOrEmpty(text) ? _notificationHint : null);
    }

    internal void ShowCall()
    {
        _page = Page.Calls;
        _scroll = null;
    }

    internal void Refresh(bool resetScroll = false)
    {
        bool hadScroll = _scroll && !resetScroll;
        float oldScroll = hadScroll ? _scroll.verticalNormalizedPosition : 1f;
        _scroll = null;
        if (_content)
        {
            _content.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(_content.gameObject);
        }
        _content = Fill(_screen, "Активное приложение");
        bool activeCall = _page == Page.Calls && _phone.Calls.State != PhoneCalls.Phase.Idle;
        _wallpaper.enabled = _page == Page.Home || activeCall;
        _homeControl.gameObject.SetActive(_page != Page.Home);
        switch (_page)
        {
            case Page.Home: DrawHome(); break;
            case Page.Calls: DrawCalls(); break;
            case Page.Chats: DrawChats(); break;
            case Page.Shop: DrawShop(); break;
        }

        if (!_scroll) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(_rows);
        bool followConversation = _page == Page.Chats && _thread && (!hadScroll || oldScroll < 0.1f);
        _scroll.verticalNormalizedPosition = followConversation ? 0f : oldScroll;
    }

    private void Navigate(Page page)
    {
        _page = page;
        _thread = null;
        _confirm = null;
        _orders = false;
        Refresh(true);
    }

    private void DrawHome()
    {
        PhoneCalls.Phase callState = _phone.Calls.State;
        if (callState != PhoneCalls.Phase.Idle)
        {
            RectTransform call = Area(_content, 59, 39, 242, 48, "Текущий звонок");
            Click(call, () => Navigate(Page.Calls), Teal, _skin.Rounded);
            Glyph(Area(call, 12, 8, 32, 32), Icon.Call, Ink);
            Text(Area(call, 48, 0, 180, 48), callState == PhoneCalls.Phase.Incoming
                ? "Входящий вызов" : "К текущему звонку", 17, Ink);
        }
        float top = _screen.rect.height - 135f;
        App(25, top, "Звонки", Icon.Call, Teal, Page.Calls);
        App(136, top, "Сообщения", Icon.Chat, Green, Page.Chats, UnreadCount());
        App(247, top, "Магазин", Icon.Shop, Copper, Page.Shop);
    }

    private void App(float x, float y, string name, Icon icon, Color color, Page page, int unread = 0)
    {
        RectTransform tile = Area(_content, x, y, 88, 110, name);
        Click(tile, () => Navigate(page));
        IconTile(Area(tile, 8, 0, 72, 72), icon, color, 52);
        Text(Area(tile, -6, 79, 100, 25), name, 17, Ink, TextAlignmentOptions.Center);
        if (unread > 0) Badge(Area(tile, 60, -6, 26, 26), unread, Red);
    }

    private int UnreadCount()
    {
        int count = 0;
        if (_phone.Contacts != null)
            foreach (PhoneContact contact in _phone.Contacts)
                if (contact) count += _phone.Chats.Get(contact).Unread;
        return count;
    }

    private void DrawCalls()
    {
        PhoneCalls calls = _phone.Calls;
        if (calls.State != PhoneCalls.Phase.Idle)
        {
            DrawActiveCall(calls);
            return;
        }

        AppBody("Звонки", () => Navigate(Page.Home));
        Section("Контакты");
        if (_phone.Contacts != null)
            foreach (PhoneContact contact in _phone.Contacts)
                if (contact) PersonRow(contact, null, () => _phone.Dial(contact), Icon.Call);
        if (calls.History.Count == 0) return;

        Section("Недавние");
        for (int i = calls.History.Count - 1; i >= 0; i--)
        {
            PhoneCalls.Entry entry = calls.History[i];
            string result = entry.Result switch
            {
                PhoneCalls.Outcome.Missed => "Пропущен",
                PhoneCalls.Outcome.Declined => "Отклонён",
                PhoneCalls.Outcome.Unavailable => "Недоступен",
                PhoneCalls.Outcome.HungUp => "Сброшен",
                _ => entry.Outgoing ? "Исходящий" : "Входящий"
            };
            PersonRow(entry.Contact, result, () => _phone.Dial(entry.Contact), Icon.Call);
        }
    }

    private void DrawActiveCall(PhoneCalls calls)
    {
        Avatar(Area(_content, 128, 132, 104, 104), calls.Contact, 39);
        Text(Area(_content, 20, 259, 320, 77), calls.Contact.DisplayName, 33, Ink,
            TextAlignmentOptions.Center, bold: true);
        string state = calls.State switch
        {
            PhoneCalls.Phase.Incoming => "Входящий вызов",
            PhoneCalls.Phase.Dialing => "Вызов…",
            _ => "Разговор"
        };
        Text(Area(_content, 20, 344, 320, 37), state, 23, Muted, TextAlignmentOptions.Center);
        float y = _screen.rect.height - 180;
        if (calls.State == PhoneCalls.Phase.Incoming)
        {
            CallControl(calls.Required ? 133 : 200, y, "Ответить", Icon.Call, Green, calls.Accept);
            if (!calls.Required) CallControl(65, y, "Отклонить", Icon.Reject, Red, calls.Cancel);
        }
        else if (!calls.Required)
            CallControl(133, y, calls.State == PhoneCalls.Phase.Dialing ? "Отмена" : "Завершить",
                Icon.Reject, Red, calls.Cancel);
    }

    private void CallControl(float x, float y, string title, Icon icon, Color color, Action pressed)
    {
        RectTransform control = Area(_content, x, y, 94, 112, title);
        Click(control, pressed);
        IconTile(Area(control, 9, 0, 76, 76), icon, color, 52, circle: true);
        Text(Area(control, -10, 81, 114, 28), title, 19, Ink, TextAlignmentOptions.Center);
    }

    private void DrawChats()
    {
        AppBody(_thread ? _thread.DisplayName : "Сообщения", _thread ? CloseThread : () => Navigate(Page.Home));
        if (!_thread)
        {
            if (_phone.Contacts == null) return;
            foreach (PhoneContact contact in _phone.Contacts)
            {
                if (!contact) continue;
                PhoneChats.Thread thread = _phone.Chats.Get(contact);
                string preview = thread.Messages.Count > 0 ? thread.Messages[^1].Text : "Сообщений пока нет";
                PersonRow(contact, preview, () => { _thread = contact; Refresh(true); }, unread: thread.Unread);
            }
            return;
        }

        PhoneChats.Thread active = _phone.Chats.Get(_thread);
        active.Unread = 0;
        if (active.Messages.Count == 0) Section("Сообщений пока нет");
        foreach (var message in active.Messages) Bubble(message.Text, message.Outgoing);
        foreach (PhoneReply[] group in active.ReplyGroups)
            foreach (PhoneReply reply in group)
                if (reply != null) ActionRow(reply.text, () => _phone.Chats.Reply(_thread, reply), Teal);
    }

    private void CloseThread()
    {
        _thread = null;
        Refresh(true);
    }

    private void Bubble(string message, bool outgoing)
    {
        RectTransform row = Row("Сообщение", 46);
        float maxWidth = 250f;
        var bubble = Anchored(row, "Реплика", new Vector2(outgoing ? 1 : 0, 1), new Vector2(outgoing ? 1 : 0, 1),
            Vector2.zero, new Vector2(maxWidth, 46));
        Paint(bubble, outgoing ? Teal : Card, _skin.Rounded, Image.Type.Sliced);
        TextMeshProUGUI text = Text(Fill(bubble, "Текст", 12, 7), message, 21, Ink);
        float width = Mathf.Clamp(text.GetPreferredValues(message).x + 25, 46, maxWidth);
        float height = Mathf.Max(42, Mathf.Ceil(text.GetPreferredValues(message, width - 24, 0).y) + 17);
        bubble.sizeDelta = new Vector2(width, height);
        row.GetComponent<LayoutElement>().preferredHeight = height;
    }

    private void DrawShop()
    {
        bool detail = _confirm != null;
        AppBody(detail ? "Товар" : _orders ? "Мои заказы" : "Магазин",
            detail || _orders ? ReturnToCatalog : () => Navigate(Page.Home));

        RectTransform wallet = Row("Баланс", 70);
        Paint(wallet, new Color32(51, 40, 35, 255), _skin.Rounded, Image.Type.Sliced);
        Text(Area(wallet, 16, 8, 150, 22), "Баланс бара", 16, Muted);
        Text(Area(wallet, 16, 30, 292, 32), $"{Economy.Money} $", 27, Ink, bold: true);
        if (_orders)
        {
            if (_phone.Shop.Orders.Count == 0) Section("Заказов пока нет");
            for (int i = _phone.Shop.Orders.Count - 1; i >= 0; i--)
            {
                PhoneShop.Order order = _phone.Shop.Orders[i];
                ProductRow(order.Listing.product, order.Status, null);
            }
            return;
        }
        if (detail)
        {
            PhoneShop.Listing listing = _confirm;
            ProductRow(listing.product, $"{listing.product.price} $", null);
            if (!string.IsNullOrWhiteSpace(listing.product.description)) Paragraph(listing.product.description);
            string error = _phone.PurchaseError(listing);
            if (error == null)
                ActionRow($"Купить за {listing.product.price} $", () =>
                {
                    _confirm = null;
                    _orders = true;
                    _phone.Purchase(listing);
                    if (_open) Refresh(true);
                }, Copper);
            else Section(error);
            return;
        }

        RectTransform orders = Row("Мои заказы", 48);
        Click(orders, () => { _orders = true; Refresh(true); }, Card, _skin.Rounded);
        Glyph(Area(orders, 12, 7, 34, 34), Icon.Orders, Muted);
        Text(Area(orders, 50, 0, 259, 48), "Мои заказы", 19, Ink);
        Section("Каталог");
        if (_phone.Products == null) return;
        foreach (PhoneShop.Listing listing in _phone.Products)
        {
            if (listing?.product == null) continue;
            string reason = _phone.PurchaseError(listing);
            if (reason != null)
                ProductRow(listing.product, reason, null, unavailable: true);
            else
                ProductRow(listing.product, $"{listing.product.price} $", () => { _confirm = listing; Refresh(true); });
        }
    }

    private void ReturnToCatalog()
    {
        _confirm = null;
        _orders = false;
        Refresh(true);
    }

    private void ProductRow(PhoneProduct product, string caption, Action clicked, bool unavailable = false)
    {
        RectTransform row = Row(product.displayName, 83);
        if (clicked != null) Click(row, clicked, Card, _skin.Rounded);
        else Paint(row, Card, _skin.Rounded, Image.Type.Sliced);
        bool ingredient = product.fulfilment == PhoneProduct.Fulfilment.IngredientDelivery;
        IconTile(Area(row, 10, 12, 59, 59), ingredient ? Icon.Bottle : Icon.Upgrade,
            unavailable ? Surface : ingredient ? new Color32(37, 83, 77, 255) : Copper, 46);
        Text(Area(row, 80, 10, 231, 43), product.displayName, 21, unavailable ? Muted : Ink, bold: true);
        Text(Area(row, 80, 52, 231, 23), caption, 17, unavailable ? Muted : new Color32(243, 187, 141, 255));
    }

    private void PersonRow(PhoneContact contact, string summary, Action pressed, Icon? action = null, int unread = 0)
    {
        RectTransform row = Row(contact.DisplayName, 68);
        Click(row, pressed);
        Avatar(Area(row, 0, 9, 48, 48), contact, 20);
        bool trailing = action.HasValue || unread > 0;
        float width = trailing ? 214 : 267;
        TextMeshProUGUI title = Text(Area(row, 60, summary == null ? 13 : 7, width, summary == null ? 40 : 30),
            contact.DisplayName, 21, Ink, bold: true);
        title.overflowMode = TextOverflowModes.Ellipsis;
        if (!string.IsNullOrEmpty(summary))
        {
            TextMeshProUGUI preview = Text(Area(row, 60, 38, width, 23), FirstLine(summary), 17, Muted);
            preview.overflowMode = TextOverflowModes.Ellipsis;
        }
        if (action.HasValue) Glyph(Area(row, 282, 14, 37, 37), action.Value, new Color32(117, 213, 171, 255));
        if (unread > 0) Badge(Area(row, 289, 21, 28, 26), unread, Green);
        Paint(Area(row, 59, 67, 265, 1), Card);
    }

    private void Avatar(RectTransform rect, PhoneContact contact, int fontSize)
    {
        Paint(rect, new Color32(38, 72, 80, 255), _skin.Circle);
        string name = contact.DisplayName.TrimStart();
        Text(Fill(rect, "Инициал"), name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?",
            fontSize, Ink, TextAlignmentOptions.Center, bold: true);
    }

    private void Badge(RectTransform rect, int count, Color color)
    {
        Paint(rect, color, _skin.Rounded, Image.Type.Sliced);
        Text(Fill(rect, "Непрочитанные"), count > 99 ? "99+" : count.ToString(), 12, Ink,
            TextAlignmentOptions.Center, bold: true);
    }

    private void AppBody(string title, Action back)
    {
        RectTransform button = Area(_content, 9, 22, 46, 49, "Назад");
        Click(button, back);
        Glyph(Area(button, 6, 8, 32, 32), Icon.Back, Ink);
        Text(Area(_content, 58, 18, 286, 58), title, 28, Ink, bold: true).overflowMode = TextOverflowModes.Ellipsis;
        Paint(Area(_content, Margin, 84, ContentWidth, 1), Card);

        RectTransform viewport = Area(_content, Margin, 99, ContentWidth, _screen.rect.height - 151);
        viewport.gameObject.AddComponent<RectMask2D>();
        Paint(viewport, Color.clear).raycastTarget = true;
        _scroll = viewport.gameObject.AddComponent<ScrollRect>();
        _scroll.viewport = viewport;
        _scroll.horizontal = false;
        _scroll.movementType = ScrollRect.MovementType.Clamped;
        _scroll.scrollSensitivity = 28;
        _rows = Area(viewport, 0, 0, ContentWidth, 0);
        var layout = _rows.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 8;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;
        _rows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        _scroll.content = _rows;
    }

    private void Section(string title) => Text(Fill(Row("Раздел", 30), "Заголовок", 2), title, 19, Muted, bold: true);

    private void Paragraph(string body)
    {
        RectTransform row = Row("Описание", 38);
        TextMeshProUGUI label = Text(Fill(row, "Текст", 2, 4), body, 20, Muted);
        row.GetComponent<LayoutElement>().preferredHeight = label.GetPreferredValues(body, ContentWidth - 4, 0).y + 10;
    }

    private void ActionRow(string caption, Action clicked, Color color)
    {
        RectTransform row = Row(caption, 48);
        Click(row, clicked, color, _skin.Rounded);
        TextMeshProUGUI text = Text(Fill(row, "Подпись", 12, 4), caption, 20, Ink, TextAlignmentOptions.Center);
        row.GetComponent<LayoutElement>().preferredHeight =
            Mathf.Max(48, text.GetPreferredValues(caption, ContentWidth - 24, 0).y + 15);
    }

    private RectTransform Row(string name, float height)
    {
        RectTransform rect = NewRect(name, _rows);
        rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        return rect;
    }

    private void IconTile(RectTransform rect, Icon icon, Color color, float glyphSize, bool circle = false)
    {
        Paint(rect, color, circle ? _skin.Circle : _skin.Rounded);
        Glyph(Anchored(rect, icon.ToString(), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, Vector2.one * glyphSize), icon, Color.white);
    }

    private void Glyph(RectTransform rect, Icon icon, Color color) => Paint(rect, color, _skin.GetIcon(icon));

    private static void Click(RectTransform rect, Action pressed, Color? color = null, Sprite sprite = null)
    {
        var image = Paint(rect, color ?? Color.clear, sprite, sprite ? Image.Type.Sliced : Image.Type.Simple);
        image.raycastTarget = true;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = color.HasValue ? Selectable.Transition.ColorTint : Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => pressed());
    }

    private static Image Paint(RectTransform rect, Color color, Sprite sprite = null, Image.Type type = Image.Type.Simple)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.type = type;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private TextMeshProUGUI HudLabel(string name, float bottom, float width, float height, float fontSize)
    {
        var anchor = new Vector2(0.5f, 0);
        var rect = Anchored(_hud.transform, name, anchor, anchor, new Vector2(0, bottom), new Vector2(width, height));
        var label = Text(Fill(rect, "Текст", 12, 3), null, fontSize, Ink, TextAlignmentOptions.Center, bold: true);
        label.outlineWidth = 0.18f;
        label.outlineColor = new Color32(0, 0, 0, 255);
        rect.gameObject.SetActive(false);
        return label;
    }

    private static void SetHud(TextMeshProUGUI label, string text)
    {
        if (!label) return;
        label.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(text));
        label.text = text;
    }

    private TextMeshProUGUI Text(RectTransform rect, string value, float size, Color color,
        TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft, bool bold = false)
    {
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = _font;
        label.fontSize = size;
        label.color = color;
        label.text = value;
        label.richText = false;
        label.raycastTarget = false;
        label.alignment = alignment;
        if (bold) label.fontStyle = FontStyles.Bold;
        return label;
    }

    private static string FirstLine(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        int lineBreak = value.IndexOfAny(new[] { '\r', '\n' });
        return lineBreak < 0 ? value : value.Substring(0, lineBreak);
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static RectTransform Area(Transform parent, float x, float y, float width, float height, string name = "Контейнер") =>
        Anchored(parent, name, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -y), new Vector2(width, height));

    private static RectTransform Anchored(Transform parent, string name, Vector2 anchor, Vector2 pivot,
        Vector2 position, Vector2 size)
    {
        RectTransform rect = NewRect(name, parent);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static RectTransform Fill(Transform parent, string name, float x = 0, float y = 0, Vector2 offset = default)
    {
        RectTransform rect = NewRect(name, parent);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(x, y) + offset;
        rect.offsetMax = new Vector2(-x, -y) + offset;
        return rect;
    }
}
