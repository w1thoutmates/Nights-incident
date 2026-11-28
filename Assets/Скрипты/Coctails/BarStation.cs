using UnityEngine;

public sealed class BarStation : MonoBehaviour
{
    public Container glassTemplate;
    public BarSeat seat;
    public bool drain;
    public Transform glassPickupPoint;
    public Bottle bottleSlot;

    public Container TakeGlass()
    {
        Transform pickup = glassPickupPoint ? glassPickupPoint : transform;
        Container glass = Instantiate(glassTemplate, pickup.position, pickup.rotation);
        glass.name = glassTemplate.name;
        return glass;
    }
}
