using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class ShiftWashGlassesEvent : ShiftStoryEvent
{
    public override IEnumerator Play(ShiftStoryContext context)
    {
        ObjectiveManager objectives = context.Game ? context.Game.objectiveManager : null;
        if (!objectives || !HasDirtyGlasses(context.GuestGlasses)) yield break;

        objectives.ResetAll();
        objectives.SetBigRedText("Помыть стаканы");
        objectives.SetSmallYellowText(0, "Собрать стаканы гостей");
        objectives.SetSmallYellowText(1, "Помыть их в раковине");

        yield return new WaitWhile(() => HasDirtyGlasses(context.GuestGlasses));

        objectives.ResetAll();
    }

    private static bool HasDirtyGlasses(IReadOnlyCollection<Container> glasses)
    {
        foreach (Container glass in glasses)
            if (glass && glass.IsDirty) return true;
        return false;
    }
}
