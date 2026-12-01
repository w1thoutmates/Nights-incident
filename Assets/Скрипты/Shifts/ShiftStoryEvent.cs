using System.Collections;
using UnityEngine;

public abstract class ShiftStoryEvent : MonoBehaviour
{
    // The shift waits for this coroutine, including any nested coroutine it yields.
    public abstract IEnumerator Play(ShiftStoryContext context);
}

public readonly struct ShiftStoryContext
{
    public int DayNumber { get; }
    public int ServedGuests { get; }
    public int TotalGuests { get; }
    public GameManager Game { get; }

    internal ShiftStoryContext(int dayNumber, int servedGuests, int totalGuests, GameManager game)
    {
        DayNumber = dayNumber;
        ServedGuests = servedGuests;
        TotalGuests = totalGuests;
        Game = game;
    }
}
