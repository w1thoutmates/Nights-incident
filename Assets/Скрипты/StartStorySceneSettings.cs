using UnityEngine;
using UnityEngine.SceneManagement;

public class StartStorySceneSettings : MonoBehaviour
{
    [SerializeField] 
    private bool shouldSkipTheStartStoryScene = true;

    private void Awake()
    {
        if (shouldSkipTheStartStoryScene)
        {
            SceneManager.LoadScene("BarScene");
        }
    }
}
