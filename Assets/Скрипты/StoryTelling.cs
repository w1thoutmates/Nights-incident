using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class StoryTelling : MonoBehaviour
{
    [SerializeField]
    GameObject[] textGos;

    [SerializeField] private TMP_Text continuePrompt;
    [SerializeField, Min(0.001f)] private float secondsPerCharacter = 0.025f;
    [SerializeField, Min(0f)] private float pauseBetweenLines = 0.75f;

    private void Start()
    {
        StartCoroutine(TellStoryCoroutine());
    }

    private IEnumerator TellStoryCoroutine()
    {
        continuePrompt.enabled = false;
        yield return new WaitForSecondsRealtime(1f);

        for (int i = 0; i < textGos.Length; i++)
        {
            if (i > 0 && pauseBetweenLines > 0f)
            {
                yield return new WaitForSecondsRealtime(pauseBetweenLines);
            }

            yield return TypeLine(textGos[i].GetComponent<TMP_Text>());
        }

        continuePrompt.enabled = true;

        do
        {
            yield return null;
        }
        while (!Input.anyKeyDown);

        SceneManager.LoadScene("BarScene");
    }

    private IEnumerator TypeLine(TMP_Text line)
    {
        line.maxVisibleCharacters = 0;
        line.gameObject.SetActive(true);
        line.ForceMeshUpdate();

        int characterCount = line.textInfo.characterCount;
        float characterDelay = Mathf.Max(0.001f, secondsPerCharacter);
        float startTime = Time.unscaledTime;

        while (line.maxVisibleCharacters < characterCount)
        {
            yield return null;

            int visibleCharacters = Mathf.FloorToInt((Time.unscaledTime - startTime) / characterDelay);
            line.maxVisibleCharacters = Mathf.Min(characterCount, visibleCharacters);
        }
    }
}
