using System;
using System.Collections.Generic;
using System.Text;
using GroundingGame.World;
using UnityEngine;

namespace GroundingGame.Language
{
    /// <summary>
    /// Optional local language model behind the F2 "type it" mode. It returns the same
    /// <see cref="ActionProposal"/> the selector builds, and the player confirms it in the selector
    /// before anything happens: the model may propose, but Unity still decides what can happen.
    ///
    /// Talks through the shared <see cref="OllamaService"/> on the instruction lane, which always
    /// goes before (and cuts off) any flavour line the alien is having written.
    /// </summary>
    public class OllamaInterpreter : MonoBehaviour, IInstructionInterpreter
    {
        [SerializeField] private float timeoutSeconds = 10f;

        private static readonly string[][] Examples =
        {
            new[] { "pass customer 3 the yellow wib", "{\"is_delivery\":true,\"target\":\"wib\",\"any_target\":false,\"color\":\"yellow\",\"slot\":3}" },
            new[] { "mug", "{\"is_delivery\":true,\"target\":\"mug\",\"any_target\":false,\"color\":\"\",\"slot\":0}" },
            new[] { "give the second customer any item that is red", "{\"is_delivery\":true,\"target\":\"\",\"any_target\":true,\"color\":\"red\",\"slot\":2}" },
            new[] { "bring customer two a small blue one", "{\"is_delivery\":true,\"target\":\"small\",\"any_target\":false,\"color\":\"blue\",\"slot\":2}" },
            new[] { "why is the sky dark?", "{\"is_delivery\":false,\"target\":\"\",\"any_target\":false,\"color\":\"\",\"slot\":0}" }
        };

        private OllamaService service;
        private LlmHandle pending;
        private int requestVersion;
        private int slotCount = 3;
        private string schemaJson;
        private string systemPrompt;
        private bool probed;

        public LlmStatus Status { get { return service != null ? service.Status : LlmStatus.Disabled; } }

        public string Model { get { return service != null ? service.Model : string.Empty; } }

        public bool IsReady { get { return service != null && service.IsReady; } }

        public string Name { get { return "Ollama:" + Model; } }

        public OllamaService Service { get { return service; } }

        public event Action<LlmStatus> StatusChanged;

        public void Configure(OllamaService backend, float timeout, int recipientSlots)
        {
            if (service != null)
            {
                service.StatusChanged -= OnServiceStatus;
            }

            service = backend;
            timeoutSeconds = Mathf.Max(1f, timeout);
            slotCount = Mathf.Max(1, recipientSlots);
            schemaJson = BuildSchema(slotCount);
            systemPrompt = BuildSystemPrompt(slotCount);
            probed = false;

            if (service != null)
            {
                service.StatusChanged += OnServiceStatus;
            }
        }

        private void OnDestroy()
        {
            if (service != null)
            {
                service.StatusChanged -= OnServiceStatus;
            }
        }

        private void OnServiceStatus(LlmStatus status)
        {
            if (status == LlmStatus.Ready && !probed)
            {
                probed = true;
                Probe();
            }

            StatusChanged?.Invoke(status);
        }

        /// <summary>One known order after loading, so a model that cannot do the job is named in the log.</summary>
        private void Probe()
        {
            service.Submit(LlmLane.Background, "parse probe", "/api/chat", BuildChatBody("fetch the lamp"), 10f, result =>
            {
                bool understood = result.ok &&
                                  OllamaReplyParser.ParsePlayerOrder(result.content, "fetch the lamp", slotCount).targetWord == "lamp";
                if (understood)
                {
                    Debug.Log(string.Format("[OllamaInterpreter] {0} parses orders ({1:0.00}s).", Model, result.seconds));
                }
                else if (result.ok)
                {
                    // Still usable: every typed order falls back to the selector, so a weak model is only slow.
                    Debug.LogWarning("[OllamaInterpreter] " + Model + " answered the test order with nothing usable. " +
                                     "Typed orders will mostly fall back to the selector; qwen3:4b is recommended.");
                }
            });
        }

        /// <summary>Checks the server and the model again and loads the model into memory.</summary>
        public void Recheck()
        {
            probed = false;
            if (service != null)
            {
                service.Recheck();
            }
        }

        /// <summary>Called between shifts: re-checks a missing backend, or keeps a loaded model resident.</summary>
        public void KeepWarm()
        {
            if (service != null)
            {
                service.KeepWarm();
            }
        }

        public void Interpret(string text, Action<ActionProposal> onComplete)
        {
            Cancel();

            if (!IsReady)
            {
                onComplete?.Invoke(ActionProposal.Failed(text, InterpretFailure.BackendUnavailable));
                return;
            }

            // A little slack so the instruction controller's own timeout is what the player sees.
            int version = requestVersion;
            pending = service.Submit(LlmLane.Instruction, "parse order", "/api/chat", BuildChatBody(text),
                Mathf.Min(timeoutSeconds, 10f) + 1f, result =>
            {
                if (version != requestVersion) return;
                pending = null;
                if (result.preempted || result.error == "cancelled")
                {
                    return;
                }

                ActionProposal proposal = result.ok
                    ? OllamaReplyParser.ParsePlayerOrder(result.content, text, slotCount)
                    : ActionProposal.Failed(text, result.timedOut
                        ? InterpretFailure.TimedOut
                        : InterpretFailure.BackendUnavailable);
                proposal.source = InputSource.Typed;
                proposal.interpretSeconds = result.seconds;

                Debug.Log(string.Format("[OllamaInterpreter] {0} {1:0.00}s \"{2}\" -> {3}",
                    Model, proposal.interpretSeconds, text, result.ok ? result.content : result.error));

                service.RecordVerdict(result.trace, proposal.IsActionable
                    ? "proposal only: shown in the selector for you to confirm or change"
                    : "unusable: the selector opened with what the templates could read", null);

                if (!result.ok && !result.timedOut && service.IsReady)
                {
                    service.Recheck();
                }

                onComplete?.Invoke(proposal);
            });
        }

        public void Cancel()
        {
            requestVersion++;
            if (pending == null || service == null)
            {
                pending = null;
                return;
            }

            LlmHandle handle = pending;
            pending = null;
            service.Cancel(handle);
        }

        /// <summary>The exact request body sent to /api/chat.</summary>
        public string BuildChatBody(string text)
        {
            var turns = new List<string[]>();
            for (int i = 0; i < Examples.Length; i++)
            {
                turns.Add(new[] { "user", Examples[i][0] });
                turns.Add(new[] { "assistant", Examples[i][1] });
            }

            turns.Add(new[] { "user", text });
            return service.BuildChatBody(systemPrompt, turns, schemaJson, 0f, 96);
        }

        private static string BuildSystemPrompt(int slots)
        {
            return "You convert one player instruction from a shop game into JSON. You only copy what the player said; " +
                   "you never decide what a word refers to.\n" +
                   "- is_delivery: true only if the player asks for an item to be fetched, brought, given or delivered.\n" +
                   "- target: the item word or phrase the player used, lowercase, without articles, without the color and " +
                   "without the customer. Copy unknown or invented words exactly. For a size-only request such as " +
                   "\"something small\", copy small or large as the target and set any_target false. Otherwise use \"\" when the item is left open.\n" +
                   "- any_target: true only if the player leaves the item open (anything, whatever, something, any item).\n" +
                   "- color: an allowed color only if the player names it, otherwise \"\". Allowed: " +
                   string.Join(", ", ColorNames()) + ".\n" +
                   "- slot: the customer number (1-" + slots + ") only if the player names it, e.g. \"customer 2\" " +
                   "or \"the second customer\"; otherwise 0.";
        }

        private static string BuildSchema(int slots)
        {
            var colors = new StringBuilder("\"\"");
            foreach (string name in ColorNames())
            {
                colors.Append(',').Append(Quote(name));
            }

            return "{\"type\":\"object\",\"properties\":{" +
                   "\"is_delivery\":{\"type\":\"boolean\"}," +
                   "\"target\":{\"type\":\"string\"}," +
                   "\"any_target\":{\"type\":\"boolean\"}," +
                   "\"color\":{\"type\":\"string\",\"enum\":[" + colors + "]}," +
                   "\"slot\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":" + slots + "}}," +
                   "\"required\":[\"is_delivery\",\"target\",\"any_target\",\"color\",\"slot\"]}";
        }

        private static string[] ColorNames()
        {
            var names = new List<string>();
            foreach (ColorTag tag in Enum.GetValues(typeof(ColorTag)))
            {
                if (tag != ColorTag.None)
                {
                    names.Add(tag.ToString().ToLowerInvariant());
                }
            }

            return names.ToArray();
        }

        public static string Quote(string value)
        {
            return OllamaService.Quote(value);
        }
    }
}
