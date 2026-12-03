using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Events;

public class SimpleDoor : MonoBehaviour
{

    [Header("Door Settings")]
    public Vector3 openRotation = new Vector3(0, -90, 0);
    public Vector3 closedRotation = new Vector3(0, 0, 0);
    public float openSpeed = 50f;
    public bool isDoorLocked = false;
    public string doorLockedMessageText = "";
    public float messageTextShowingDuration = 3f;

    [SerializeField] private UnityEvent onPlayerToggle;
    [SerializeField] private string interactionLabel = "Use door";

    internal string InteractionLabel => interactionLabel;

    [Header("Audio")]
    public AudioSource audioSource;
    public AudioClip StartOpenSound;
    public AudioClip MovingSound;
    public AudioClip OpenedSound;
    public AudioClip ClosedSound;

    private Quaternion closedRot;
    private Quaternion openRot;
    private bool IsOpen = false;
    private bool _visitorPassage;
    private bool _openedForVisitor;
    public bool ReadyForPassage => Quaternion.Angle(transform.localRotation, openRot) < .5f;
    internal bool CanToggle => !isDoorLocked && !_visitorPassage;

    public void BeginVisitorPassage()
    {
        _visitorPassage = true;
        _openedForVisitor = !IsOpen;
        if (_openedForVisitor) SetOpen(true);
    }

    public void EndVisitorPassage()
    {
        if (!_visitorPassage) return;
        _visitorPassage = false;
        if (_openedForVisitor && isActiveAndEnabled) SetOpen(false);
        _openedForVisitor = false;
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        closedRot = closedRotation.Equals(new Vector3(-999, -999, -999)) ? transform.localRotation : Quaternion.Euler(closedRotation);
        openRot = Quaternion.Euler(openRotation);
        IsOpen = transform.localRotation == openRot;
    }

    public void ToggleDoorState()
    {
        if (!CanToggle) return;
        SetOpen(!IsOpen);
        onPlayerToggle?.Invoke();
    }

    private void SetOpen(bool open)
    {
        StopAllCoroutines();
        IsOpen = open;
        StartCoroutine(MoveDoor_CO());
    }

    private IEnumerator MoveDoor_CO()
    {
        Quaternion targetRot = IsOpen ? openRot : closedRot;

        if (audioSource) audioSource.Stop();
        if (audioSource && MovingSound)
        {
            audioSource.clip = MovingSound;
            audioSource.loop = true;
            audioSource.Play();
        }
        if (audioSource && IsOpen && StartOpenSound)
        {
            audioSource.PlayOneShot(StartOpenSound);
        }

        while (Quaternion.Angle(transform.localRotation, targetRot) > 0.1f)
        {
            transform.localRotation = Quaternion.RotateTowards(transform.localRotation, targetRot, openSpeed * Time.deltaTime);
            if (Quaternion.Angle(transform.localRotation, targetRot) <= 0.1f) break;
            yield return null;
        }

        transform.localRotation = targetRot; // Set final Rotation, just in case 
        
        if (audioSource && MovingSound)
        {
            audioSource.Stop();
        }

        AudioClip endSound = IsOpen ? OpenedSound : ClosedSound;

        if (audioSource && endSound)
            audioSource.PlayOneShot(endSound);
    }

    private void OnDisable()
    {
        if (audioSource) audioSource.Stop();
    }

    // private IEnumerator ShowDoorLockedMessageForFewSeconds()
    // {
    //     R.Instance.interactionText.DOFade(255, 0.35f).From(0);
    //     R.Instance.interactionText.text = doorLockedMessageText;
    //     
    //     yield return new WaitForSeconds(messageTextShowingDuration);
    //     
    //     R.Instance.interactionText.text = "";
    //     R.Instance.interactionText.color = Color.white;
    // }
}
