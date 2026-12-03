using System.Collections;
using UnityEngine;

public sealed class ShiftOpeningKnock : ShiftStoryEvent
{
    [SerializeField] private bool playKnock = true;
    [SerializeField] private BarPhone phone;
    [SerializeField] private Transform player;
    [SerializeField] private AudioSource outsideKnock;
    [SerializeField] private AudioSource insideKnock;
    [SerializeField, Min(.5f)] private float investigationDistance = 2.4f;
    [SerializeField, Min(0f)] private float secondKnockDelay = 1.1f;

    public override IEnumerator Play(ShiftStoryContext context)
    {
        if (phone) phone.SignalPlayerAction("second-shift-light");
        if (!playKnock || !player || !outsideKnock || !insideKnock) yield break;

        outsideKnock.Play();

        var objectives = context.Game ? context.Game.objectiveManager : null;
        if (objectives) objectives.SetBigRedText("Проверить стук у мусорного бака");

        float distanceSquared = investigationDistance * investigationDistance;
        yield return new WaitUntil(() => !player || !outsideKnock ||
            (player.position - outsideKnock.transform.position).sqrMagnitude <= distanceSquared);
        if (!player || !outsideKnock) yield break;

        yield return new WaitForSeconds(secondKnockDelay);
        insideKnock.Play();
        if (objectives) objectives.SetBigRedText("Вернуться в зал");

        yield return new WaitUntil(() => !player || !insideKnock ||
            (player.position - insideKnock.transform.position).sqrMagnitude <= distanceSquared);
        if (objectives) objectives.ResetAll();
    }
}
