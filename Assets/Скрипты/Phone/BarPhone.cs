using System.Collections;
using System.Collections.Generic;
using StarterAssets;
using TMPro;
using UnityEngine;

[DefaultExecutionOrder(-50)]
public sealed class BarPhone : MonoBehaviour
{
    [SerializeField] private FirstPersonController player;
    [SerializeField] private InteractionSystem interaction;
    [SerializeField] private Camera viewCamera;
    [SerializeField] private SitDownGameManager seating;
    [SerializeField] private GameObject blackTransition;
    [SerializeField] private KeyCode toggleKey = KeyCode.Tab;
    [SerializeField] private GameObject handsetPrefab;
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private Vector3 cameraOffset = new(0f, -0.013f, 0.25f);
    [Tooltip("Смещение субтитров звонка от середины нижнего края экрана.")]
    [SerializeField] private Vector2 callSubtitlePosition = new(0f, 32f);

    [SerializeField] private PhoneContact[] contacts;
    [SerializeField] private PhoneCallCue[] calls;
    [SerializeField] private PhoneMessageCue[] messages;
    [SerializeField, Min(1)] private float ringSeconds = 16f;
    [SerializeField, Min(0.1f)] private float dialSeconds = 3f;
    [SerializeField, Min(0.1f)] private float bannerSeconds = 4f;
    [SerializeField, Min(0.1f)] private float replyTypingSeconds = 1.4f;
    [SerializeField] private AudioClip ringtone;
    [SerializeField] private AudioClip ringback;
    [SerializeField] private AudioClip paymentSound;
    [SerializeField] private AudioClip notificationSound;
    [SerializeField] private Sprite callSticker;
    [SerializeField] private PhoneContact deliveryContact;
    [SerializeField] private Transform deliveryPoint;
    [SerializeField] private PhoneShop.Listing[] products;
    [SerializeField, Min(0)] private float installationAt = 0.9f;
    [SerializeField, Min(0)] private float transitionSeconds = 1.84f;

    private readonly PhoneCalls _calls = new();
    private readonly PhoneChats _chats = new();
    private readonly HashSet<PhoneCallCue> _fired = new();
    private readonly HashSet<PhoneCallCue> _ended = new();
    private readonly Queue<PhoneCallCue> _pendingCalls = new();
    private PhoneShop _shop;
    private PhoneView _view;
    private StarterAssetsInputs _input;
    private AudioSource _audio;
    private AudioSource _effects;
    private AudioClip _fallbackRing;
    private AudioClip _fallbackDial;
    private bool[] _ringtoneActivity;
    private int _ringtoneWindowSamples;
    private bool _ringtoneAnalyzed;
    private PhoneLine _playedLine;
    private PhoneShop.Order _installing;
    private bool _installationApplied;
    private int _day;
    private float _shiftTime;
    private bool _timingShift;
    private bool _open;
    private bool _inputLocked;
    private bool _cursorLocked;
    private bool _cursorVisible;
    private CursorLockMode _cursorMode;
    private bool _crosshairVisible;
    private readonly Queue<(PhoneContact Contact, string Preview)> _notifications = new();
    private PhoneContact _bannerContact;
    private DialogueManager _subtitlePresenter;
    private float _bannerRemaining;

    internal bool BlocksService { get; private set; }
    private bool SceneHasControl => !player || !player.isActiveAndEnabled || player.ShiftControlsLocked ||
        (seating && (seating.IsSeated || seating.IsTransitioning)) ||
        CustomerSpawner.IsCustomerDialogueActive ||
        (GameManager.Instance && GameManager.Instance.dialogueManager &&
         GameManager.Instance.dialogueManager.isDialogueActive);

    private bool CanInstall => _installing == null && !SceneHasControl && blackTransition && !blackTransition.activeSelf;
    internal bool ConsumesInput => _inputLocked;

    private void Awake()
    {
        if (!player || !interaction || !viewCamera || !handsetPrefab || !handsetPrefab.GetComponentInChildren<Canvas>())
        {
            Debug.LogError("BarPhone: назначьте игрока, камеру, взаимодействие и модель телефона.", this);
            enabled = false;
            return;
        }

        _input = player.GetComponent<StarterAssetsInputs>();
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _effects = gameObject.AddComponent<AudioSource>();
        _effects.playOnAwake = false;
        _fallbackRing = ringtone ? null : CreateTone("Phone ringtone", 1.9f, 610f, 795f, 0.25f, 0.16f);
        _fallbackDial = ringback ? null : CreateTone("Phone ringback", 2f, 425f, 425f, 0.88f, 0.65f);
        AudioClip incoming = ringtone ? ringtone : _fallbackRing;
        if (callSticker && incoming)
        {
            if (incoming.loadState == AudioDataLoadState.Unloaded) incoming.LoadAudioData();
            if (incoming.loadState == AudioDataLoadState.Loaded) AnalyzeRingtone(incoming);
        }
        _shop = new PhoneShop(deliveryPoint);
        _shop.Delivered += OnDeliveryArrived;
        _view = new PhoneView(this, viewCamera, handsetPrefab, font, interaction.HintFont, cameraOffset,
            callSubtitlePosition, callSticker);
        _calls.Changed += OnCallChanged;
        _calls.Ended += OnCallEnded;
        _chats.Changed += Refresh;
        _chats.Received += OnMessageReceived;
        _chats.ActionRequested += SignalPlayerAction;
        _shop.Changed += Refresh;
    }

    private void OnEnable()
    {
        Economy.OnMoneyChanged += OnBalanceChanged;
        if (_calls.State == PhoneCalls.Phase.Incoming) OnCallChanged();
    }

    private void OnDisable()
    {
        Economy.OnMoneyChanged -= OnBalanceChanged;
        Close();
        if (_installing != null)
        {
            StopAllCoroutines();
            if (!_installationApplied) _shop.Install(_installing);
            _installing = null;
            if (blackTransition) blackTransition.SetActive(false);
            SetGameplayLock(false);
        }
        if (_audio) _audio.Stop();
        if (_effects) _effects.Stop();
        if (_subtitlePresenter) _subtitlePresenter.SetPhoneSubtitle(null, null, 0);
        _view?.SetSubtitle(null);
        _view?.SetRinging(false, toggleKey);
        ClearNotification(true);
        BlocksService = false;
    }

    private void OnDestroy()
    {
        _view?.Dispose();
        if (_fallbackRing) Destroy(_fallbackRing);
        if (_fallbackDial) Destroy(_fallbackDial);
    }

    private void Update()
    {
        float delta = Time.unscaledDeltaTime;
        if (_timingShift)
        {
            _shiftTime += Time.deltaTime;
            FireMatching(PhoneCallCue.Trigger.ElapsedTime, cue => _shiftTime >= cue.elapsedSeconds);
        }

        _calls.Tick(_calls.State == PhoneCalls.Phase.Talking ? Time.deltaTime : delta);
        _chats.Tick(delta);
        _shop.Tick(Time.deltaTime);
        StartPendingCall();
        bool sceneHasControl = SceneHasControl;
        if (sceneHasControl) Close();
        UpdateNotification(delta, sceneHasControl);
        _view.Animate(delta, callSticker && _calls.State == PhoneCalls.Phase.Incoming && IsRingtoneAudible());
        if (_installing == null && !sceneHasControl && Input.GetKeyDown(toggleKey))
        {
            if (_open) Close();
            else if (interaction.IsHoldingItem) _view.ShowNotice("Освободите руки, чтобы достать телефон");
            else Open();
        }
    }

    private void LateUpdate()
    {
        _audio.pitch = _calls.State == PhoneCalls.Phase.Talking ? Time.timeScale : 1f;
    }

    internal IEnumerator BeginShift(int day)
    {
        if (!isActiveAndEnabled) yield break;
        _day = day;
        Refresh();
        _shiftTime = 0;
        _timingShift = false;
        _fired.Clear();
        _ended.Clear();
        _calls.ClearAvailability();
        if (day == 1) yield return PlayMilestone(PhoneCallCue.Trigger.SceneStart);
        yield return PlayMilestone(PhoneCallCue.Trigger.BeforeService);
        _timingShift = true;
    }

    internal void FinishShift() => _timingShift = false;

    internal int NextGuestCue(int served, int limit)
    {
        if (!isActiveAndEnabled) return limit;
        if (calls != null)
            foreach (PhoneCallCue cue in calls)
                if (Matches(cue, PhoneCallCue.Trigger.AfterGuestsServed) &&
                    cue.servedGuests > served && cue.servedGuests < limit)
                    limit = cue.servedGuests;
        if (messages != null)
            foreach (PhoneMessageCue cue in messages)
                if (Matches(cue, PhoneMessageCue.Trigger.AfterGuestsServed) &&
                    cue.servedGuests > served && cue.servedGuests < limit)
                    limit = cue.servedGuests;
        return limit;
    }

    internal IEnumerator PlayMilestone(PhoneCallCue.Trigger trigger, int guests = 0)
    {
        if (!isActiveAndEnabled || calls == null) yield break;
        foreach (PhoneCallCue cue in calls)
        {
            if (!Matches(cue, trigger) || (trigger == PhoneCallCue.Trigger.AfterGuestsServed && cue.servedGuests != guests))
                continue;
            if (!Schedule(cue)) continue;
            if (!cue.outgoingOnly && (cue.waitForOutcome || cue.required))
                yield return new WaitUntil(() => !isActiveAndEnabled || _ended.Contains(cue));
        }
    }

    public void SignalPlayerAction(string action)
    {
        if (string.IsNullOrWhiteSpace(action)) return;
        FireMatching(PhoneCallCue.Trigger.PlayerAction, cue => cue.action == action);
        if (messages == null) return;
        foreach (PhoneMessageCue message in messages)
            if (Matches(message, PhoneMessageCue.Trigger.PlayerAction) && message.action == action)
                _chats.Receive(message);
    }

    internal void SendMilestoneMessages(PhoneMessageCue.Trigger trigger, int guests = 0)
    {
        if (!isActiveAndEnabled || messages == null) return;
        foreach (PhoneMessageCue cue in messages)
            if (Matches(cue, trigger) && (trigger != PhoneMessageCue.Trigger.AfterGuestsServed || cue.servedGuests == guests))
                _chats.Receive(cue);
    }

    public void SendMessage(int messageIndex)
    {
        if (messages != null && messageIndex >= 0 && messageIndex < messages.Length)
            _chats.Receive(messages[messageIndex]);
    }

    private void FireMatching(PhoneCallCue.Trigger trigger, System.Predicate<PhoneCallCue> condition)
    {
        if (calls == null || _day == 0) return;
        foreach (PhoneCallCue cue in calls)
            if (Matches(cue, trigger) && condition(cue)) Schedule(cue);
    }

    private bool Matches(PhoneCallCue cue, PhoneCallCue.Trigger trigger) =>
        cue != null && cue.contact && cue.trigger == trigger && (cue.day == 0 || cue.day == _day);

    private bool Matches(PhoneMessageCue cue, PhoneMessageCue.Trigger trigger) =>
        cue != null && cue.contact && cue.trigger == trigger && (cue.day == 0 || cue.day == _day);

    private bool Schedule(PhoneCallCue cue)
    {
        bool canRepeat = cue.trigger == PhoneCallCue.Trigger.PlayerAction && cue.repeat;
        if ((_fired.Contains(cue) && !canRepeat) || _pendingCalls.Contains(cue) || _calls.Script == cue) return false;
        _fired.Add(cue);
        if (cue.outgoingOnly)
        {
            _calls.MakeAvailable(cue);
            return true;
        }
        _ended.Remove(cue);
        _pendingCalls.Enqueue(cue);
        if (cue.waitForOutcome || cue.required) BlocksService = true;
        StartPendingCall();
        return true;
    }

    private void StartPendingCall()
    {
        if (_calls.State != PhoneCalls.Phase.Idle || _pendingCalls.Count == 0 || SceneHasControl) return;
        PhoneCallCue cue = _pendingCalls.Dequeue();
        _calls.Ring(cue, ringSeconds);
    }

    private void OnCallEnded(PhoneCallCue cue, PhoneCalls.Outcome outcome)
    {
        if (cue != null) _ended.Add(cue);
        BlocksService = false;
        foreach (PhoneCallCue pending in _pendingCalls)
            if (pending.waitForOutcome || pending.required) BlocksService = true;
        string action = outcome switch
        {
            PhoneCalls.Outcome.Completed => cue?.completedAction,
            PhoneCalls.Outcome.Missed => cue?.missedAction,
            PhoneCalls.Outcome.Declined => cue?.declinedAction,
            PhoneCalls.Outcome.HungUp => cue?.hungUpAction,
            _ => null
        };
        SignalPlayerAction(action);
    }

    private void OnCallChanged()
    {
        switch (_calls.State)
        {
            case PhoneCalls.Phase.Incoming:
                _view.ShowCall();
                PlayLoop(ringtone ? ringtone : _fallbackRing);
                break;
            case PhoneCalls.Phase.Dialing:
                PlayLoop(ringback ? ringback : _fallbackDial);
                break;
            case PhoneCalls.Phase.Idle:
            case PhoneCalls.Phase.Talking:
                _audio.Stop();
                if (_calls.Line != _playedLine && _calls.Line?.voice)
                    _audio.PlayOneShot(_calls.Line.voice);
                break;
        }
        _playedLine = _calls.Line;
        PresentCallSubtitle();
        UpdateRinging();
        Refresh();
    }

    private void PresentCallSubtitle()
    {
        PhoneLine line = _calls.Line;
        string speaker = line != null && _calls.Contact ? _calls.Contact.DisplayName : null;
        string text = line?.text;
        DialogueManager presenter = GameManager.Instance ? GameManager.Instance.dialogueManager : null;
        bool usePresenter = presenter && presenter.isActiveAndEnabled && presenter.subText;
        if (_subtitlePresenter && (!usePresenter || _subtitlePresenter != presenter))
        {
            _subtitlePresenter.SetPhoneSubtitle(null, null, 0);
            _subtitlePresenter = null;
        }

        if (usePresenter)
        {
            _subtitlePresenter = presenter;
            if (!presenter.HasSeparateSpeakerText)
            {
                text = FormatCallSubtitle(speaker, text);
                speaker = null;
            }
            _view.SetSubtitle(null);
            presenter.SetPhoneSubtitle(speaker, text, _calls.LineDuration);
            return;
        }

        _view.SetSubtitle(FormatCallSubtitle(speaker, text));
    }

    private static string FormatCallSubtitle(string speaker, string text) =>
        string.IsNullOrWhiteSpace(speaker) ? text : $"{speaker}: {text}";

    private void PlayLoop(AudioClip clip)
    {
        _audio.Stop();
        _audio.clip = clip;
        _audio.loop = true;
        _audio.pitch = 1f;
        if (clip) _audio.Play();
    }

    private bool IsRingtoneAudible()
    {
        AudioClip clip = _audio.clip;
        if (!clip || !_audio.isPlaying || clip.loadState != AudioDataLoadState.Loaded) return false;
        if (!_ringtoneAnalyzed) AnalyzeRingtone(clip);
        if (_ringtoneActivity == null) return true;
        int window = _audio.timeSamples / _ringtoneWindowSamples;
        return _ringtoneActivity[Mathf.Clamp(window, 0, _ringtoneActivity.Length - 1)];
    }

    private void AnalyzeRingtone(AudioClip clip)
    {
        _ringtoneAnalyzed = true;
        if (clip.samples <= 0 || clip.channels <= 0) return;

        // Measure the imported waveform once, then follow the audio source's sample position.
        const int windowsPerSecond = 50;
        _ringtoneWindowSamples = Mathf.Max(1, clip.frequency / windowsPerSecond);
        int windowSize = _ringtoneWindowSamples * clip.channels;
        int windowCount = (clip.samples - 1) / _ringtoneWindowSamples + 1;
        var energy = new float[windowCount];
        var samples = new float[Mathf.Min(windowsPerSecond, windowCount) * windowSize];
        float peak = 0f;
        for (int first = 0; first < windowCount; first += windowsPerSecond)
        {
            if (!clip.GetData(samples, first * _ringtoneWindowSamples)) return;
            int batchSize = Mathf.Min(windowsPerSecond, windowCount - first);
            for (int i = 0; i < batchSize; i++)
            {
                int remaining = clip.samples - (first + i) * _ringtoneWindowSamples;
                int count = Mathf.Min(_ringtoneWindowSamples, remaining) * clip.channels;
                float sum = 0f;
                int start = i * windowSize;
                for (int j = start; j < start + count; j++) sum += samples[j] * samples[j];
                energy[first + i] = sum / count;
                peak = Mathf.Max(peak, energy[first + i]);
            }
        }

        _ringtoneActivity = new bool[windowCount];
        const float minimumRelativeRms = 0.06f;
        float threshold = peak * minimumRelativeRms * minimumRelativeRms;
        for (int i = 0; i < windowCount; i++)
            _ringtoneActivity[i] = energy[i] > threshold;
    }

    private void Open()
    {
        _open = true;
        SetGameplayLock(true);
        _cursorVisible = Cursor.visible;
        _cursorMode = Cursor.lockState;
        if (_input)
        {
            _cursorLocked = _input.cursorLocked;
            _input.cursorLocked = false;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        PhoneContact notification = _bannerContact;
        if (notification) ClearNotification(true);
        _view.Open(notification);
        UpdateRinging();
        Refresh();
    }

    private void Close()
    {
        if (!_open) return;
        _open = false;
        if (_input) _input.cursorLocked = _cursorLocked;
        Cursor.lockState = _cursorMode;
        Cursor.visible = _cursorVisible;
        _view.Close();
        UpdateRinging();
        if (_installing == null) SetGameplayLock(false);
    }

    private void UpdateRinging() => _view.SetRinging(_calls.State == PhoneCalls.Phase.Incoming, toggleKey);

    private void SetGameplayLock(bool locked)
    {
        if (_inputLocked == locked) return;
        _inputLocked = locked;
        player.PhoneControlsLocked = locked;
        interaction.PhoneControlsLocked = locked;
        if (_input) { _input.jump = false; _input.look = Vector2.zero; }
        var image = CrosshairController.Instance ? CrosshairController.Instance.CrosshairImage : null;
        if (!image) return;
        if (locked) _crosshairVisible = image.enabled;
        image.enabled = !locked && _crosshairVisible;
    }

    private void OnMessageReceived(PhoneContact contact, string message)
    {
        if (_view.ActiveChat == contact) return;
        _notifications.Enqueue((contact, message));
    }

    private void UpdateNotification(float delta, bool sceneHasControl)
    {
        if (sceneHasControl || _installing != null)
        {
            ClearNotification(true);
            return;
        }
        if (_bannerRemaining > 0 && (_bannerRemaining -= delta) <= 0) ClearNotification();
        if (_bannerRemaining > 0) return;

        while (_notifications.Count > 0)
        {
            var notification = _notifications.Dequeue();
            if (!notification.Contact || _view.ActiveChat == notification.Contact) continue;

            _bannerContact = notification.Contact;
            _bannerRemaining = bannerSeconds;
            _view.ShowNotification(_bannerContact.DisplayName, notification.Preview, toggleKey,
                _bannerContact == deliveryContact);
            if (!_view.ActiveChat && notificationSound) _effects.PlayOneShot(notificationSound);
            break;
        }
    }

    private void ClearNotification(bool immediate = false)
    {
        _bannerContact = null;
        _bannerRemaining = 0;
        _view?.HideNotification(immediate);
    }

    private void OnDeliveryArrived(PhoneShop.Order order) => _chats.Receive(new PhoneMessageCue
    {
        contact = deliveryContact,
        text = $"Заказ «{order.Listing.product.displayName}» доставлен к мусорному баку."
    });

    private void OnBalanceChanged(int balance) => Refresh();
    private void Refresh()
    {
        if (_open) _view.Refresh();
    }

    internal PhoneContact[] Contacts => contacts;
    internal PhoneContact DeliveryContact => deliveryContact;
    internal PhoneShop.Listing[] Products => products;
    internal PhoneCalls Calls => _calls;
    internal PhoneChats Chats => _chats;
    internal PhoneShop Shop => _shop;
    internal string PurchaseError(PhoneShop.Listing listing) => _shop.PurchaseError(listing, _day, CanInstall);
    internal void Dial(PhoneContact contact) => _calls.Dial(contact, dialSeconds);
    internal void Reply(PhoneContact contact, PhoneReply reply)
    {
        if (contact != deliveryContact) _chats.Reply(contact, reply, replyTypingSeconds);
    }

    internal void Purchase(PhoneShop.Listing listing)
    {
        PhoneShop.Order order = _shop.Purchase(listing, _day, CanInstall);
        if (order == null) return;
        if (paymentSound) _effects.PlayOneShot(paymentSound);
        if (listing.product.fulfilment == PhoneProduct.Fulfilment.BarUpgrade)
            StartCoroutine(Install(order));
    }

    private IEnumerator Install(PhoneShop.Order order)
    {
        _installing = order;
        _installationApplied = false;
        Close();
        blackTransition.SetActive(true);
        yield return new WaitForSeconds(installationAt);
        _shop.Install(order);
        _installationApplied = true;
        yield return new WaitForSeconds(Mathf.Max(0, transitionSeconds - installationAt));
        blackTransition.SetActive(false);
        _installing = null;
        SetGameplayLock(false);
    }

    private static AudioClip CreateTone(string title, float period, float first, float second,
        float pulse, float gap)
    {
        const int rate = 22050;
        int length = Mathf.RoundToInt(rate * period);
        var samples = new float[length];
        for (int i = 0; i < length; i++)
        {
            float t = (float)i / rate;
            float active = t < pulse ? t : t - pulse - gap;
            if (active < 0 || active >= pulse) continue;
            float envelope = Mathf.Clamp01(Mathf.Min(active, pulse - active) * 90f);
            samples[i] = 0.16f * envelope * Mathf.Sin(2f * Mathf.PI * (t < pulse ? first : second) * t);
        }
        AudioClip clip = AudioClip.Create(title, length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
