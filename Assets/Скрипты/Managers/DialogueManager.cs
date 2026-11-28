using System;
using System.Collections;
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
    public int DialogueID;
    public Speaker Speaker;
    [TextArea(2, 5)]
    public string Text;
    public Color TextColor = Color.white;
}

public class DialogueManager : MonoBehaviour
{
    public TextMeshProUGUI subText;
    public AudioClip typingSFX;
    public bool isDialogueActive;

    private Coroutine _activeDialogueRoutine;

    public void StartDialogue(DialogueData[] dialogues, float letterDelay = 0.025f, Action onComplete = null)
    {
        StopDialogue();
        if (!subText || dialogues == null || !Array.Exists(dialogues, HasText))
        {
            onComplete?.Invoke();
            return;
        }
        _activeDialogueRoutine = StartCoroutine(PlayDialogue(dialogues, letterDelay, onComplete));
    }

    public IEnumerator TypeDialogueRoutine(DialogueData[] dialogues, float letterDelay = 0.025f) =>
        PlayDialogue(dialogues, letterDelay, null);

    private IEnumerator PlayDialogue(DialogueData[] dialogues, float letterDelay, Action onComplete)
    {
        if (!subText || dialogues == null) yield break;
        isDialogueActive = true;

        foreach (DialogueData data in dialogues)
        {
            if (!HasText(data)) continue;
            subText.text = $"<mark=#000000>{data.Text}</mark>";
            subText.color = data.TextColor;
            subText.maxVisibleCharacters = 0;
            subText.ForceMeshUpdate();

            int totalCharacters = subText.textInfo.characterCount;
            AudioManager audio = GameManager.Instance ? GameManager.Instance.audioManager : null;
            if (audio && typingSFX) audio.StartDialogueLoop(typingSFX);
            yield return null;
            float elapsed = 0f;
            while (letterDelay > 0f && subText.maxVisibleCharacters < totalCharacters)
            {
                if (AdvancePressed()) break;
                elapsed += Time.unscaledDeltaTime;
                subText.maxVisibleCharacters = Mathf.Min(totalCharacters, Mathf.FloorToInt(elapsed / letterDelay));
                yield return null;
            }

            subText.maxVisibleCharacters = totalCharacters;
            if (audio && typingSFX) audio.StopDialogueLoop();
            yield return null;
            while (!AdvancePressed()) yield return null;
        }

        ClearDialogue();
        onComplete?.Invoke();
    }

    public void StopDialogue()
    {
        if (_activeDialogueRoutine != null)
            StopCoroutine(_activeDialogueRoutine);
        if (isDialogueActive && GameManager.Instance && GameManager.Instance.audioManager)
            GameManager.Instance.audioManager.StopDialogueLoop();
        ClearDialogue();
    }

    private void OnDisable() => StopDialogue();

    private void ClearDialogue()
    {
        if (subText) subText.text = string.Empty;
        isDialogueActive = false;
        _activeDialogueRoutine = null;
    }

    private static bool HasText(DialogueData data) => data != null && !string.IsNullOrWhiteSpace(data.Text);

    private static bool AdvancePressed() => Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space);
}
