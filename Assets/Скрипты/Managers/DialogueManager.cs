using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using StarterAssets;
using TMPro;
using UnityEngine;

public enum Speaker
{
    Player,
    Friend,
    Unknown
}

[Serializable]
public class DialogueData
{
    [Tooltip("Уникальный ID реплики внутри этого диалога, если на неё ведёт переход.")]
    public int DialogueID;
    public Speaker Speaker;
    [Tooltip("Имя для этой реплики. Пустое поле использует имя роли из DialogueManager.")]
    public string SpeakerName;
    [Tooltip("Показывать эту реплику без имени говорящего.")]
    public bool HideSpeaker;
    [TextArea(2, 5)]
    public string Text;
    public Color TextColor = Color.white;
    [Tooltip("Переход, если у реплики нет доступных ответов.")]
    public DialogueTransition Next;
    public DialogueChoice[] Choices;
}

[Serializable]
public struct DialogueTransition
{
    public enum Destination { NextLine, DialogueId, EndDialogue }

    public Destination Mode;
    [Tooltip("ID целевой реплики. Используется в режиме Dialogue Id.")]
    public int TargetId;
}

[Serializable]
public sealed class DialogueFlagValue
{
    [Tooltip("Одинаковые имена обозначают один флаг во всех диалогах кампании. Учитывается регистр.")]
    public string Flag;
    public bool Value = true;
}

[Serializable]
public sealed class DialogueChoice
{
    [TextArea(1, 3)] public string Text;
    [Tooltip("Ответ показывается, когда совпадают все значения. Новый флаг имеет значение false.")]
    public DialogueFlagValue[] Conditions;
    [Tooltip("Эти значения устанавливаются после выбора ответа.")]
    public DialogueFlagValue[] Effects;
    public DialogueTransition Next;
}

internal static class SpeakerNameMarkup
{
    private static readonly Regex MarkTags = new Regex(@"</?mark(?:=[^<>]*)?>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string PlainText(string name) =>
        string.IsNullOrEmpty(name) ? string.Empty : MarkTags.Replace(name, string.Empty);
}

public class DialogueManager : MonoBehaviour
{
    public TextMeshProUGUI subText;
    public AudioClip typingSFX;
    public bool isDialogueActive;
    [SerializeField, Tooltip("Общий блок диалога в иерархии Canvas. Rect Transform задаёт положение блока.")]
    private RectTransform panelRoot;
    [SerializeField, Min(100f), Tooltip("Максимальная ширина блока имени, реплики и ответов.")]
    private float panelWidth = 1200f;

    [Header("Говорящий")]
    [SerializeField, Tooltip("Отдельное поле имени для обычных диалогов и звонков. Пустое поле оставляет имя перед текстом реплики.")]
    private TextMeshProUGUI speakerText;
    [SerializeField] private string playerName = "Игрок";
    [SerializeField] private string friendName = "Друг";
    [SerializeField] private string unknownName = "Гость";

    [Header("Варианты ответа")]
    [SerializeField, Tooltip("Контейнер ответов. Размещается автоматически внутри блока диалога.")]
    private RectTransform choicesArea;
    [SerializeField, Min(1f)] private float choiceFontSize = 28f;

    private const float DefaultLetterDelay = 0.025f;
    private const string SubtitleMark = "<mark=#000000>";
    private readonly HashSet<string> _enabledFlags = new HashSet<string>(StringComparer.Ordinal);
    private readonly List<DialogueChoice> _availableChoices = new List<DialogueChoice>();
    private Coroutine _activeDialogueRoutine;
    private DialoguePanel _panel;
    private DialogueChoiceView _choiceView;
    private AudioManager _typingAudio;
    private bool _choosingResponse;
    private CursorLockMode _previousCursorMode;
    private bool _previousCursorVisible;
    private StarterAssetsInputs _playerInput;
    private bool _previousCursorInputLock;
    private string _phoneSpeakerName;
    private string _phoneLine;
    private float _phoneElapsed;
    private float _phoneRevealTime;
    private bool _phoneLineShown;
    private float _playerAsideRemaining;
    private float _playerAsideTypingElapsed;

    internal static bool PlayerIsChoosing => GameManager.Instance &&
        GameManager.Instance.dialogueManager && GameManager.Instance.dialogueManager._choosingResponse;

    internal bool HasSeparateSpeakerText => speakerText && speakerText != subText;

    public bool GetFlag(string flag) => !string.IsNullOrWhiteSpace(flag) && _enabledFlags.Contains(flag.Trim());

    public void SetFlag(string flag, bool value)
    {
        if (string.IsNullOrWhiteSpace(flag)) return;
        if (value) _enabledFlags.Add(flag.Trim());
        else _enabledFlags.Remove(flag.Trim());
    }

    public void StartDialogue(DialogueData[] dialogues, float letterDelay = DefaultLetterDelay, Action onComplete = null,
        float holdSeconds = -1f)
    {
        StopDialogue();
        if (!isActiveAndEnabled || !subText || dialogues == null || !Array.Exists(dialogues, HasText))
        {
            onComplete?.Invoke();
            return;
        }
        _activeDialogueRoutine = StartCoroutine(PlayDialogue(dialogues, letterDelay, onComplete, holdSeconds));
    }

    public IEnumerator TypeDialogueRoutine(DialogueData[] dialogues, float letterDelay = DefaultLetterDelay,
        float holdSeconds = -1f)
    {
        StartDialogue(dialogues, letterDelay, holdSeconds: holdSeconds);
        Coroutine run = _activeDialogueRoutine;
        while (run != null && _activeDialogueRoutine == run)
            yield return null;
    }

    private IEnumerator PlayDialogue(DialogueData[] dialogues, float letterDelay, Action onComplete, float holdSeconds)
    {
        StopTypingAudio();
        isDialogueActive = true;
        subText.text = string.Empty;
        SetSpeakerText(null);

        int index = 0;
        while (index < dialogues.Length)
        {
            DialogueData data = dialogues[index];
            if (!HasText(data))
            {
                index++;
                continue;
            }

            yield return TypeLine(data, letterDelay);
            yield return null;
            CollectAvailableChoices(data.Choices);
            int choiceIndex = -1;
            if (_availableChoices.Count > 0 && OpenChoices())
            {
                while (_choiceView.IsVisible && _choiceView.ChosenIndex < 0)
                {
                    _choiceView.ReadKeyboard();
                    if (_choiceView.ChosenIndex < 0) yield return null;
                }

                choiceIndex = _choiceView.ChosenIndex;
                if (choiceIndex >= 0) yield return null;
                CloseChoices();
            }

            if (choiceIndex < 0)
            {
                if (holdSeconds >= 0f) yield return new WaitForSecondsRealtime(holdSeconds);
                else while (!AdvancePressed()) yield return null;
                index = GetNextLine(dialogues, index, data.Next);
            }
            else
            {
                DialogueChoice choice = _availableChoices[choiceIndex];
                index = GetNextLine(dialogues, index, choice.Next);
                if (index >= 0) ApplyEffects(choice.Effects);
            }
            if (index < 0) break;
        }

        ClearDialogue();
        onComplete?.Invoke();
    }

    private IEnumerator TypeLine(DialogueData data, float letterDelay)
    {
        int total = BeginDialogueLine(data);
        int firstVisible = subText.maxVisibleCharacters;
        StartTypingAudio();

        yield return null;
        float elapsed = 0f;
        while (letterDelay > 0f && subText.maxVisibleCharacters < total)
        {
            if (AdvancePressed()) break;
            elapsed += Time.unscaledDeltaTime;
            subText.maxVisibleCharacters = Mathf.Min(total, firstVisible + Mathf.FloorToInt(elapsed / letterDelay));
            yield return null;
        }

        subText.maxVisibleCharacters = total;
        StopTypingAudio();
    }

    private void CollectAvailableChoices(DialogueChoice[] choices)
    {
        _availableChoices.Clear();
        if (choices == null) return;
        foreach (DialogueChoice choice in choices)
            if (choice != null && !string.IsNullOrWhiteSpace(choice.Text) && ConditionsMatch(choice.Conditions))
                _availableChoices.Add(choice);
    }

    private bool ConditionsMatch(DialogueFlagValue[] conditions)
    {
        if (conditions == null) return true;
        foreach (DialogueFlagValue condition in conditions)
            if (condition == null || string.IsNullOrWhiteSpace(condition.Flag) || GetFlag(condition.Flag) != condition.Value)
                return false;
        return true;
    }

    private void ApplyEffects(DialogueFlagValue[] effects)
    {
        if (effects == null) return;
        foreach (DialogueFlagValue effect in effects)
            if (effect != null) SetFlag(effect.Flag, effect.Value);
    }

    private int GetNextLine(DialogueData[] dialogues, int index, DialogueTransition transition)
    {
        if (transition.Mode == DialogueTransition.Destination.NextLine) return index + 1;
        if (transition.Mode == DialogueTransition.Destination.EndDialogue) return dialogues.Length;

        int target = Array.FindIndex(dialogues, line => HasText(line) && line.DialogueID == transition.TargetId);
        if (target >= 0 && Array.FindIndex(dialogues, target + 1,
                line => HasText(line) && line.DialogueID == transition.TargetId) < 0)
            return target;

        Debug.LogError($"Диалог: переход из реплики {dialogues[index].DialogueID} требует ровно одну реплику с ID {transition.TargetId} и непустым текстом.", this);
        return -1;
    }

    private bool OpenChoices()
    {
        RefreshPanel();
        _choiceView ??= new DialogueChoiceView();
        if (_panel == null || !_choiceView.Show(subText, _panel.Choices, choiceFontSize, _availableChoices))
        {
            Debug.LogError("Диалог: для вариантов ответа нужен активный Canvas.", this);
            return false;
        }
        RefreshPanel();

        _choosingResponse = true;
        _previousCursorMode = Cursor.lockState;
        _previousCursorVisible = Cursor.visible;
        FirstPersonController player = FindFirstObjectByType<FirstPersonController>();
        _playerInput = player ? player.GetComponent<StarterAssetsInputs>() : null;
        if (_playerInput)
        {
            _previousCursorInputLock = _playerInput.cursorLocked;
            _playerInput.cursorLocked = false;
        }
        ReleaseCursor();
        return true;
    }

    private void CloseChoices()
    {
        if (!_choosingResponse) return;
        _choiceView.Hide();
        _panel?.Reflow(panelWidth, _choiceView);
        _choosingResponse = false;
        if (_playerInput)
        {
            _playerInput.cursorLocked = _previousCursorInputLock;
            _playerInput.look = Vector2.zero;
        }
        _playerInput = null;
        Cursor.lockState = _previousCursorMode;
        Cursor.visible = _previousCursorVisible;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused && _choosingResponse) ReleaseCursor();
    }

    private static void ReleaseCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void StopDialogue()
    {
        if (_activeDialogueRoutine != null)
            StopCoroutine(_activeDialogueRoutine);
        ClearDialogue();
    }

    private void OnDisable() => StopDialogue();

    private void StartTypingAudio()
    {
        if (_typingAudio || !typingSFX) return;
        AudioManager audio = GameManager.Instance ? GameManager.Instance.audioManager : null;
        if (!audio || !audio.dialogueSource) return;
        _typingAudio = audio;
        _typingAudio.StartDialogueLoop(typingSFX);
    }

    private void StopTypingAudio()
    {
        if (_typingAudio) _typingAudio.StopDialogueLoop();
        _typingAudio = null;
    }

    private void ClearDialogue()
    {
        StopTypingAudio();
        CloseChoices();
        _availableChoices.Clear();
        _playerAsideRemaining = 0f;
        if (subText) subText.text = string.Empty;
        SetSpeakerText(null);
        isDialogueActive = false;
        _activeDialogueRoutine = null;
        _phoneLineShown = false;
        if (isActiveAndEnabled) ShowPhoneSubtitle();
        else _panel?.Reflow(panelWidth, _choiceView);
    }

    internal bool TryShowPlayerAside(string text, float duration)
    {
        if (!isActiveAndEnabled || !subText || isDialogueActive ||
            !string.IsNullOrEmpty(_phoneLine) || !string.IsNullOrEmpty(subText.text))
            return false;

        SetSpeakerText(null);
        int characters = BeginSubtitle(subText, text, Color.white);
        _playerAsideTypingElapsed = 0f;
        _playerAsideRemaining = duration;
        if (characters > 0) StartTypingAudio();
        return true;
    }

    internal void ClearPlayerAside()
    {
        if (_playerAsideRemaining <= 0f) return;
        _playerAsideRemaining = 0f;
        StopTypingAudio();
        if (subText) subText.text = string.Empty;
        SetSpeakerText(null);
        RefreshPanel();
    }

    internal void SetPhoneSubtitle(string speaker, string text, float duration)
    {
        ClearPlayerAside();
        if (!isDialogueActive) StopTypingAudio();
        _phoneSpeakerName = speaker;
        _phoneLine = text;
        _phoneElapsed = 0;
        _phoneRevealTime = duration * 0.65f;
        _phoneLineShown = false;
        ShowPhoneSubtitle();
    }

    private void Update()
    {
        if (_playerAsideRemaining > 0f) UpdatePlayerAside();
        if (string.IsNullOrEmpty(_phoneLine)) return;
        _phoneElapsed += Time.deltaTime;
        if (!isDialogueActive) ShowPhoneSubtitle();
    }

    private void UpdatePlayerAside()
    {
        if (!subText)
        {
            ClearPlayerAside();
            return;
        }

        int total = subText.textInfo.characterCount;
        if (subText.maxVisibleCharacters < total)
        {
            _playerAsideTypingElapsed += Time.deltaTime;
            subText.maxVisibleCharacters = Mathf.Min(total, Mathf.FloorToInt(_playerAsideTypingElapsed / DefaultLetterDelay));
            if (subText.maxVisibleCharacters == total) StopTypingAudio();
            return;
        }

        if (_playerAsideRemaining <= Time.deltaTime) ClearPlayerAside();
        else _playerAsideRemaining -= Time.deltaTime;
    }

    private void LateUpdate()
    {
        if (_panel?.NeedsResize == true) RefreshPanel();
    }

    private void RefreshPanel()
    {
        if (_panel == null && subText)
        {
            Canvas canvas = subText.GetComponentInParent<Canvas>();
            if (!canvas) return;
            Canvas.ForceUpdateCanvases();
            _panel = new DialoguePanel(canvas, subText, HasSeparateSpeakerText ? speakerText : null, choicesArea, panelRoot);
        }
        _panel?.Reflow(panelWidth, _choiceView);
    }

    private void ShowPhoneSubtitle()
    {
        if (isDialogueActive || !isActiveAndEnabled || !subText) return;
        if (!_phoneLineShown)
        {
            SetSpeakerText(_phoneSpeakerName);
            if (string.IsNullOrEmpty(_phoneLine))
            {
                subText.text = string.Empty;
                if (_panel != null || !string.IsNullOrWhiteSpace(_phoneSpeakerName)) RefreshPanel();
                return;
            }
            int characters = BeginSubtitle(subText, _phoneLine, Color.white);
            _phoneRevealTime = Mathf.Min(_phoneRevealTime, characters * DefaultLetterDelay);
            _phoneLineShown = true;
        }
        int total = subText.textInfo.characterCount;
        float reveal = _phoneRevealTime > 0 ? Mathf.Clamp01(_phoneElapsed / _phoneRevealTime) : 1;
        subText.maxVisibleCharacters = Mathf.FloorToInt(total * reveal);
        if (subText.maxVisibleCharacters < total) StartTypingAudio();
        else StopTypingAudio();
    }

    private int BeginSubtitle(TextMeshProUGUI target, string text, Color color)
    {
        target.text = $"{SubtitleMark}{text}</mark>";
        target.color = color;
        target.maxVisibleCharacters = 0;
        RefreshPanel();
        target.ForceMeshUpdate();
        return target.textInfo.characterCount;
    }

    private int BeginDialogueLine(DialogueData data)
    {
        string speaker = GetSpeakerName(data);
        if (HasSeparateSpeakerText)
        {
            SetSpeakerText(speaker);
            return BeginSubtitle(subText, data.Text, data.TextColor);
        }

        if (string.IsNullOrWhiteSpace(speaker)) return BeginSubtitle(subText, data.Text, data.TextColor);
        string prefix = $"{speaker}: ";
        int count = BeginSubtitle(subText, prefix + data.Text, data.TextColor);
        int visible = 0;
        while (visible < count && subText.textInfo.characterInfo[visible].index < SubtitleMark.Length + prefix.Length)
            visible++;
        subText.maxVisibleCharacters = visible;
        return count;
    }

    private void SetSpeakerText(string speaker)
    {
        if (!HasSeparateSpeakerText) return;
        string name = SpeakerNameMarkup.PlainText(speaker);
        speakerText.richText = true;
        speakerText.geometrySortingOrder = VertexSortingOrder.Reverse;
        speakerText.text = string.IsNullOrWhiteSpace(name) ? string.Empty : $"{SubtitleMark}{name}</mark>";
        speakerText.maxVisibleCharacters = int.MaxValue;
    }

    private string GetSpeakerName(DialogueData data)
    {
        if (data.HideSpeaker) return string.Empty;
        if (!string.IsNullOrWhiteSpace(data.SpeakerName)) return data.SpeakerName.Trim();
        return data.Speaker switch
        {
            Speaker.Player => playerName,
            Speaker.Friend => friendName,
            _ => unknownName
        };
    }

    private static bool HasText(DialogueData data) => data != null && !string.IsNullOrWhiteSpace(data.Text);

    private static bool AdvancePressed() => Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space);
}
