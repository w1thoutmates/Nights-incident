using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class StairSpiderScare : CinemachineExtension
{
    [SerializeField] private ShiftManager shifts;
    [SerializeField] private FirstPersonController player;
    [SerializeField] private Camera viewCamera;
    [SerializeField] private Transform stairEntrance;
    [SerializeField] private Bounds stairArea = new Bounds(Vector3.zero, new Vector3(1.7f, 1.8f, 1.4f));
    [SerializeField] private Transform webMount;
    [SerializeField] private Transform spider;
    [SerializeField] private LineRenderer web;
    [SerializeField] private AudioSource sound;
    [SerializeField] private AudioClip impact;
    [SerializeField] private AudioClip gasp;
    [SerializeField] private AudioClip swatSound;
    [SerializeField, Range(0f, 1f)] private float impactVolume = .54f;
    [SerializeField, Range(0f, 1f)] private float gaspVolume = .8f;
    [SerializeField, Range(0f, 1f)] private float swatVolume = .36f;

    [Header("Спуск и раскачивание")]
    [SerializeField] private Vector3 spiderAttachment = new Vector3(-.075f, -.025f, .009f);
    [SerializeField, Min(.02f)] private float dropSeconds = .075f;
    [SerializeField, Min(.02f), Tooltip("Пауза от рывка паука до начала взмаха.")]
    private float swingSeconds = .78f;
    [SerializeField, Min(.05f)] private float hangingLength = 2.67f;
    [SerializeField, Range(0f, 25f)] private float swingAngle = 7f;
    [SerializeField, Min(.1f)] private float swingPeriod = .48f;

    [Header("Взмах")]
    [SerializeField] private Transform swatRig;
    [SerializeField] private Transform leftShoulder;
    [SerializeField] private AnimationClip swatClip;
    [SerializeField] private Vector3 handOffscreenOffset = new Vector3(.06f, -.55f, -.03f);
    [SerializeField] private ParticleSystem swatBlood;
    [SerializeField, Min(.05f)] private float swatSeconds = .44f;
    [SerializeField, Range(.05f, .95f)] private float contactTime = .34f;
    [SerializeField, Min(.05f)] private float fallSeconds = .51f;
    [SerializeField] private Vector3 knockVelocity = new Vector3(-.65f, -5.7f, 2.65f);
    [SerializeField] private Vector3 tumble = new Vector3(500f, 340f, 620f);

    [Header("Камера")]
    [SerializeField, Min(.02f)] private float recoilSeconds = .075f;
    [SerializeField, Range(0f, 20f)] private float upAngle = 5f;
    [SerializeField, Range(0f, 15f)] private float zoomDegrees = 6f;
    [SerializeField, Range(0f, 1f)] private float aimWeight = .85f;
    [SerializeField, Min(0f)] private float pullBack = .035f;

    [Header("Реплика после скримера")]
    [SerializeField] private DialogueData line;
    [SerializeField, Min(0f)]
    private float subtitleHoldSeconds = 1f;
    

    private bool _played;
    private bool _ownsControls;
    private float _recoil;
    private float _focus;
    private Vector3 _lookPoint;
    private Coroutine _sequence;
    private Vector3 _handPosition;

    protected override void Awake()
    {
        base.Awake();
        if (swatRig) _handPosition = swatRig.localPosition;
    }

    private void Update()
    {
        if (_played || !shifts || shifts.DayNumber != 1 || !shifts.CanCloseShift ||
            !player || !player.isActiveAndEnabled || player.PhoneControlsLocked || player.ShiftControlsLocked ||
            DialogueManager.PlayerIsChoosing || !viewCamera || !stairEntrance || !webMount || !spider) return;

        if (!stairArea.Contains(stairEntrance.InverseTransformPoint(player.transform.position))) return;
        if (Vector3.Dot(player.transform.forward, stairEntrance.forward) < .55f) return;

        _played = true;
        _sequence = StartCoroutine(Play());
    }

    private IEnumerator Play()
    {
        player.ShiftControlsLocked = true;
        _ownsControls = true;
        _lookPoint = webMount.position - webMount.up * hangingLength;

        try
        {
            SetSpiderPose(hangingLength * .26f, 0f);
            spider.gameObject.SetActive(true);
            if (web) web.enabled = true;

            for (float time = 0f; time < dropSeconds; time += Time.unscaledDeltaTime)
            {
                float t = time / dropSeconds;
                _focus = Mathf.SmoothStep(0f, aimWeight, t);
                SetSpiderPose(hangingLength * Mathf.Lerp(.26f, 1f, t), -swingAngle * t);
                yield return null;
            }

            SetSpiderPose(hangingLength, -swingAngle);
            _focus = aimWeight;
            PlaySound(impact, impactVolume);

            float reactionTime = Mathf.Min(recoilSeconds, swingSeconds * .5f);
            bool gasped = false;
            for (float time = 0f; time < swingSeconds; time += Time.unscaledDeltaTime)
            {
                float rise = Mathf.SmoothStep(0f, 1f, time / reactionTime);
                float settle = Mathf.InverseLerp(reactionTime, swingSeconds, time);
                _recoil = rise * Mathf.SmoothStep(1f, .4f, settle);
                SetSpiderPose(hangingLength, SwingAt(time));
                if (!gasped && time >= reactionTime)
                {
                    gasped = true;
                    PlaySound(gasp, gaspVolume);
                }
                yield return null;
            }
            if (!gasped) PlaySound(gasp, gaspVolume);

            yield return Swat();

            DialogueManager dialogue = GameManager.Instance ? GameManager.Instance.dialogueManager : null;
            if (dialogue && dialogue.isActiveAndEnabled && !dialogue.isDialogueActive &&
                line != null && !string.IsNullOrWhiteSpace(line.Text))
                yield return dialogue.TypeDialogueRoutine(new[] { line }, holdSeconds: subtitleHoldSeconds);
        }
        finally
        {
            ResetSequence();
        }
    }

    private IEnumerator Swat()
    {
        bool showHand = swatRig && swatClip;
        if (showHand)
        {
            SampleSwat(0f);
            swatRig.gameObject.SetActive(true);
        }

        float recoilAtSwat = _recoil;
        float contactSeconds = swatSeconds * contactTime;
        float duration = Mathf.Max(swatSeconds, contactSeconds + fallSeconds);
        bool hit = false;
        Vector3 launch = Vector3.zero;
        Quaternion launchRotation = Quaternion.identity;
        Vector3 velocity = webMount.TransformDirection(knockVelocity);

        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            if (showHand && swatRig.gameObject.activeSelf)
            {
                float progress = time / swatSeconds;
                if (progress >= 1f) swatRig.gameObject.SetActive(false);
                else SampleSwat(progress);
            }

            if (time < contactSeconds)
            {
                SetSpiderPose(hangingLength, SwingAt(swingSeconds + time));
            }
            else
            {
                if (!hit)
                {
                    hit = true;
                    launch = spider.position;
                    launchRotation = spider.rotation;
                    if (web) web.enabled = false;
                    PlaySound(swatSound, swatVolume);
                    PlayBlood(launch);
                }

                float fall = time - contactSeconds;
                float fade = Mathf.SmoothStep(1f, 0f, fall / fallSeconds);
                _focus = aimWeight * fade;
                _recoil = recoilAtSwat * fade;
                spider.SetPositionAndRotation(launch + velocity * fall + Physics.gravity * (.5f * fall * fall),
                    launchRotation * Quaternion.Euler(tumble * fall));
            }

            yield return null;
        }
    }

    private void SampleSwat(float progress)
    {
        swatClip.SampleAnimation(swatRig.gameObject, swatClip.length * progress);
        if (leftShoulder) leftShoulder.localScale = Vector3.zero;

        float raise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.06f, contactTime, progress));
        float lowerStart = Mathf.Lerp(contactTime, 1f, .2f);
        float lower = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lowerStart, .89f, progress));
        swatRig.localPosition = _handPosition + handOffscreenOffset * (1f - raise * (1f - lower));
    }

    private float SwingAt(float time) =>
        -swingAngle * Mathf.Exp(-time / swingSeconds) * Mathf.Cos(2f * Mathf.PI * time / swingPeriod);

    private void SetSpiderPose(float length, float angle)
    {
        Quaternion swing = webMount.rotation * Quaternion.Euler(0f, 0f, angle);
        Vector3 attachment = webMount.position + swing * (Vector3.down * length);
        spider.SetPositionAndRotation(attachment - swing * spiderAttachment, swing);

        if (!web) return;
        web.SetPosition(0, webMount.position);
        web.SetPosition(1, attachment);
    }

    private void PlayBlood(Vector3 contact)
    {
        if (!swatBlood && webMount) swatBlood = webMount.GetComponentInChildren<ParticleSystem>(true);
        if (!swatBlood || !viewCamera) return;

        Transform view = viewCamera.transform;
        Vector3 towardViewer = (view.position - contact).normalized;
        Vector3 position = contact + towardViewer * .08f - view.right * .095f;
        Vector3 direction = towardViewer * .85f - view.right * .22f + view.up * .38f;
        swatBlood.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        swatBlood.Play();
    }

    private void PlaySound(AudioClip clip, float volume)
    {
        if (sound && clip) sound.PlayOneShot(clip, volume);
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || !_ownsControls) return;

        state.PositionCorrection -= state.RawOrientation * Vector3.forward * (pullBack * _recoil);
        Quaternion lookAtSpider = Quaternion.LookRotation(_lookPoint - state.GetCorrectedPosition(), Vector3.up);
        Quaternion focus = Quaternion.Slerp(state.GetCorrectedOrientation(), lookAtSpider, _focus);
        state.OrientationCorrection = Quaternion.Inverse(state.RawOrientation) * focus *
            Quaternion.Euler(-upAngle * _recoil, 0f, 0f);
        state.Lens.FieldOfView = Mathf.Max(1f, state.Lens.FieldOfView - zoomDegrees * _recoil);
    }

    private void OnDisable()
    {
        if (_sequence != null) StopCoroutine(_sequence);
        if (sound) sound.Stop();
        if (swatBlood) swatBlood.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ResetSequence();
    }

    private void ResetSequence()
    {
        _sequence = null;
        _recoil = _focus = 0f;
        if (web) web.enabled = false;
        if (spider) spider.gameObject.SetActive(false);
        if (swatRig)
        {
            swatRig.gameObject.SetActive(false);
            swatRig.localPosition = _handPosition;
        }
        if (_ownsControls && player) player.ShiftControlsLocked = false;
        _ownsControls = false;
    }
}