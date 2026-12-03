using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public sealed class VisitorPose : MonoBehaviour
{
    private enum Motion { Idle, Walk, SitDown, SeatedIdle, Talk, StandUp }

    [SerializeField] private Animator animator;
    [SerializeField] private AnimationClip standingIdle;
    [SerializeField] private AnimationClip walk;
    [SerializeField] private AnimationClip sitDown;
    [SerializeField] private AnimationClip seatedIdle;
    [SerializeField] private AnimationClip seatedTalk;
    [SerializeField] private AnimationClip standUp;
    [SerializeField] private AnimationClip drinking;
    [SerializeField, Min(.1f)] private float walkClipSpeed = 1.51f;
    [SerializeField] private Vector3 seatedHips;
    [SerializeField] private Vector3 sitDownEndOffset;
    [SerializeField] private Vector3 standUpEndOffset;
    [SerializeField] private float hipAboveCushion = .10f;
    [SerializeField] private float seatedForwardOffset = .10f;

    public float MoveSpeed { get; set; }
    public float SeatHeight { get; set; }
    public bool IsSeated { get; set; }
    public bool IsDrinking { get; set; }
    public bool IsTalking { get; set; }
    public Vector3? LookTarget { get; set; }
    internal CustomerSpawner Spawner { private get; set; }
    internal VisitorPose DrinkingPartner { get; set; }
    internal float? ConversationReadySince { get; private set; }
    public bool IsStandingUp => _graph.IsValid() && !IsSeated &&
        (_motion == Motion.SeatedIdle || _motion == Motion.Talk || _motion == Motion.SitDown ||
         (_motion == Motion.StandUp && !Finished(Motion.StandUp)));
    public bool IsFinishingGesture => _sipping;
    public Vector3? EyePosition => _head ? _head.position + transform.up * .085f + transform.forward * .065f : null;

    private const float BlendTime = .22f;
    private const float DrinkStart = .19f;
    private const float DrinkEnd = .68f;
    private readonly float[] _weights = new float[6];
    private PlayableGraph _graph;
    private AnimationMixerPlayable _body;
    private AnimationLayerMixerPlayable _layers;
    private AnimationClipPlayable[] _clips;
    private AnimationClipPlayable _drink;
    private AvatarMask _drinkMask;
    private Transform _visualRoot;
    private Transform _head;
    private Transform _hips;
    private Transform _upperArm;
    private Transform _forearm;
    private Transform _hand;
    private Transform _glass;
    private Vector3 _rootRest;
    private Quaternion _palmToWrist;
    private Motion _motion;
    private float _walkBlend;
    private float _grip;
    private Vector3 _headForward;
    private Quaternion _lookOffset = Quaternion.identity;
    private float _sipClock;
    private float _nextSip;
    private bool _sipping;
    private AudioSource _conversationAudio;

    private void Awake()
    {
        if (!animator || !animator.isHuman || !standingIdle || !walk || !sitDown ||
            !seatedIdle || !seatedTalk || !standUp || !drinking) return;

        _visualRoot = animator.transform;
        _rootRest = _visualRoot.localPosition;
        _head = animator.GetBoneTransform(HumanBodyBones.Head);
        _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        _upperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        _forearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        _hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        if (!_head || !_hips || !_upperArm || !_forearm || !_hand) return;

        _headForward = _head.InverseTransformDirection(transform.forward);
        Transform finger = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
        Vector3 palm = finger ? finger.position - _hand.position : _hand.position - _forearm.position;
        _palmToWrist = Quaternion.Inverse(Quaternion.LookRotation(palm, transform.up)) * _hand.rotation;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        _graph = PlayableGraph.Create("Visitor animation");
        _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        _body = AnimationMixerPlayable.Create(_graph, _weights.Length);
        AnimationClip[] clips = { standingIdle, walk, sitDown, seatedIdle, seatedTalk, standUp };
        _clips = new AnimationClipPlayable[clips.Length];
        for (int i = 0; i < clips.Length; i++)
        {
            _clips[i] = AnimationClipPlayable.Create(_graph, clips[i]);
            _graph.Connect(_clips[i], 0, _body, i);
        }
        _clips[(int)Motion.Idle].SetTime(Random.Range(0f, standingIdle.length));
        _clips[(int)Motion.SeatedIdle].SetTime(Random.Range(0f, seatedIdle.length));
        _weights[(int)Motion.Idle] = 1f;

        // The drinking clip raises the left hand. Leave the seated pose and the free arm on the base layer.
        _drinkMask = new AvatarMask();
        for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            _drinkMask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
        _drinkMask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
        _drinkMask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
        _drinkMask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
        _layers = AnimationLayerMixerPlayable.Create(_graph, 2);
        _drink = AnimationClipPlayable.Create(_graph, drinking);
        _graph.Connect(_body, 0, _layers, 0);
        _graph.Connect(_drink, 0, _layers, 1);
        _layers.SetInputWeight(0, 1f);
        _layers.SetLayerMaskFromAvatarMask(1, _drinkMask);
        AnimationPlayableOutput.Create(_graph, "Visitor", animator).SetSourcePlayable(_layers);
        _nextSip = Random.Range(3f, 6f);
        _graph.Play();
    }

    public void HoldGlass(Transform glass)
    {
        _glass = glass;
        glass.SetParent(_hand ? _hand : transform, true);
        if (!_hand) glass.SetLocalPositionAndRotation(new Vector3(-.2f, 1f, .23f), Quaternion.identity);
    }

    internal void ReleaseGlass() => _glass = null;

    private void LateUpdate()
    {
        if (!_graph.IsValid()) return;
        float dt = Time.deltaTime;
        UpdateMotion(dt);
        float sip = UpdateSip(dt);

        _visualRoot.localPosition = _rootRest;
        _graph.Evaluate(dt);
        AlignToSeat();
        UpdateLook(dt, sip);
        if (_glass) PositionGlass(dt, sip);
        BarSoundscape audio = BarSoundscape.For(this);
        if (audio)
            audio.GuestVoice(transform, EyePosition ?? transform.position, _motion == Motion.Talk &&
                IsTalking && !_sipping && DrinkingPartner && DrinkingPartner.isActiveAndEnabled,
                ref _conversationAudio);
        else if (_conversationAudio && _conversationAudio.isPlaying)
            StopConversationAudio();
    }

    private void OnDisable() => StopConversationAudio();

    private void StopConversationAudio()
    {
        if (!_conversationAudio) return;
        _conversationAudio.Stop();
        _conversationAudio.volume = 0f;
    }

    private void UpdateMotion(float dt)
    {
        Motion next;
        if (IsSeated)
        {
            if (_motion == Motion.Idle || _motion == Motion.Walk || _motion == Motion.StandUp ||
                (_motion == Motion.SitDown && !Finished(Motion.SitDown)))
                next = Motion.SitDown;
            else
                next = IsTalking && !_sipping ? Motion.Talk : Motion.SeatedIdle;
        }
        else if (_motion == Motion.SitDown || _motion == Motion.SeatedIdle || _motion == Motion.Talk ||
                 (_motion == Motion.StandUp && !Finished(Motion.StandUp)))
        {
            next = Motion.StandUp;
        }
        else
        {
            next = MoveSpeed > .06f ? Motion.Walk : Motion.Idle;
        }

        if (next != Motion.SeatedIdle && next != Motion.Talk)
            ConversationReadySince = null;
        else if (!_sipping && !ConversationReadySince.HasValue)
            ConversationReadySince = Time.time;

        if (next != _motion)
        {
            _motion = next;
            if (next == Motion.SitDown || next == Motion.StandUp)
                _clips[(int)next].SetTime(0);
        }

        float speedRatio = MoveSpeed / walkClipSpeed;
        _walkBlend = Mathf.MoveTowards(_walkBlend, Mathf.Clamp01(speedRatio * 1.6f), dt / BlendTime);
        _clips[(int)Motion.Walk].SetSpeed(Mathf.Clamp(speedRatio, .25f, 1.5f));
        bool locomotion = next == Motion.Idle || next == Motion.Walk;
        float total = 0f;
        for (int i = 0; i < _weights.Length; i++)
        {
            float target = i == (int)next ? 1f : 0f;
            if (locomotion && i == (int)Motion.Idle) target = 1f - _walkBlend;
            if (locomotion && i == (int)Motion.Walk) target = _walkBlend;
            _weights[i] = Mathf.MoveTowards(_weights[i], target, dt / BlendTime);
            total += _weights[i];
        }
        for (int i = 0; i < _weights.Length; i++)
            _body.SetInputWeight(i, _weights[i] / total);
        _clips[(int)Motion.Talk].SetSpeed(_weights[(int)Motion.Talk] > 0f ? 1f : 0f);
    }

    private bool Finished(Motion motion)
    {
        AnimationClipPlayable clip = _clips[(int)motion];
        return clip.GetTime() >= clip.GetAnimationClip().length - .03f;
    }

    private void AlignToSeat()
    {
        float sitting = Mathf.InverseLerp(.15f, .82f, (float)(_clips[(int)Motion.SitDown].GetTime() / sitDown.length));
        float standing = Mathf.InverseLerp(.28f, .95f, (float)(_clips[(int)Motion.StandUp].GetTime() / standUp.length));
        sitting = Mathf.SmoothStep(0f, 1f, sitting);
        standing = Mathf.SmoothStep(0f, 1f, standing);
        // Align the end poses of the three separate takes to the same chair anchor.
        Vector3 seatedCorrection = new Vector3(-seatedHips.x, SeatHeight + hipAboveCushion - seatedHips.y,
            seatedForwardOffset - seatedHips.z);
        Vector3 correction = seatedCorrection * (_body.GetInputWeight((int)Motion.SeatedIdle) +
            _body.GetInputWeight((int)Motion.Talk));
        correction += (seatedCorrection + sitDownEndOffset) * (sitting * _body.GetInputWeight((int)Motion.SitDown));
        correction += (seatedCorrection * (1f - standing) + standUpEndOffset * standing) *
                      _body.GetInputWeight((int)Motion.StandUp);
        _visualRoot.position += transform.rotation * correction;
    }

    private float UpdateSip(float dt)
    {
        if (IsDrinking && _glass && !_sipping)
        {
            _sipClock += dt;
            if (_sipClock >= _nextSip && !IsTalking &&
                (!DrinkingPartner || (ConversationReadySince.HasValue &&
                    DrinkingPartner.ConversationReadySince.HasValue && !DrinkingPartner.IsFinishingGesture)) &&
                (_motion == Motion.SeatedIdle || _motion == Motion.Idle))
            {
                _sipping = true;
                _sipClock = 0f;
                _drink.SetTime(drinking.length * DrinkStart);
            }
        }

        float progress = _sipping ? (float)(_drink.GetTime() / drinking.length) : 0f;
        if (_sipping && (!_glass || progress >= DrinkEnd))
        {
            _sipping = false;
            _nextSip = Random.Range(7f, 11f);
        }
        float layerWeight = _sipping
            ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DrinkStart, .26f, progress)) *
              Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.58f, DrinkEnd, progress))
            : 0f;
        _layers.SetInputWeight(1, layerWeight);
        return _sipping
            ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.23f, .34f, progress)) *
              Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.48f, .66f, progress))
            : 0f;
    }

    private void UpdateLook(float dt, float sip)
    {
        Quaternion targetOffset = Quaternion.identity;
        if (Spawner && Spawner.TryGetPlayerLookDirection(transform, EyePosition.Value, out Vector3 direction))
        {
            Quaternion facing = GetLookRotation(transform.InverseTransformDirection(direction));
            // Correct the evaluated head pose so clip motion does not pull the gaze away from the player.
            Vector3 animatedForward = transform.InverseTransformDirection(_head.TransformDirection(_headForward));
            targetOffset = Quaternion.FromToRotation(animatedForward, facing * Vector3.forward);
        }
        else if (LookTarget.HasValue)
        {
            targetOffset = GetLookRotation(transform.InverseTransformDirection(LookTarget.Value - _head.position));
        }

        targetOffset = Quaternion.Slerp(targetOffset, Quaternion.identity, sip);
        _lookOffset = Quaternion.RotateTowards(_lookOffset, targetOffset, 110f * dt);
        _head.rotation = transform.rotation * _lookOffset * Quaternion.Inverse(transform.rotation) * _head.rotation;
    }

    private static Quaternion GetLookRotation(Vector3 direction)
    {
        float yaw = Mathf.Clamp(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, -65f, 65f);
        float horizontalDistance = new Vector2(direction.x, direction.z).magnitude;
        float pitch = Mathf.Clamp(-Mathf.Atan2(direction.y, horizontalDistance) * Mathf.Rad2Deg, -24f, 24f);
        return Quaternion.Euler(pitch, yaw, 0f);
    }

    private void PositionGlass(float dt, float sip)
    {
        _grip = Mathf.MoveTowards(_grip, 1f, 5f * dt);
        Quaternion cupRotation = transform.rotation * Quaternion.Euler(-sip * 33f, 0f, 0f);
        Vector3 palmDirection = cupRotation * new Vector3(.85f, .2f, .35f).normalized;
        Vector3 wristToCup = palmDirection * .085f - cupRotation * Vector3.up * .01f;
        Vector3 carry = _hips.position + transform.rotation * new Vector3(-.24f, .10f, .27f);
        Vector3 mouth = _head.position + transform.rotation * new Vector3(0f, .015f, .115f);
        Vector3 rim = cupRotation * new Vector3(0f, .065f, -.039f);
        Vector3 wristTarget = Vector3.Lerp(carry, mouth - rim, sip) - wristToCup;
        SolveHoldingArm(Vector3.Lerp(_hand.position, wristTarget, _grip));
        Quaternion gripRotation = Quaternion.LookRotation(palmDirection, cupRotation * Vector3.up) * _palmToWrist;
        _hand.rotation = Quaternion.Slerp(_hand.rotation, gripRotation, _grip);
        _glass.SetPositionAndRotation(_hand.position + wristToCup, cupRotation);
    }

    private void SolveHoldingArm(Vector3 wristTarget)
    {
        Vector3 shoulder = _upperArm.position;
        Vector3 upper = _forearm.position - shoulder;
        Vector3 lower = _hand.position - _forearm.position;
        float a = upper.magnitude;
        float b = lower.magnitude;
        Vector3 offset = wristTarget - shoulder;
        float distance = Mathf.Clamp(offset.magnitude, Mathf.Abs(a - b) + .001f, a + b - .001f);
        Vector3 direction = offset.normalized;
        Vector3 bend = Vector3.ProjectOnPlane(transform.rotation * new Vector3(-.7f, -1f, -.3f), direction).normalized;
        float along = (a * a - b * b + distance * distance) / (2f * distance);
        Vector3 elbow = direction * along + bend * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        _upperArm.rotation = Quaternion.FromToRotation(upper, elbow) * _upperArm.rotation;
        _forearm.rotation = Quaternion.FromToRotation(_hand.position - _forearm.position,
            shoulder + direction * distance - _forearm.position) * _forearm.rotation;
    }

    private void OnDestroy()
    {
        if (_graph.IsValid()) _graph.Destroy();
        if (_drinkMask) Destroy(_drinkMask);
    }
}
