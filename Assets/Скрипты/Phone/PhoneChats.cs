using System;
using System.Collections.Generic;

internal sealed class PhoneChats
{
    internal sealed class Thread
    {
        internal readonly List<(string Text, bool Outgoing)> Messages = new();
        internal readonly List<PhoneReply[]> ReplyGroups = new();
        internal int Unread;
    }

    private readonly Dictionary<PhoneContact, Thread> _threads = new();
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

    internal void Reply(PhoneContact contact, PhoneReply reply)
    {
        Thread thread = Get(contact);
        int group = thread.ReplyGroups.FindIndex(replies => Array.IndexOf(replies, reply) >= 0);
        if (group < 0) return;
        thread.ReplyGroups.RemoveAt(group);
        thread.Messages.Add((reply.text, true));
        if (!string.IsNullOrWhiteSpace(reply.response))
            Receive(new PhoneMessageCue { contact = contact, text = reply.response });
        else
            Changed?.Invoke();
        if (!string.IsNullOrWhiteSpace(reply.storyAction)) ActionRequested?.Invoke(reply.storyAction);
    }
}
