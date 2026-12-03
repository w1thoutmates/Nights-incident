using UnityEngine;

public sealed class BarPropImpact : MonoBehaviour
{
    private Usable vessel;
    private bool armed;

    internal void Arm(Usable item)
    {
        vessel = item;
        armed = true;
    }

    internal void Disarm() => armed = false;

    private void OnCollisionEnter(Collision collision)
    {
        if (!armed || collision.contactCount == 0) return;
        ContactPoint contact = collision.GetContact(0);
        float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
        if (speed < .65f) return;
        armed = false;

        BarSoundscape audio = BarSoundscape.For(this);
        if (audio) audio.PlayProp(vessel, contact.point, false, Mathf.InverseLerp(.4f, 4f, speed));
    }
}
