using UnityEngine;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    [Header("Manager References")]
    [SerializeField]
    public AudioManager audioManager;
    public ObjectiveManager objectiveManager;
    public DialogueManager dialogueManager;
    
    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
            return;
        }
        
        // DontDestroyOnLoad(gameObject);
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [Header("Testing")]
    [SerializeField, Min(1f)] private float fastForwardMultiplier = 3f;

    private float? _timeScaleBeforeFastForward;

    private void Update()
    {
        if (Instance != this || !Input.GetKeyDown(KeyCode.F2))
            return;

        if (_timeScaleBeforeFastForward.HasValue)
        {
            StopFastForward();
            return;
        }

        _timeScaleBeforeFastForward = Time.timeScale;
        Time.timeScale *= fastForwardMultiplier;
    }

    private void OnDisable()
    {
        StopFastForward();
    }

    private void StopFastForward()
    {
        if (!_timeScaleBeforeFastForward.HasValue)
            return;

        Time.timeScale = _timeScaleBeforeFastForward.Value;
        _timeScaleBeforeFastForward = null;
    }
#endif
}
