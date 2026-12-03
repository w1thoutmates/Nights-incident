using UnityEngine;

public class BarSeat : MonoBehaviour
{
    public Transform anchor;
    [SerializeField] private Transform cashPoint;

    private CashPayment _cashPayment;

    internal bool HasCashPoint => cashPoint;
    internal Vector3 GlassRestPreference => cashPoint
        ? cashPoint.position + cashPoint.right * .24f
        : Position;

    internal bool TryPlacePayment(CashPayment prefab, int amount)
    {
        if (!prefab || !cashPoint)
        {
            Debug.LogError("Assign the cash payment prefab and a cash point on the counter.", this);
            return false;
        }

        if (!_cashPayment || !_cashPayment.isActiveAndEnabled)
            _cashPayment = Instantiate(prefab, cashPoint);
        _cashPayment.AddPayment(amount);
        return true;
    }

    public Customer Occupant { get; set; }

    public bool IsFree
    {
        get { return Occupant == null; }
    }

    public Vector3 Position
    {
        get { return anchor != null ? anchor.position : transform.position; }
    }

    public Quaternion Rotation
    {
        get { return anchor != null ? anchor.rotation : transform.rotation; }
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = IsFree ? Color.green : Color.red;
        Gizmos.DrawWireSphere(Position, 0.25f);
        Gizmos.DrawRay(Position + Vector3.up, Rotation * Vector3.forward * 0.6f);
    }
}
