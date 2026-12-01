using UnityEngine;

public class SitDownInteract : MonoBehaviour
{
    public bool CanInteract = true;
    [SerializeField] private SitDownGameManager sitDownGameManager;

    internal SitDownGameManager Manager => sitDownGameManager;

    internal bool TryGetChair(Collider collider, out Transform chair)
    {
        chair = null;
        if (!isActiveAndEnabled || !CanInteract || !Manager || !Manager.CanSit) return false;

        for (Transform target = collider.transform; target; target = target.parent)
        {
            if (!target.CompareTag("Chair")) continue;
            if (target.TryGetComponent(out Chair seat) && seat.isChairOccupied) return false;
            chair = target;
            return true;
        }
        return false;
    }
}
