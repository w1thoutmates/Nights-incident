using System.Collections;
using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(AudioSource))]
public sealed class ShiftOutsideFootsteps : MonoBehaviour
{
    [SerializeField] private ShiftBreaker breaker;
    [SerializeField] private FirstPersonController player;
    [SerializeField] private SitDownGameManager seating;
    [SerializeField, Tooltip("Границы зала в мировых координатах.")] private Bounds barInterior;

    [SerializeField] private AudioClip[] steps;
    [SerializeField, Min(.1f)] private float stepInterval = .72f;
    [SerializeField, Range(2f, 3f)] private float listeningSeconds = 2.5f;
    [SerializeField, Min(.1f)] private float retreatSeconds = 3.6f;
    [SerializeField, Min(0f), Tooltip("Расстояние ухода вдоль локальной оси Z источника.")] private float retreatDistance = 8f;

    [SerializeField, Range(0f, 90f)] private float lookAngle = 42f;
    [SerializeField, Min(.1f)] private float turnSeconds = .65f;
    [SerializeField] private DialogueData[] lines;
    [SerializeField, Min(0f)] private float subtitleHoldSeconds = 1.8f;

    private AudioSource _source;
    private int _stepIndex;
    private double _listeningStarted;
    private double _nextStep;
    private bool _listening;
    private bool _played;
    private bool _controlsLocked;

    private void Awake() => _source = GetComponent<AudioSource>();

    private void Update()
    {
        double now = Time.unscaledTimeAsDouble;
        if (_controlsLocked)
        {
            PlayDueStep(now);
            return;
        }

        if (_played || !breaker || !player || !player.CinemachineCameraTarget || steps == null || steps.Length == 0)
            return;

        if (!breaker.isActiveAndEnabled || !breaker.IsFirstShiftClosingInDark || !player.isActiveAndEnabled ||
            !barInterior.Contains(player.transform.position))
        {
            StopListening();
            return;
        }

        if (!_listening)
        {
            _listening = true;
            _listeningStarted = now;
            _nextStep = now;
        }

        PlayDueStep(now);
        if (now - _listeningStarted < listeningSeconds) return;

        DialogueManager dialogue = GameManager.Instance ? GameManager.Instance.dialogueManager : null;
        if (!dialogue || !dialogue.isActiveAndEnabled || dialogue.isDialogueActive ||
            player.PhoneControlsLocked || player.ShiftControlsLocked ||
            (seating && (seating.IsSeated || seating.IsTransitioning))) return;

        _listening = false;
        _played = true;
        StartCoroutine(React(dialogue));
    }

    private IEnumerator React(DialogueManager dialogue)
    {
        player.ShiftControlsLocked = true;
        _controlsLocked = true;

        Vector2 start = player.ShiftViewAngles;
        yield return TurnTo(new Vector2(start.x - lookAngle, 0f), turnSeconds);
        yield return TurnTo(new Vector2(start.x + lookAngle, 0f), turnSeconds * 1.5f);
        yield return TurnTo(start, turnSeconds);

        if (dialogue && !dialogue.isDialogueActive)
            yield return dialogue.TypeDialogueRoutine(lines, holdSeconds: subtitleHoldSeconds);
        ReleaseControls();
        yield return Retreat();
    }

    private void PlayDueStep(double now, float gain = 1f)
    {
        if (now < _nextStep) return;
        _source.PlayOneShot(steps[_stepIndex], gain);
        _stepIndex = (_stepIndex + 1) % steps.Length;
        _nextStep = now + stepInterval;
    }

    private IEnumerator Retreat()
    {
        Vector3 start = transform.position;
        Vector3 end = start + transform.forward * retreatDistance;
        double started = Time.unscaledTimeAsDouble;
        double now = started;
        while (now - started < retreatSeconds)
        {
            float progress = (float)((now - started) / retreatSeconds);
            transform.position = Vector3.Lerp(start, end, progress);
            PlayDueStep(now, 1f - Mathf.SmoothStep(0f, 1f, progress));
            yield return null;
            now = Time.unscaledTimeAsDouble;
        }
        transform.position = end;
    }

    private IEnumerator TurnTo(Vector2 target, float duration)
    {
        if (!player || !player.CinemachineCameraTarget) yield break;
        Vector2 start = player.ShiftViewAngles;
        for (float elapsed = 0f; elapsed < duration && player && player.CinemachineCameraTarget; elapsed += Time.unscaledDeltaTime)
        {
            float blend = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            player.SetShiftViewAngles(new Vector2(
                Mathf.LerpAngle(start.x, target.x, blend), Mathf.Lerp(start.y, target.y, blend)));
            yield return null;
        }
        if (player && player.CinemachineCameraTarget) player.SetShiftViewAngles(target);
    }

    private void StopListening()
    {
        if (!_listening) return;
        _listening = false;
        _source.Stop();
    }

    private void ReleaseControls()
    {
        if (!_controlsLocked) return;
        _controlsLocked = false;
        if (player) player.ShiftControlsLocked = false;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        _listening = false;
        if (_source) _source.Stop();
        ReleaseControls();
    }
}
