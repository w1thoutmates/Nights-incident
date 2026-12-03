using UnityEngine;

[DisallowMultipleComponent]
public sealed class ShiftFlashlight : MonoBehaviour
{
    [SerializeField] private ShiftBreaker breaker;
    [SerializeField] private GameObject shelfModel;
    [SerializeField] private Collider pickupCollider;
    [SerializeField] private GameObject equippedFlashlight;
    [SerializeField] private KeyCode toggleKey = KeyCode.F;

    internal bool IsCollected { get; private set; }
    internal bool CanCollect => breaker && breaker.CanCollectFlashlight;
    internal bool IsEquipped => IsCollected && equippedFlashlight && equippedFlashlight.activeInHierarchy;
    internal KeyCode ToggleKey => toggleKey;

    internal void Collect()
    {
        if (!CanCollect) return;
        IsCollected = true;
        shelfModel.SetActive(false);
        pickupCollider.enabled = false;
        breaker.ShowClosingObjective();
    }

    internal void ReadToggleInput()
    {
        if (IsCollected && Input.GetKeyDown(toggleKey))
            equippedFlashlight.SetActive(!equippedFlashlight.activeSelf);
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
