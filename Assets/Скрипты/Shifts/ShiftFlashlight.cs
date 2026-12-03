using UnityEngine;

[DisallowMultipleComponent]
public sealed class ShiftFlashlight : MonoBehaviour
{
    [SerializeField] private ShiftBreaker breaker;
    [SerializeField] private GameObject shelfModel;
    [SerializeField] private Collider pickupCollider;
    [SerializeField] private GameObject equippedFlashlight;
    [SerializeField] private KeyCode toggleKey = KeyCode.F;
    [SerializeField] private AudioClip toggleSound;
    [SerializeField, Range(0f, 1f)] private float toggleVolume = 0.4f;

    private AudioSource toggleAudio;

    internal bool IsCollected { get; private set; }
    internal bool CanCollect => !IsCollected;
    internal bool IsEquipped => IsCollected && equippedFlashlight && equippedFlashlight.activeInHierarchy;
    internal KeyCode ToggleKey => toggleKey;

    internal void Collect()
    {
        if (!CanCollect) return;
        IsCollected = true;
        shelfModel.SetActive(false);
        pickupCollider.enabled = false;
        if (breaker) breaker.OnFlashlightCollected();
    }

    internal void ReadToggleInput()
    {
        if (!IsCollected || !Input.GetKeyDown(toggleKey)) return;

        bool isTurningOn = !equippedFlashlight.activeSelf;
        equippedFlashlight.SetActive(isTurningOn);

        if (!toggleSound) return;

        if (!toggleAudio)
        {
            toggleAudio = gameObject.AddComponent<AudioSource>();
            toggleAudio.playOnAwake = false;
            toggleAudio.spatialBlend = 0f;
        }

        toggleAudio.pitch = isTurningOn ? 1.15f : 0.9f;
        toggleAudio.PlayOneShot(toggleSound, toggleVolume);
    }

    internal void ReturnToShelf()
    {
        if (!IsCollected) return;
        IsCollected = false;
        equippedFlashlight.SetActive(false);
        shelfModel.SetActive(true);
        pickupCollider.enabled = true;
    }
}
