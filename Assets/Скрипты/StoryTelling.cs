using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

public class StoryTelling : MonoBehaviour
{
    [SerializeField]
    GameObject[] textGos;

    private void Start()
    {
        StartCoroutine(TellStoryCoroutine());
    }

    private IEnumerator TellStoryCoroutine()
    {
        yield return new WaitForSeconds(1f);

        foreach (GameObject go in textGos)
        {
            go.SetActive(true);
            yield return PressAnyKeyCoroutine();
        }
        
        SceneManager.LoadScene("BarScene");
    }

    private IEnumerator PressAnyKeyCoroutine()
    {
        while (!Input.anyKeyDown)
        {
            yield return null;
        }
    }
}
