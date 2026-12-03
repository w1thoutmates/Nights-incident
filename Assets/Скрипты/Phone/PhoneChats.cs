using System;
using System.Collections.Generic;

internal sealed class PhoneChats
{
    internal sealed class Thread
    {
        internal readonly List<(string Text, bool Outgoing)> Messages = new();
        internal readonly List<PhoneReply[]> ReplyGroups = new();
        internal int Unread;
        internal int PendingReplies;
    }

    private readonly Dictionary<PhoneContact, Thread> _threads = new();
    private readonly Queue<(PhoneContact Contact, PhoneReply Reply, float DueAt)> _pending = new();
    private float _time;
    internal event Action<PhoneContact, string> Received;
    internal event Action Changed;
    internal event Action<string> ActionRequested;

    internal Thread Get(PhoneContact contact)
    {
        if (!_threads.TryGetValue(contact, out Thread thread))
        {
            thread = new Thread();
            _threads.Add(contact, thread);
        }
        return thread;
    }

    internal void Receive(PhoneMessageCue cue)
    {
        if (cue == null || !cue.contact) return;
        Thread thread = Get(cue.contact);
        thread.Messages.Add((cue.text, false));
        thread.Unread++;
        if (cue.replies != null && Array.Exists(cue.replies, reply => reply != null))
            thread.ReplyGroups.Add(cue.replies);
        Received?.Invoke(cue.contact, cue.text);
        Changed?.Invoke();
    }

    internal void Reply(PhoneContact contact, PhoneReply reply, float typingSeconds)
    {
        Thread thread = Get(contact);
        int group = thread.ReplyGroups.FindIndex(replies => Array.IndexOf(replies, reply) >= 0);
        if (group < 0) return;
        thread.ReplyGroups.RemoveAt(group);
        thread.Messages.Add((reply.text, true));
        if (!string.IsNullOrWhiteSpace(reply.response))
        {
            thread.PendingReplies++;
            _pending.Enqueue((contact, reply, _time + typingSeconds));
            Changed?.Invoke();
            return;
        }

        Changed?.Invoke();
        RunStoryAction(reply);
    }

    internal void Tick(float seconds)
    {
        _time += seconds;
        while (_pending.Count > 0 && _pending.Peek().DueAt <= _time)
        {
            var pending = _pending.Dequeue();
            Get(pending.Contact).PendingReplies--;
            Receive(new PhoneMessageCue { contact = pending.Contact, text = pending.Reply.response });
            RunStoryAction(pending.Reply);
        }
    }

    private void RunStoryAction(PhoneReply reply)
    {
        if (!string.IsNullOrWhiteSpace(reply.storyAction)) ActionRequested?.Invoke(reply.storyAction);
    }
}
