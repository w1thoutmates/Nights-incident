using System;
using System.Collections;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ShiftBreaker : MonoBehaviour
{
    [SerializeField] private ShiftManager shifts;
    [SerializeField] private FirstPersonController player;
    [SerializeField] private Transform nextShiftEntry;
    [SerializeField] private BoxCollider busStopArea;
    [SerializeField] private CarsManager traffic;
    [SerializeField, Min(0)] private int departureWaypoint = 1;
    [SerializeField] private ShiftFlashlight flashlight;
    [SerializeField] private GameObject leverModel;
    [SerializeField] private AnimationClip leverSwitchOff;
    [SerializeField] private GameObject switchSparksHolder;
    [SerializeField] private GameObject switchSparksLight;
    [SerializeField, Min(0f)] private float sparksFlashSeconds = 0.1f;
    [SerializeField] private Light[] switchedLights;
    [SerializeField] private Transform[] poweredInteriors;
    [SerializeField] private AudioSource click;
    [SerializeField] private AudioSource poweredHum;
    [SerializeField] private Transform audioListener;
    [SerializeField] private Transform basementRoom;
    [SerializeField] private Bounds powerCheckArea;
    [SerializeField] private Bounds[] basementListeningAreas = System.Array.Empty<Bounds>();
    [SerializeField] private CanvasGroup blackout;
    [SerializeField] private TMP_Text shiftTitle;
    [SerializeField, Min(0f)] private float fadeSeconds = .45f;
    [SerializeField, Min(0f)] private float titleSeconds = .85f;

    private bool _powered = true;
    private bool _waitingForPower;
    private bool _switching;
    private float _switchElapsed;
    private Coroutine _sparksFlash;
    private ShiftInteriorLighting _interiorLighting;

    internal bool HasBusStopSequence => flashlight && busStopArea && nextShiftEntry;
    internal bool WaitsForBusStop => HasBusStopSequence && shifts && shifts.DayNumber == 1;
    private bool NeedsFlashlight => WaitsForBusStop && !flashlight.IsCollected;
    internal bool IsFirstShiftClosingInDark => WaitsForBusStop && shifts.CanCloseShift && !_powered && flashlight.IsCollected;
    internal bool CanUse => !_switching && (_powered
        ? shifts && shifts.CanCloseShift && !NeedsFlashlight
        : _waitingForPower);
    internal string UseAction => _powered ? "Выключить рубильник" : "Включить рубильник";
    internal string Status => NeedsFlashlight && shifts.CanCloseShift ? "Сначала возьмите фонарик с полки" :
        _powered ? "Рубильник включён" : "Рубильник выключен";
    internal bool CanLeaveAtBusStop => IsFirstShiftClosingInDark && player &&
        new Bounds(busStopArea.center, busStopArea.size).Contains(
            busStopArea.transform.InverseTransformPoint(player.transform.position));

    private void Awake()
    {
        if (leverModel && leverSwitchOff) leverSwitchOff.SampleAnimation(leverModel, 0f);
        _interiorLighting = new ShiftInteriorLighting(
            switchedLights, poweredInteriors, switchSparksLight ? switchSparksLight.transform : null);
    }

    private void Update()
    {
        if (_switching) AdvanceSwitch();
        if (CanLeaveAtBusStop)
            shifts.TryCloseShift();
    }

    private void LateUpdate()
    {
        if (!poweredHum) return;
        bool audible = _powered && ListenerIsInBasement();
        if (audible == poweredHum.isPlaying) return;
        if (audible) poweredHum.Play();
        else poweredHum.Stop();
    }

    private bool ListenerIsInBasement()
    {
        if (!audioListener || !basementRoom) return false;
        Vector3 position = basementRoom.InverseTransformPoint(audioListener.position);
        foreach (Bounds area in basementListeningAreas)
            if (area.Contains(position)) return true;
        return false;
    }

    private void OnDisable()
    {
        if (poweredHum) poweredHum.Stop();
        StopSparksFlash();
    }

    internal void TryUse()
    {
        if (!CanUse) return;
        _switchElapsed = 0f;
        _switching = true;
    }

    private void AdvanceSwitch()
    {
        if (leverModel && leverSwitchOff)
        {
            float duration = leverSwitchOff.length;
            _switchElapsed += Time.unscaledDeltaTime;
            if (_switchElapsed < duration)
            {
                leverSwitchOff.SampleAnimation(leverModel, _powered ? _switchElapsed : duration - _switchElapsed);
                return;
            }
        }

        _switching = false;
        SetPower(!_powered);
        if (click) click.Play();
        PlaySwitchSparks();

        if (!_powered)
        {
            if (WaitsForBusStop) ShowClosingObjective();
            else shifts.TryCloseShift();
        }
    }

    internal void OnFlashlightCollected()
    {
        if (WaitsForBusStop && shifts.CanCloseShift) ShowClosingObjective();
    }

    internal void ShowClosingObjective()
    {
        var objectives = GameManager.Instance ? GameManager.Instance.objectiveManager : null;
        if (!objectives) return;
        objectives.ResetAll();
        bool leave = WaitsForBusStop && !_powered && flashlight.IsCollected;
        string title = WaitsForBusStop ? "Отключить свет в баре" : "Закрыть смену";
        objectives.SetBigRedText(leave ? "Дойти до автобусной остановки" : title);
        bool needsFlashlight = NeedsFlashlight;
        if (needsFlashlight)
            objectives.SetSmallYellowText(0, "Взять фонарик с полки в щитовой");
        if (_powered)
            objectives.SetSmallYellowText(needsFlashlight ? 1 : 0, "Выключить рубильник в щитовой у торца бара");
    }

    internal IEnumerator WaitForPowerCheck()
    {
        if (!HasBusStopSequence || !player || !basementRoom) yield break;
        var objectives = GameManager.Instance ? GameManager.Instance.objectiveManager : null;
        if (objectives) objectives.SetBigRedText("Проверить щитовую");
        yield return new WaitUntil(() => !player || !basementRoom || powerCheckArea.Contains(
            basementRoom.InverseTransformPoint(player.transform.position)));
        if (objectives) objectives.ResetAll();
    }

    internal IEnumerator WaitForPowerRestore()
    {
        if (_powered) yield break;
        _waitingForPower = true;
        var objectives = GameManager.Instance ? GameManager.Instance.objectiveManager : null;
        if (objectives) objectives.SetBigRedText("Включить рубильник в щитовой");
        yield return new WaitUntil(() => _powered);
        _waitingForPower = false;
        if (objectives) objectives.ResetAll();
    }

    internal IEnumerator StartNextShift(int nextDay, Action onFadeOut)
    {
        if (player) player.ShiftControlsLocked = true;
        try
        {
            if (blackout) yield return FadeTo(1f);
            onFadeOut?.Invoke();
            if (player && nextShiftEntry) player.MoveToShiftEntry(nextShiftEntry);
            if (nextDay == 2) SetPower(true);
            Car departingBus = WaitsForBusStop && traffic ? traffic.PrepareBusDeparture(departureWaypoint) : null;
            if (shiftTitle) shiftTitle.text = $"Смена {nextDay}";
            yield return new WaitForSecondsRealtime(titleSeconds);
            if (shiftTitle) shiftTitle.text = string.Empty;
            if (blackout) yield return FadeTo(0f);
            if (departingBus) departingBus.ResumeRoute();
        }
        finally
        {
            if (shiftTitle) shiftTitle.text = string.Empty;
            if (blackout) blackout.alpha = 0f;
            if (player) player.ShiftControlsLocked = false;
        }
    }

    private void SetPower(bool on)
    {
        _powered = on;
        if (leverModel && leverSwitchOff)
            leverSwitchOff.SampleAnimation(leverModel, on ? 0f : leverSwitchOff.length);
        if (!on && poweredHum) poweredHum.Stop();
        _interiorLighting.SetPower(on);
        if (on && flashlight) flashlight.ReturnToShelf();
    }

    private IEnumerator FadeTo(float target)
    {
        float start = blackout.alpha;
        for (float time = 0f; time < fadeSeconds; time += Time.unscaledDeltaTime)
        {
            blackout.alpha = Mathf.Lerp(start, target, time / fadeSeconds);
            yield return null;
        }
        blackout.alpha = target;
    }

    private void PlaySwitchSparks()
    {
        StopSparksFlash();
        if (!switchSparksHolder) return;

        var sparks = switchSparksHolder.GetComponentsInChildren<ParticleSystem>();
        foreach (var system in sparks)
        {
            system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            system.Play(false);
        }

        if (switchSparksLight && sparks.Length > 0 && sparksFlashSeconds > 0f)
            _sparksFlash = StartCoroutine(FlashOnFirstSparks(sparks));
    }

    private IEnumerator FlashOnFirstSparks(ParticleSystem[] sparks)
    {
        while (true)
        {
            yield return null;

            bool waitingForSparks = false;
            foreach (var system in sparks)
            {
                if (!system || !system.gameObject.activeInHierarchy) continue;
                if (system.particleCount > 0)
                {
                    if (switchSparksLight)
                    {
                        switchSparksLight.SetActive(true);
                        yield return new WaitForSecondsRealtime(sparksFlashSeconds);
                        if (switchSparksLight) switchSparksLight.SetActive(false);
                    }

                    _sparksFlash = null;
                    yield break;
                }

                waitingForSparks |= system.isPlaying;
            }

            if (!waitingForSparks) break;
        }

        _sparksFlash = null;
    }

    private void StopSparksFlash()
    {
        if (_sparksFlash != null)
        {
            StopCoroutine(_sparksFlash);
            _sparksFlash = null;
        }

        if (switchSparksLight) switchSparksLight.SetActive(false);
    }
}
