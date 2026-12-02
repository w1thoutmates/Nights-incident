using UnityEngine;

public class Bottle : Usable
{
    public IngredientData ingredient;
    public float pourRate = 30f;

    [Tooltip("Поворот модели вокруг вертикальной оси в руках, чтобы этикетка смотрела на игрока.")]
    [Range(-180f, 180f)]
    public float heldLabelYaw = 180f;

    [SerializeField] private Transform home;
    public Transform Home => home;

    public bool IsDocked => home && transform.parent == home;

    private Rigidbody _deliveryBody;
    private RigidbodyConstraints _deliveryConstraints;

    internal void WaitAtDeliveryPoint()
    {
        if (!TryGetComponent(out _deliveryBody)) return;
        _deliveryBody.position = transform.position;
        _deliveryConstraints = _deliveryBody.constraints;
        _deliveryBody.constraints = RigidbodyConstraints.FreezeAll;
    }

    internal void ReleaseFromDeliveryPoint()
    {
        if (!_deliveryBody) return;
        _deliveryBody.constraints = _deliveryConstraints;
        _deliveryBody = null;
    }

    internal void AssignHome(Transform restPose) => home = restPose;

    public void ReturnHome()
    {
        if (!home) return;
        transform.SetParent(home, true);
        transform.SetPositionAndRotation(home.position, home.rotation);
        if (!TryGetComponent(out Rigidbody body)) return;

        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        body.isKinematic = true;
        body.useGravity = false;
        body.position = home.position;
        body.rotation = home.rotation;
    }

    private void Awake()
    {
        CachePourSpoutFromRenderers(0.12f);
        if (home) ReturnHome();
    }

    public override float VisualPourRate => pourRate;
    public override float VisualPourViscosity => ingredient != null ? ingredient.pourViscosity : 0.25f;

    public override Color GetLiquidColor()
    {
        return ingredient != null ? ingredient.liquidColor : Color.white;
    }

    public override bool HasLiquidForPour()
    {
        return ingredient != null;
    }

    public override void PourTo(Container target, float dt)
    {
        if (!target || !HasLiquidForPour()) return;
        target.Add(ingredient, pourRate * dt);
    }
}
