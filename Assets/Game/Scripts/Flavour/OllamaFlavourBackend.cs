using System;
using System.Collections.Generic;
using GroundingGame.Language;

namespace GroundingGame.Flavour
{
    /// <summary>Flavour lines from the local model, on the lowest-priority lane of the shared service.</summary>
    public class OllamaFlavourBackend : IFlavourBackend
    {
        private readonly OllamaService service;

        public OllamaFlavourBackend(OllamaService ollama)
        {
            service = ollama;
        }

        public bool Available { get { return service != null && service.IsReady; } }

        public object Send(FlavourPrompt prompt, Action<FlavourReply> done)
        {
            var turns = new List<string[]>();
            if (prompt.examples != null)
            {
                foreach (string[] pair in prompt.examples)
                {
                    turns.Add(new[] { "user", pair[0] });
                    turns.Add(new[] { "assistant", pair[1] });
                }
            }

            turns.Add(new[] { "user", prompt.user });
            string body = service.BuildChatBody(
                prompt.system, turns, prompt.schema ?? FlavourPrompt.LineSchema, prompt.temperature, prompt.numPredict);

            LlmLane lane = prompt.background ? LlmLane.Background : LlmLane.Flavour;
            return service.Submit(lane, prompt.label, "/api/chat", body, prompt.timeoutSeconds, result =>
            {
                done(new FlavourReply
                {
                    ok = result.ok,
                    timedOut = result.timedOut,
                    preempted = result.preempted,
                    expired = result.expired,
                    content = result.content,
                    error = result.error,
                    seconds = result.seconds
                });
            }, prompt.maxQueueSeconds);
        }

        public void Cancel(object token)
        {
            service.Cancel(token as LlmHandle);
        }

        public void Verdict(object token, string verdict, string finalText)
        {
            var handle = token as LlmHandle;
            if (handle != null)
            {
                service.RecordVerdict(handle.Trace, verdict, finalText);
            }
        }
    }
}
