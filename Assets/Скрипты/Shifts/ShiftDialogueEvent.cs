using System.Collections;
using UnityEngine;

public sealed class ShiftDialogueEvent : ShiftStoryEvent
{
    [SerializeField] private DialogueData[] lines;
    [SerializeField, Min(0f)] private float letterDelay = 0.025f;
    [SerializeField, Min(-1f)] private float holdSeconds = -1f;

    public override IEnumerator Play(ShiftStoryContext context)
    {
        DialogueManager dialogue = context.Game ? context.Game.dialogueManager : null;
        if (!dialogue || !dialogue.isActiveAndEnabled || !dialogue.subText)
        {
            Debug.LogError($"Смена {context.DayNumber}: для сюжетного диалога нужна ссылка на DialogueManager и субтитры.", this);
            yield break;
        }

        yield return dialogue.TypeDialogueRoutine(lines, letterDelay, holdSeconds);
    }
}
