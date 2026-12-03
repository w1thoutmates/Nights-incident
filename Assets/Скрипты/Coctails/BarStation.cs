using UnityEngine;

public sealed class BarStation : MonoBehaviour
{
    public Container glassTemplate;
    public BarSeat seat;
    public bool drain;
    public Transform glassPickupPoint;
    public Bottle bottleSlot;
    [SerializeField, Min(.1f)] private float glassWashSeconds = 1.5f;
    [SerializeField] private FaucetWashVisual faucet;

    internal float GlassWashSeconds => Mathf.Max(.1f, glassWashSeconds);

    internal void SetWashWater(bool running)
    {
        if (faucet) faucet.SetRunning(running);
    }

    internal bool TryWashGlass(Container glass)
    {
        if (!drain || !glass || !glass.TryWash()) return false;
        Economy.AddEarnings(Random.Range(1, 3));
        return true;
    }

    public Container TakeGlass()
    {
        Transform pickup = glassPickupPoint ? glassPickupPoint : transform;
        Container glass = Instantiate(glassTemplate, pickup.position, pickup.rotation);
        glass.name = glassTemplate.name;
        return glass;
    }
}
