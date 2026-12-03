using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Bar/Phone/Contact")]
public sealed class PhoneContact : ScriptableObject
{
    public string displayName;

    internal string DisplayName => SpeakerNameMarkup.PlainText(displayName);
}

[Serializable]
public sealed class PhoneLine
{
    [TextArea] public string text;
    [Min(0.1f)] public float seconds = 4;
    public AudioClip voice;
}

[Serializable]
public sealed class PhoneCallCue
{
    public enum Trigger { SceneStart, BeforeService, AfterGuestsServed, AfterGuestsLeave, ElapsedTime, PlayerAction }

    [Tooltip("Номер смены. Ноль — любая смена.")]
    [Min(0)] public int day = 1;
    public Trigger trigger;
    [Min(1)] public int servedGuests = 1;
    [Min(0)] public float elapsedSeconds;
    public string action;
    [Tooltip("Повторно запускать событие при каждом действии игрока.")]
    public bool repeat;
    public PhoneContact contact;
    public bool waitForOutcome;
    [Tooltip("Вызов без тайм-аута, отклонения и ручного сброса.")]
    public bool required;
    [Tooltip("Открыть сюжетный ответ на исходящий звонок после пропуска.")]
    public bool allowCallback;
    [Tooltip("Активировать ответ абонента на исходящий звонок вместо входящего вызова.")]
    public bool outgoingOnly;
    public PhoneLine[] lines;
    [Header("Игровые действия после звонка")]
    public string completedAction;
    public string missedAction;
    public string declinedAction;
    public string hungUpAction;
}

[Serializable]
public sealed class PhoneReply
{
    public string text;
    [TextArea] public string additionalText;
    [TextArea] public string response;
    [TextArea] public string followUpResponse;
    [Tooltip("Закрывает остальные вопросы к этому сообщению.")]
    public bool endsReplyGroup;
    public string storyAction;
}

[Serializable]
public sealed class PhoneMessageCue
{
    public enum Trigger { PlayerAction, AfterGuestsServed, AfterGuestsLeave }

    public PhoneContact contact;
    [Min(0), Tooltip("Номер смены. Ноль — любая смена.")]
    public int day;
    public Trigger trigger;
    [Min(1), Tooltip("Используется в режиме After Guests Served.")]
    public int servedGuests = 1;
    [Tooltip("Идентификатор действия, которое присылает сообщение. Пустое поле допускает ручную отправку.")]
    public string action;
    [TextArea] public string text;
    [Tooltip("Каждый вопрос можно задать один раз. Остальные вопросы останутся доступны.")]
    public bool allowMultipleReplies;
    [Tooltip("Закрывает оставшиеся варианты ответа на предыдущие сообщения этого контакта.")]
    public bool replacePreviousReplies;
    public PhoneReply[] replies;
}
