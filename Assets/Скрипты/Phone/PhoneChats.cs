using System;
using System.Collections.Generic;

internal sealed class PhoneChats
{
    internal sealed class ReplyGroup
    {
        internal readonly List<PhoneReply> Options;
        internal readonly bool AllowMultiple;

        internal ReplyGroup(PhoneMessageCue cue)
        {
            Options = new List<PhoneReply>(Array.FindAll(cue.replies, reply => reply != null));
            AllowMultiple = cue.allowMultipleReplies;
        }
    }

    internal sealed class Thread
    {
        internal readonly List<(string Text, bool Outgoing)> Messages = new();
        internal readonly List<ReplyGroup> ReplyGroups = new();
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
        if (cue.replacePreviousReplies)
        {
            FinishPendingReplies(cue.contact);
            thread.ReplyGroups.Clear();
        }
        if (cue.replies != null && Array.Exists(cue.replies, reply => reply != null))
            thread.ReplyGroups.Add(new ReplyGroup(cue));
        AddIncoming(cue.contact, thread, cue.text);
        Changed?.Invoke();
    }

    internal void Reply(PhoneContact contact, PhoneReply reply, float typingSeconds)
    {
        Thread thread = Get(contact);
        ReplyGroup group = thread.ReplyGroups.Find(candidate => candidate.Options.Contains(reply));
        if (group == null) return;
        group.Options.Remove(reply);
        if (!group.AllowMultiple || reply.endsReplyGroup || group.Options.Count == 0)
            thread.ReplyGroups.Remove(group);
        thread.Messages.Add((reply.text, true));
        if (!string.IsNullOrWhiteSpace(reply.additionalText))
            thread.Messages.Add((reply.additionalText, true));
        if (!string.IsNullOrWhiteSpace(reply.response) || !string.IsNullOrWhiteSpace(reply.followUpResponse))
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
            DeliverReply(pending.Contact, pending.Reply);
        }
    }

    private void FinishPendingReplies(PhoneContact contact)
    {
        // Keep answers already in flight before a newer part of this conversation.
        for (int remaining = _pending.Count; remaining > 0; remaining--)
        {
            var pending = _pending.Dequeue();
            if (pending.Contact == contact) DeliverReply(pending.Contact, pending.Reply);
            else _pending.Enqueue(pending);
        }
    }

    private void DeliverReply(PhoneContact contact, PhoneReply reply)
    {
        Thread thread = Get(contact);
        thread.PendingReplies--;
        if (!string.IsNullOrWhiteSpace(reply.response)) AddIncoming(contact, thread, reply.response);
        if (!string.IsNullOrWhiteSpace(reply.followUpResponse)) AddIncoming(contact, thread, reply.followUpResponse);
        Changed?.Invoke();
        RunStoryAction(reply);
    }

    private void AddIncoming(PhoneContact contact, Thread thread, string text)
    {
        thread.Messages.Add((text, false));
        thread.Unread++;
        Received?.Invoke(contact, text);
    }

    private void RunStoryAction(PhoneReply reply)
    {
        if (!string.IsNullOrWhiteSpace(reply.storyAction)) ActionRequested?.Invoke(reply.storyAction);
    }
}
