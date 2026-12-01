using System.Collections;
using UnityEngine;

public class SitDownGameManager : MonoBehaviour
{
    [SerializeField] private GameObject playerController;
    [SerializeField] private GameObject blackTransition;
    [SerializeField, Min(0f)] private float fadeOutTime = 1f;
    [SerializeField, Min(0f)] private float fadeInTime = 1.2f;
    [SerializeField] private Vector3 seatedEyeOffset = new Vector3(0f, 1.45f, 0f);

    [SerializeField, Range(0f, 179f)] private float seatedYawLimit = 85f;
    [SerializeField, Range(0f, 89f)] private float seatedPitchLimit = 55f;

    private FirstPersonController _movement;
    private CharacterController _collision;
    private Transform _eye;
    private Pose _standingPose;
    private Quaternion _standingEyeRotation;
    private bool _collisionWasEnabled;
    private float _seatedYaw;
    private float _seatedPitch;

    public bool IsSeated { get; private set; }
    public bool IsTransitioning { get; private set; }
    public bool CanSit => isActiveAndEnabled && _movement && _movement.isActiveAndEnabled &&
        _collision && _eye && !IsSeated && !IsTransitioning;

    private void Awake()
    {
        if (!playerController) return;
        _collision = playerController.GetComponent<CharacterController>();
        _movement = playerController.GetComponent<FirstPersonController>();
        if (_movement && _movement.CinemachineCameraTarget)
            _eye = _movement.CinemachineCameraTarget.transform;
    }

    private void Update()
    {
        if (!IsSeated) return;

        Vector2 lookDelta = _movement.GetLookDelta();
        _seatedYaw = Mathf.Clamp(_seatedYaw + lookDelta.x, -seatedYawLimit, seatedYawLimit);
        _seatedPitch = Mathf.Clamp(_seatedPitch + lookDelta.y, -seatedPitchLimit, seatedPitchLimit);
        _eye.localRotation = Quaternion.Euler(_seatedPitch, _seatedYaw, 0f);
    }

    public void Sit(Transform chair)
    {
        if (CanSit && chair) StartCoroutine(Transition(chair));
    }

    public void Stand()
    {
        if (isActiveAndEnabled && IsSeated && !IsTransitioning)
            StartCoroutine(Transition(null));
    }

    private IEnumerator Transition(Transform chair)
    {
        bool sitting = chair != null;
        IsTransitioning = true;
        if (blackTransition)
        {
            blackTransition.SetActive(true);
            yield return new WaitForSeconds(fadeOutTime);
        }

        if (sitting && chair && _movement.isActiveAndEnabled &&
            (!chair.TryGetComponent(out Chair seat) || !seat.isChairOccupied))
        {
            Transform player = playerController.transform;
            _standingPose = new Pose(player.position, player.rotation);
            _standingEyeRotation = _eye.localRotation;
            _collisionWasEnabled = _collision.enabled;
            _movement.enabled = false;
            _collision.enabled = false;

            Vector3 eyeOffset = Quaternion.Inverse(player.rotation) * (_eye.position - player.position);
            Quaternion facing = Quaternion.Euler(0f, chair.eulerAngles.y, 0f);
            player.SetPositionAndRotation(chair.position + facing * (seatedEyeOffset - eyeOffset), facing);
            _seatedYaw = 0f;
            _seatedPitch = 0f;
            _eye.localRotation = Quaternion.identity;
            IsSeated = true;
        }
        else if (!sitting)
        {
            RestoreStandingPose();
        }

        if (blackTransition)
        {
            yield return new WaitForSeconds(fadeInTime);
            blackTransition.SetActive(false);
        }
        IsTransitioning = false;
    }

    private void RestoreStandingPose()
    {
        if (!IsSeated) return;

        if (playerController)
            playerController.transform.SetPositionAndRotation(_standingPose.position, _standingPose.rotation);
        if (_eye) _eye.localRotation = _standingEyeRotation;
        if (_collision) _collision.enabled = _collisionWasEnabled;
        if (_movement) _movement.enabled = true;
        IsSeated = false;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        RestoreStandingPose();
        if (IsTransitioning && blackTransition) blackTransition.SetActive(false);
        IsTransitioning = false;
    }
}
