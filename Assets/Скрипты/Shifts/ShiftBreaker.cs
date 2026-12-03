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
    [SerializeField] private Transform handle;
    [SerializeField] private Vector3 offHandleEuler;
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

    private Quaternion _onHandleRotation;
    private bool _powered = true;
    private ShiftInteriorLighting _interiorLighting;

    internal bool HasBusStopSequence => flashlight && busStopArea && nextShiftEntry;
    internal bool WaitsForBusStop => HasBusStopSequence && shifts && shifts.DayNumber == 1;
    internal bool CanCollectFlashlight => WaitsForBusStop && shifts.CanCloseShift && !flashlight.IsCollected;
    internal bool CanUse => _powered && shifts && shifts.CanCloseShift && !CanCollectFlashlight;
    internal string Status => CanCollectFlashlight ? "Сначала возьмите фонарик с полки" :
        _powered ? "Рубильник включён" : "Рубильник выключен";
    internal bool CanLeaveAtBusStop => WaitsForBusStop && !_powered && flashlight.IsCollected && player &&
        new Bounds(busStopArea.center, busStopArea.size).Contains(
            busStopArea.transform.InverseTransformPoint(player.transform.position));

    private void Awake()
    {
        if (handle) _onHandleRotation = handle.localRotation;
        _interiorLighting = new ShiftInteriorLighting(switchedLights, poweredInteriors);
    }

    private void Update()
    {
        if (WaitsForBusStop && shifts.CanCloseShift && CanLeaveAtBusStop)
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
    }

    internal void TryUse()
    {
        if (!CanUse) return;
        SetPower(false);
        if (click) click.Play();
        if (WaitsForBusStop) ShowClosingObjective();
        else shifts.TryCloseShift();
    }

    internal void ShowClosingObjective()
    {
        var objectives = GameManager.Instance ? GameManager.Instance.objectiveManager : null;
        if (!objectives) return;
        objectives.ResetAll();
        bool leave = WaitsForBusStop && !_powered && flashlight.IsCollected;
        string title = WaitsForBusStop ? "Отключить свет в баре" : "Закрыть смену";
        objectives.SetBigRedText(leave ? "Дойти до автобусной остановки" : title);
        bool needsFlashlight = WaitsForBusStop && !flashlight.IsCollected;
        if (needsFlashlight)
            objectives.SetSmallYellowText(0, "Взять фонарик с полки в щитовой");
        if (_powered)
            objectives.SetSmallYellowText(needsFlashlight ? 1 : 0, "Выключить рубильник в щитовой у торца бара");
    }

    internal IEnumerator WaitForPowerCheck()
    {
        if (!HasBusStopSequence || !player || !basementRoom) yield break;
        var objectives = GameManager.Instance ? GameManager.Instance.objectiveManager : null;
        if (objectives) objectives.SetBigRedText("Проверить рубильник в щитовой");
        yield return new WaitUntil(() => !player || !basementRoom || powerCheckArea.Contains(
            basementRoom.InverseTransformPoint(player.transform.position)));
        if (objectives) objectives.ResetAll();
    }

    internal IEnumerator StartNextShift(int nextDay)
    {
        if (player) player.ShiftControlsLocked = true;
        try
        {
            if (blackout) yield return FadeTo(1f);
            if (flashlight) flashlight.ReturnToShelf();
            if (player && nextShiftEntry) player.MoveToShiftEntry(nextShiftEntry);
            SetPower(true);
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
        if (!on && poweredHum) poweredHum.Stop();
        if (handle) handle.localRotation = on ? _onHandleRotation : Quaternion.Euler(offHandleEuler);
        _interiorLighting.SetPower(on);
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
}
