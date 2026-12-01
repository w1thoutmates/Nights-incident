using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ShiftManager : MonoBehaviour
{
    [Serializable]
    private sealed class Day
    {
        public ShiftPreset preset;
        public List<StoryCue> events = new List<StoryCue>();
    }

    private enum StoryTrigger { BeforeService, AfterGuestsServed, AfterGuestsLeave }

    [Serializable]
    private sealed class StoryCue
    {
        public StoryTrigger trigger;
        [Min(1), Tooltip("Используется в режиме After Guests Served.")] public int servedGuests = 1;
        public ShiftStoryEvent story;
    }

    [SerializeField] private CustomerSpawner spawner;
    [SerializeField] private List<Day> days = new List<Day>();
    [Tooltip("Временная клавиша. None отключает её, если закрытие вызывается через TryCloseShift().")]
    [SerializeField] private KeyCode closeShiftKey = KeyCode.Return;

    public int DayNumber { get; private set; }
    public bool CanCloseShift { get; private set; }
    public bool IsCampaignComplete { get; private set; }

    private ObjectiveManager Objectives => GameManager.Instance ? GameManager.Instance.objectiveManager : null;

    private void Awake()
    {
        if (spawner) spawner.UseShiftSchedule();
    }

    private IEnumerator Start()
    {
        string error = GetConfigurationError();
        if (error != null)
        {
            Debug.LogError(error, this);
            yield break;
        }

        Economy.Money = 0;
        for (int i = 0; i < days.Count; i++)
        {
            Day day = days[i];
            DayNumber = i + 1;
            spawner.PrepareShift(day.preset);

            yield return PlayEvents(day, StoryTrigger.BeforeService);

            var serviceEvents = day.events
                .Where(cue => cue.trigger == StoryTrigger.AfterGuestsServed)
                .OrderBy(cue => cue.servedGuests);

            foreach (StoryCue cue in serviceEvents)
            {
                spawner.AllowServiceUntil(cue.servedGuests);
                yield return new WaitUntil(() => spawner.PlannedServedCount >= cue.servedGuests && !spawner.DialogueInProgress);
                yield return PlayEvent(cue);
            }

            spawner.AllowServiceUntil(spawner.PlannedGuestCount);
            yield return new WaitUntil(() => spawner.PlannedShiftDrained && !spawner.DialogueInProgress);
            yield return PlayEvents(day, StoryTrigger.AfterGuestsLeave);
            ShowCloseObjective();
            CanCloseShift = true;
            yield return new WaitWhile(() => CanCloseShift);
            if (Objectives) Objectives.ResetAll();
        }

        IsCampaignComplete = true;
        if (Objectives) Objectives.SetBigRedText("Все смены завершены");
    }

    private void Update()
    {
        if (CanCloseShift && closeShiftKey != KeyCode.None && Input.GetKeyDown(closeShiftKey))
            TryCloseShift();
    }

    // Call this from the door-closing interaction once the doors have been closed.
    public bool TryCloseShift()
    {
        if (!CanCloseShift) return false;
        CanCloseShift = false;
        return true;
    }

    private IEnumerator PlayEvents(Day day, StoryTrigger trigger)
    {
        foreach (StoryCue cue in day.events)
            if (cue.trigger == trigger)
                yield return PlayEvent(cue);
    }

    private IEnumerator PlayEvent(StoryCue cue)
    {
        var context = new ShiftStoryContext(DayNumber, spawner.PlannedServedCount, spawner.PlannedGuestCount, GameManager.Instance);
        yield return cue.story.Play(context);
    }

    private void ShowCloseObjective()
    {
        if (!Objectives) return;
        Objectives.ResetAll();
        Objectives.SetBigRedText("Закрыть смену");
        if (closeShiftKey != KeyCode.None)
        {
            string key = closeShiftKey == KeyCode.Return ? "Enter" : closeShiftKey.ToString();
            Objectives.SetSmallYellowText(0, $"Press the {key}");
        }
    }

    private string GetConfigurationError()
    {
        if (!spawner || !spawner.isActiveAndEnabled) return "Назначь активный CustomerSpawner в ShiftManager.";
        if (days.Count == 0) return "Добавь хотя бы один день в ShiftManager.";
        bool needsVisitorRoutes = false;
        for (int i = 0; i < days.Count; i++)
        {
            Day day = days[i];
            if (day == null || !day.preset) return $"Смена {i + 1}: назначь пресет.";
            string error = day.preset.GetConfigurationError();
            if (error != null) return $"Смена {i + 1}: {error}";

            needsVisitorRoutes |= day.preset.visits.Count > 0;
            foreach (StoryCue cue in day.events)
            {
                if (cue == null || !cue.story) return $"Смена {i + 1}: назначь компонент сюжетного события.";
                if (cue.trigger == StoryTrigger.AfterGuestsServed &&
                    (cue.servedGuests < 1 || cue.servedGuests > day.preset.visits.Count))
                    return $"Смена {i + 1}: число обслуженных гостей в событии выходит за пределы списка визитов.";
            }
        }
        if (needsVisitorRoutes && !spawner.HasVisitorRoutes)
            return "Для смен с гостями проверь маршруты входа и выхода и места у стойки в CustomerSpawner.";
        return null;
    }
}
