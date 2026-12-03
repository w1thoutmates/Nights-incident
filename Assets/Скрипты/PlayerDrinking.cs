using UnityEngine;
using StarterAssets;

[DisallowMultipleComponent]
public sealed class PlayerDrinking : MonoBehaviour
{
    [SerializeField] private ShiftManager shifts;
    [SerializeField] private FirstPersonController player;
    [SerializeField] private AudioSource voice;
    [SerializeField] private AudioClip swallow;
    [SerializeField] private AudioClip[] burps;
    [SerializeField, Range(0f, 1f)] private float voiceVolume = 0.8f;

    [Header("Питьё")]
    [SerializeField, Min(0.01f)] private float raiseSeconds = 0.42f;
    [SerializeField, Min(0f)] private float sipSeconds = 0.55f;
    [SerializeField, Min(0.01f)] private float lowerSeconds = 0.42f;
    [SerializeField, Range(0f, 15f)] private float headTilt = 7f;

    [Header("Опьянение")]
    [SerializeField, Range(0.01f, 0.5f)] private float firstPortionStrength = 0.18f;
    [SerializeField, Min(0.01f)] private float effectFadeSeconds = 0.7f;
    [SerializeField, Range(0f, 20f)] private float maximumRoll = 7f;
    [SerializeField, Range(0f, 1f)] private float burpChance = 1f / 3f;
    [SerializeField] private Vector2 asideInterval = new Vector2(18f, 28f);
    [SerializeField, Min(0.1f)] private float asideDuration = 1.8f;
    [SerializeField] private string[] asides = { "Ик…", "Ух…", "Так… Где я остановился?", "Ик… Вот и всё на сегодня." };

    [Header("Фон опьянения")]
    [SerializeField] private AudioClip intoxicationAmbience;
    [SerializeField, Range(0f, 1f)] private float firstPortionAmbienceVolume = 0.013f;
    [SerializeField, Range(0f, 1f)] private float secondPortionAmbienceVolume = 0.022f;
    [SerializeField, Range(0f, 1f)] private float thirdPortionAmbienceVolume = 0.038f;
    [SerializeField, Range(10f, 22000f)] private float ambienceLowPassHz = 650f;

    private const float AsideThresholdPortions = 2f;
    private const float BurpThresholdPortions = 3f;
    private const float DoseCurveExponent = 1.65f;
    private const float PortionTolerance = 0.00001f;
    private Container _glass;
    private float _elapsed;
    private bool _swallowed;
    private bool _burpPending;
    private int _day;
    private float _portions;
    private float _asideTimer;
    private int _previousAside = -1;
    private int _previousBurp = -1;
    private InteractionSystem _interaction;
    private AudioSource _ambienceSource;

    internal bool IsDrinking => _glass;
    internal float EffectStrength { get; private set; }
    internal float GlassPoseWeight
    {
        get
        {
            if (!IsDrinking) return 0f;
            float lift = Mathf.Min(_elapsed / raiseSeconds, (DrinkSeconds - _elapsed) / lowerSeconds);
            return Mathf.SmoothStep(0f, 1f, lift);
        }
    }

    internal Quaternion CameraOffset
    {
        get
        {
            float time = Time.time;
            float pitch = Mathf.Sin(time * 1.23f) * 2f * EffectStrength - headTilt * GlassPoseWeight;
            float yaw = Mathf.Cos(time * 0.93f) * 1.8f * EffectStrength;
            float roll = Mathf.Sin(time * 1.6f) * maximumRoll * EffectStrength;
            return Quaternion.Euler(pitch, yaw, roll);
        }
    }

    private float DrinkSeconds => raiseSeconds + sipSeconds + lowerSeconds;
    private DialogueManager Dialogue => GameManager.Instance ? GameManager.Instance.dialogueManager : null;
    private bool ControlsBlocked => (player && player.ShiftControlsLocked) ||
        (_interaction && _interaction.PhoneControlsLocked) || (Dialogue && Dialogue.isDialogueActive);

    private void OnEnable()
    {
        if (shifts) shifts.NextShiftStarting += ResetIntoxication;
    }

    private void Start()
    {
        TryGetComponent(out _interaction);
        if (player && player.cinemachineCamera)
            player.cinemachineCamera.gameObject.AddComponent<DrinkingCameraExtension>().Drinking = this;

        if (intoxicationAmbience) CreateAmbienceSource();
    }

    private void CreateAmbienceSource()
    {
        // Keep the filter on its own emitter so it cannot affect voice or other camera sounds.
        var emitter = new GameObject("Intoxication Ambience");
        emitter.transform.SetParent(transform, false);
        _ambienceSource = emitter.AddComponent<AudioSource>();
        _ambienceSource.playOnAwake = false;
        _ambienceSource.clip = intoxicationAmbience;
        _ambienceSource.loop = true;
        _ambienceSource.spatialBlend = 0f;
        _ambienceSource.volume = 0f;
        if (voice) _ambienceSource.outputAudioMixerGroup = voice.outputAudioMixerGroup;
        emitter.AddComponent<AudioLowPassFilter>().cutoffFrequency = ambienceLowPassHz;
    }

    private void Update()
    {
        if (shifts && shifts.DayNumber != _day)
        {
            _day = shifts.DayNumber;
            ResetIntoxication();
        }

        UpdateEffect(Time.deltaTime);
        UpdateAmbience(Time.deltaTime);
        if (_portions < AsideThresholdPortions - PortionTolerance || asides.Length == 0) return;

        _asideTimer -= Time.deltaTime;
        if (_asideTimer > 0f || ControlsBlocked || IsDrinking || !Dialogue) return;
        int choice = PickVariant(asides.Length, _previousAside);
        if (!Dialogue.TryShowPlayerAside(asides[choice], asideDuration)) return;
        _previousAside = choice;
        ScheduleAside();
    }

    private void UpdateEffect(float deltaTime)
    {
        // Anchor the curve at one full glass and approach the maximum gradually.
        float dose = Mathf.Pow(_portions, DoseCurveExponent);
        float target = 1f - Mathf.Pow(1f - firstPortionStrength, dose);
        float blend = 1f - Mathf.Exp(-deltaTime / effectFadeSeconds);
        EffectStrength = Mathf.Lerp(EffectStrength, target, blend);
    }

    private void UpdateAmbience(float deltaTime)
    {
        if (!_ambienceSource) return;

        int fullPortions = Mathf.FloorToInt(_portions + PortionTolerance);
        float targetVolume = fullPortions switch
        {
            0 => 0f,
            1 => firstPortionAmbienceVolume,
            2 => secondPortionAmbienceVolume,
            _ => thirdPortionAmbienceVolume
        };

        if (targetVolume <= 0f)
        {
            StopAmbience();
            return;
        }

        if (!_ambienceSource.isPlaying) _ambienceSource.Play();
        float blend = 1f - Mathf.Exp(-deltaTime / effectFadeSeconds);
        _ambienceSource.volume = Mathf.Lerp(_ambienceSource.volume, targetVolume, blend);
    }

    private void StopAmbience()
    {
        if (!_ambienceSource) return;
        if (_ambienceSource.isPlaying) _ambienceSource.Stop();
        _ambienceSource.volume = 0f;
    }

    private void ResetIntoxication()
    {
        _portions = 0f;
        EffectStrength = 0f;
        _asideTimer = 0f;
        StopAmbience();
        CancelDrink();
        if (Dialogue) Dialogue.ClearPlayerAside();
    }

    private void OnDisable()
    {
        if (shifts) shifts.NextShiftStarting -= ResetIntoxication;
        StopAmbience();
        CancelDrink();
        if (Dialogue) Dialogue.ClearPlayerAside();
    }

    internal bool CanDrink(Container glass) => isActiveAndEnabled && !IsDrinking &&
        shifts && shifts.CanDrink && !ControlsBlocked && glass && glass.AlcoholicPortions > 0f;

    internal void BeginDrink(Container glass)
    {
        _glass = glass;
        _elapsed = 0f;
        _swallowed = _burpPending = false;
    }

    internal void AdvanceDrink(Container held, float deltaTime)
    {
        if (!isActiveAndEnabled || !shifts || !shifts.CanDrink || ControlsBlocked || held != _glass)
        {
            CancelDrink();
            return;
        }

        _elapsed += deltaTime;
        if (!_swallowed && _elapsed >= raiseSeconds)
        {
            float amount = _glass.AlcoholicPortions;
            if (amount <= 0f)
            {
                CancelDrink();
                return;
            }

            _swallowed = true;
            _burpPending = _portions >= BurpThresholdPortions - PortionTolerance && Random.value < burpChance;
            float previousPortions = _portions;
            _portions += amount;
            if (previousPortions < AsideThresholdPortions - PortionTolerance &&
                _portions >= AsideThresholdPortions - PortionTolerance)
                ScheduleAside();
            _glass.MarkDirty();
            if (voice && swallow) voice.PlayOneShot(swallow, voiceVolume);
        }

        if (_elapsed < DrinkSeconds) return;
        if (_burpPending && voice && burps.Length > 0)
        {
            _previousBurp = PickVariant(burps.Length, _previousBurp);
            if (burps[_previousBurp]) voice.PlayOneShot(burps[_previousBurp], voiceVolume);
        }
        CancelDrink();
    }

    internal void CancelDrink()
    {
        _glass = null;
        _elapsed = 0f;
        _swallowed = _burpPending = false;
    }

    private void ScheduleAside() =>
        _asideTimer = Random.Range(Mathf.Max(0.1f, asideInterval.x), Mathf.Max(0.1f, asideInterval.y));

    private static int PickVariant(int count, int previous) =>
        previous >= 0 && count > 1 ? (previous + Random.Range(1, count)) % count : Random.Range(0, count);
}
