using System;
using System.Collections.Generic;
using GroundingGame.Persistence;
using UnityEngine;

namespace GroundingGame.Flavour
{
    /// <summary>
    /// Model-written lines for things the alien says, never for anything it does. Every line is asked
    /// for ahead of time, cleaned, screened and checked, and replaced by the canned line it stands in
    /// for whenever it is missing, late, unsafe or invalid. With the flavour switch off nothing is
    /// sent and callers keep their original canned path.
    /// </summary>
    public class FlavourService : MonoBehaviour
    {
        public const int RecentMemory = 8;
        public const int FailuresBeforeBreak = 3;

        private class Waiter
        {
            public FlavourTicket ticket;
            public float deadline;
            public Func<string> fallback;
            public Action<FlavourLine> deliver;
        }

        private readonly FlavourStats stats = new FlavourStats();
        private readonly Dictionary<string, FlavourTicket> byKey = new Dictionary<string, FlavourTicket>();
        private readonly List<Waiter> waiters = new List<Waiter>();
        private readonly List<string> recent = new List<string>();
        private readonly List<string> recentSpoken = new List<string>();

        private IFlavourBackend backend;
        private int consecutiveFailures;
        private bool broken;

        public FlavourStats Stats { get { return stats; } }

        public List<string> RecentLines { get { return new List<string>(recentSpoken); } }

        public IFlavourBackend Backend { get { return backend; } }

        /// <summary>Whether a request made now could be answered by the model.</summary>
        public bool Active
        {
            get { return FeatureFlags.Flavour && backend != null && backend.Available && !broken; }
        }

        /// <summary>Stopped after repeated failures; resets at the next shift.</summary>
        public bool Broken { get { return broken; } }

        private void OnEnable()
        {
            FeatureFlags.Changed += OnFlagsChanged;
        }

        private void OnDisable()
        {
            FeatureFlags.Changed -= OnFlagsChanged;
        }

        public void SetBackend(IFlavourBackend source)
        {
            CancelAll();
            backend = source;
            consecutiveFailures = 0;
            broken = false;
        }

        public void ResetForShift()
        {
            CancelAll();
            stats.Reset();
            consecutiveFailures = 0;
            broken = false;
        }

        /// <summary>
        /// Starts writing a line, or returns the one already being written under the same key.
        /// Null when flavour is off or unavailable; the caller then keeps its canned line.
        /// </summary>
        public FlavourTicket Request(FlavourPrompt prompt)
        {
            if (prompt == null)
            {
                return null;
            }

            if (!Active)
            {
                if (FeatureFlags.Flavour)
                {
                    stats.offline++;
                }

                return null;
            }

            FlavourTicket existing;
            if (!string.IsNullOrEmpty(prompt.key) && byKey.TryGetValue(prompt.key, out existing) &&
                (existing.state == FlavourTicketState.Pending || existing.state == FlavourTicketState.Ready))
            {
                return existing;
            }

            var ticket = new FlavourTicket
            {
                prompt = prompt,
                state = FlavourTicketState.Pending,
                requestedAt = Time.realtimeSinceStartup
            };

            if (!string.IsNullOrEmpty(prompt.key))
            {
                byKey[prompt.key] = ticket;
            }

            stats.requested++;
            ticket.token = backend.Send(prompt, reply => OnReply(ticket, reply));
            return ticket;
        }

        /// <summary>
        /// The line to show now: the model's, if it arrived and still passes its check, otherwise the
        /// canned line from <paramref name="fallback"/>. A ticket gives its line only once.
        /// </summary>
        public FlavourLine Take(FlavourTicket ticket, Func<string> fallback)
        {
            if (ticket != null && ticket.state == FlavourTicketState.Ready)
            {
                string problem = ticket.prompt.validate != null ? ticket.prompt.validate(ticket.line) : null;
                if (problem == null && IsRepeat(ticket.line.text))
                {
                    problem = "repeats a recent line";
                }

                if (problem == null)
                {
                    ticket.state = FlavourTicketState.Taken;
                    Forget(ticket);
                    Remember(ticket.line.text);
                    stats.shown++;
                    Verdict(ticket, "shown", ticket.line.text);
                    return ticket.line;
                }

                stats.rejectedInvalid++;
                ticket.state = FlavourTicketState.Failed;
                ticket.failure = problem;
                Forget(ticket);
                Verdict(ticket, "stale: " + problem, null);
            }
            else if (ticket != null && ticket.state == FlavourTicketState.Pending)
            {
                stats.late++;
                Cancel(ticket);
            }

            return CannedLine(fallback);
        }

        /// <summary>
        /// Delivers a line that was already requested: the model's if it is ready within
        /// <paramref name="waitSeconds"/>, the canned one otherwise.
        /// </summary>
        public void Await(FlavourTicket ticket, float waitSeconds, Func<string> fallback, Action<FlavourLine> deliver)
        {
            if (deliver == null)
            {
                return;
            }

            if (ticket == null || ticket.state == FlavourTicketState.Failed || ticket.state == FlavourTicketState.Taken)
            {
                deliver(CannedLine(fallback));
                return;
            }

            if (ticket.state == FlavourTicketState.Ready)
            {
                deliver(Take(ticket, fallback));
                return;
            }

            waiters.Add(new Waiter
            {
                ticket = ticket,
                deadline = Time.realtimeSinceStartup + Mathf.Max(0f, waitSeconds),
                fallback = fallback,
                deliver = deliver
            });
        }

        /// <summary>
        /// Asks for a line and delivers exactly one: the model's if it is ready within
        /// <paramref name="waitSeconds"/>, the canned one otherwise. Synchronous when flavour is off.
        /// </summary>
        public void Generate(FlavourPrompt prompt, float waitSeconds, Func<string> fallback, Action<FlavourLine> deliver)
        {
            FlavourTicket ticket = Request(prompt);
            if (ticket == null || ticket.state != FlavourTicketState.Pending)
            {
                deliver?.Invoke(Take(ticket, fallback));
                return;
            }

            waiters.Add(new Waiter
            {
                ticket = ticket,
                deadline = Time.realtimeSinceStartup + Mathf.Max(0f, waitSeconds),
                fallback = fallback,
                deliver = deliver
            });
        }

        public void Cancel(FlavourTicket ticket)
        {
            if (ticket == null || ticket.state != FlavourTicketState.Pending)
            {
                return;
            }

            ticket.state = FlavourTicketState.Failed;
            ticket.failure = "cancelled";
            Forget(ticket);
            stats.cancelled++;

            if (backend != null)
            {
                backend.Cancel(ticket.token);
            }
        }

        public void CancelAll()
        {
            var pending = new List<FlavourTicket>(byKey.Values);
            foreach (Waiter waiter in waiters)
            {
                pending.Add(waiter.ticket);
            }

            foreach (FlavourTicket ticket in pending)
            {
                Cancel(ticket);
            }

            byKey.Clear();
            ServeWaiters(true);
        }

        /// <summary>Counts one taught-words line check for the stats, whoever wrote the line.</summary>
        public void CountLexiconCheck(bool valid)
        {
            stats.lexiconChecked++;
            if (valid)
            {
                stats.lexiconValid++;
            }
        }

        private void Update()
        {
            if (waiters.Count > 0)
            {
                ServeWaiters(false);
            }
        }

        private void ServeWaiters(bool all)
        {
            float now = Time.realtimeSinceStartup;
            for (int i = 0; i < waiters.Count; i++)
            {
                Waiter waiter = waiters[i];
                if (!all && waiter.ticket.state == FlavourTicketState.Pending && now < waiter.deadline)
                {
                    continue;
                }

                waiters.RemoveAt(i);
                i--;
                waiter.deliver?.Invoke(Take(waiter.ticket, waiter.fallback));
            }
        }

        private void OnReply(FlavourTicket ticket, FlavourReply reply)
        {
            if (ticket.state != FlavourTicketState.Pending)
            {
                return;
            }

            if (reply == null || !reply.ok)
            {
                Fail(ticket, reply);
                ServeWaiters(false);
                return;
            }

            consecutiveFailures = 0;
            stats.latencies.Add(reply.seconds);

            FlavourPrompt prompt = ticket.prompt;
            FlavourLine line = null;
            try
            {
                line = prompt.extract != null
                    ? prompt.extract(reply.content)
                    : new FlavourLine { text = LineReply.Read(reply.content) };
            }
            catch (Exception e)
            {
                Debug.LogWarning("[FlavourService] Could not read a " + prompt.label + " reply: " + e.Message);
            }

            string problem = Judge(prompt, line);
            if (problem != null)
            {
                ticket.state = FlavourTicketState.Failed;
                ticket.failure = problem;
                Forget(ticket);
                Verdict(ticket, "rejected: " + problem, null);
            }
            else
            {
                line.generated = true;
                ticket.line = line;
                ticket.state = FlavourTicketState.Ready;
                stats.generated++;
                Verdict(ticket, "accepted, waiting to be said", line.text);
            }

            ServeWaiters(false);
        }

        private string Judge(FlavourPrompt prompt, FlavourLine line)
        {
            if (line == null)
            {
                stats.rejectedEmpty++;
                return "unreadable";
            }

            if (!prompt.skipSanitize)
            {
                line.text = TextSafety.Sanitize(line.text, prompt.maxChars);
            }

            line.subtitle = string.IsNullOrEmpty(line.subtitle) ? null : TextSafety.Sanitize(line.subtitle, prompt.maxChars);

            if (line.parts != null)
            {
                for (int i = line.parts.Count - 1; i >= 0; i--)
                {
                    line.parts[i] = TextSafety.Sanitize(line.parts[i], prompt.maxChars);
                    if (string.IsNullOrEmpty(line.parts[i]))
                    {
                        line.parts.RemoveAt(i);
                    }
                }
            }

            if (string.IsNullOrEmpty(line.text))
            {
                stats.rejectedEmpty++;
                return "empty";
            }

            bool partsSafe = true;
            if (line.parts != null)
            {
                foreach (string part in line.parts)
                {
                    partsSafe &= TextSafety.IsSafe(part);
                }
            }

            if (!TextSafety.IsSafe(line.text) || (line.subtitle != null && !TextSafety.IsSafe(line.subtitle)) || !partsSafe)
            {
                stats.rejectedUnsafe++;
                return "failed the safety filter";
            }

            string problem = prompt.validate != null ? prompt.validate(line) : null;
            if (prompt.lexiconLine)
            {
                CountLexiconCheck(problem == null);
            }

            if (problem != null)
            {
                stats.rejectedInvalid++;
                return problem;
            }

            if (IsRepeat(line.text))
            {
                stats.rejectedRepeat++;
                return "repeats a recent line";
            }

            return null;
        }

        private void Fail(FlavourTicket ticket, FlavourReply reply)
        {
            ticket.state = FlavourTicketState.Failed;
            Forget(ticket);

            if (reply != null && reply.preempted)
            {
                stats.preempted++;
                ticket.failure = "cut off by an order";
                return;
            }

            if (reply != null && reply.expired)
            {
                stats.late++;
                ticket.failure = "waited too long in the queue";
                return;
            }

            if (reply != null && reply.timedOut)
            {
                stats.timedOut++;
                ticket.failure = "timed out";
            }
            else
            {
                stats.failed++;
                ticket.failure = reply != null ? reply.error : "no reply";
            }

            consecutiveFailures++;
            if (consecutiveFailures >= FailuresBeforeBreak && !broken)
            {
                broken = true;
                stats.breakerTrips++;
                Debug.LogWarning("[FlavourService] " + FailuresBeforeBreak +
                                 " failed lines in a row; using canned lines until the next shift.");
            }
        }

        private FlavourLine CannedLine(Func<string> fallback)
        {
            if (FeatureFlags.Flavour)
            {
                stats.fallbacks++;
            }

            return FlavourLine.Canned(fallback != null ? fallback() : null);
        }

        private bool IsRepeat(string text)
        {
            string folded = TextSafety.Fold(text);
            return recent.Contains(folded);
        }

        private void Remember(string text)
        {
            recent.Add(TextSafety.Fold(text));
            recentSpoken.Add(text);
            if (recent.Count > RecentMemory)
            {
                recent.RemoveAt(0);
                recentSpoken.RemoveAt(0);
            }
        }

        private void Forget(FlavourTicket ticket)
        {
            string key = ticket.prompt.key;
            FlavourTicket stored;
            if (!string.IsNullOrEmpty(key) && byKey.TryGetValue(key, out stored) && stored == ticket)
            {
                byKey.Remove(key);
            }
        }

        private void Verdict(FlavourTicket ticket, string verdict, string finalText)
        {
            if (backend != null && ticket.token != null)
            {
                backend.Verdict(ticket.token, verdict, finalText);
            }
        }

        private void OnFlagsChanged()
        {
            if (!FeatureFlags.Flavour)
            {
                CancelAll();
            }
        }
    }
}
