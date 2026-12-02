using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class PhoneCalls
{
    internal enum Phase { Idle, Incoming, Dialing, Talking }
    internal enum Outcome { Missed, Declined, Unavailable, Completed, HungUp }

    internal readonly struct Entry
    {
        internal readonly PhoneContact Contact;
        internal readonly Outcome Result;
        internal readonly bool Outgoing;

        internal Entry(PhoneContact contact, Outcome result, bool outgoing)
        {
            Contact = contact;
            Result = result;
            Outgoing = outgoing;
        }
    }

    private readonly Dictionary<PhoneContact, PhoneCallCue> _callbacks = new();
    private readonly List<Entry> _history = new();
    private PhoneCallCue _script;
    private float _remaining;
    private int _lineIndex;
    private bool _outgoing;

    internal Phase State { get; private set; }
    internal PhoneContact Contact { get; private set; }
    internal bool Required => _script?.required == true;
    internal PhoneLine Line { get; private set; }
    internal float LineDuration => State == Phase.Talking ? _remaining : 0f;
    internal PhoneCallCue Script => _script;
    internal void MakeAvailable(PhoneCallCue script) => _callbacks[script.contact] = script;
    internal void ClearAvailability() => _callbacks.Clear();
    internal IReadOnlyList<Entry> History => _history;
    internal event Action Changed;
    internal event Action<PhoneCallCue, Outcome> Ended;

    internal bool Ring(PhoneCallCue script, float timeout)
    {
        if (State != Phase.Idle || !script.contact) return false;
        _script = script;
        _outgoing = false;
        Contact = script.contact;
        _remaining = timeout;
        SetPhase(Phase.Incoming);
        return true;
    }

    internal void Dial(PhoneContact contact, float duration)
    {
        if (State != Phase.Idle || !contact) return;
        _callbacks.TryGetValue(contact, out _script);
        _outgoing = true;
        Contact = contact;
        _remaining = duration;
        SetPhase(Phase.Dialing);
    }

    internal void Accept()
    {
        if (State == Phase.Incoming) StartConversation();
    }

    internal void Cancel()
    {
        if (Required || State == Phase.Idle) return;
        Finish(State == Phase.Incoming ? Outcome.Declined : Outcome.HungUp);
    }

    internal void Tick(float seconds)
    {
        if (State == Phase.Idle || (State == Phase.Incoming && Required)) return;
        _remaining -= seconds;
        if (_remaining > 0) return;

        switch (State)
        {
            case Phase.Incoming:
                Finish(Outcome.Missed);
                break;
            case Phase.Dialing:
                if (_script == null) Finish(Outcome.Unavailable);
                else StartConversation();
                break;
            case Phase.Talking:
                NextLine();
                break;
        }
    }

    private void StartConversation()
    {
        _callbacks.Remove(Contact);
        _lineIndex = 0;
        State = Phase.Talking;
        NextLine();
    }

    private void NextLine()
    {
        PhoneLine[] lines = _script?.lines;
        while (lines != null && _lineIndex < lines.Length)
        {
            PhoneLine line = lines[_lineIndex++];
            if (line == null) continue;
            Line = line;
            _remaining = Mathf.Max(0.1f, line.seconds, line.voice ? line.voice.length : 0f);
            Changed?.Invoke();
            return;
        }
        Finish(Outcome.Completed);
    }

    private void Finish(Outcome result)
    {
        PhoneCallCue script = _script;
        if (result == Outcome.Missed && script?.allowCallback == true)
            _callbacks[Contact] = script;

        _history.Add(new Entry(Contact, result, _outgoing));
        Contact = null;
        Line = null;
        _script = null;
        SetPhase(Phase.Idle);
        Ended?.Invoke(script, result);
    }

    private void SetPhase(Phase state)
    {
        State = state;
        Changed?.Invoke();
    }
}
