using System;
using System.Collections;
using System.Text;
using GroundingGame.Knowledge;
using UnityEngine;
using UnityEngine.Networking;

namespace GroundingGame.Language
{
    /// <summary>
    /// Optional local language model backend, disabled by default. It returns the same
    /// <see cref="ActionProposal"/> the template parser does, so the game validates model output
    /// against the alien's memory and the supported action set exactly as before: the model may
    /// propose, but Unity still decides what can happen.
    ///
    /// Enable by ticking "Use Local LLM" on the bootstrap and running Ollama locally.
    /// </summary>
    public class OllamaInterpreter : MonoBehaviour, IInstructionInterpreter
    {
        [SerializeField] private string endpoint = "http://localhost:11434/api/generate";
        [SerializeField] private string model = "llama3.2";
        [SerializeField] private float timeoutSeconds = 3f;

        private IInstructionInterpreter fallback = new RuleBasedInterpreter();
        private KnowledgeBase knowledge;
        private bool announcedFallback;

        public event Action FellBack;

        public string Name { get { return "Ollama:" + model; } }

        public void SetKnowledge(KnowledgeBase knowledgeBase)
        {
            knowledge = knowledgeBase;
        }

        public void Interpret(string text, Action<ActionProposal> onComplete)
        {
            StartCoroutine(Request(text, onComplete));
        }

        private IEnumerator Request(string text, Action<ActionProposal> onComplete)
        {
            string prompt = BuildPrompt(text);
            string payload = "{\"model\":\"" + Escape(model) +
                             "\",\"prompt\":\"" + Escape(prompt) +
                             "\",\"stream\":false}";

            using (var request = new UnityWebRequest(endpoint, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = Mathf.CeilToInt(timeoutSeconds);

                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("[OllamaInterpreter] Backend unavailable, falling back to templates: " + request.error);
                    NoteFallback();
                    fallback.Interpret(text, onComplete);
                    yield break;
                }

                string word = ExtractWord(request.downloadHandler.text);

                if (string.IsNullOrEmpty(word) || word == "UNKNOWN" || (knowledge != null && !knowledge.Knows(word)))
                {
                    fallback.Interpret(text, onComplete);
                    yield break;
                }

                if (onComplete != null)
                {
                    onComplete(new ActionProposal
                    {
                        actionType = GameActionType.Fetch,
                        targetWord = word,
                        confidence = 0.8f,
                        rawText = text
                    });
                }
            }
        }

        private void NoteFallback()
        {
            if (announcedFallback)
            {
                return;
            }

            announcedFallback = true;
            if (FellBack != null)
            {
                FellBack();
            }
        }

        private string BuildPrompt(string text)
        {
            var builder = new StringBuilder();
            builder.Append("You are a market helper. You only understand words you were taught. ");
            builder.Append("Reply with exactly one line: FETCH:<one taught word> or FETCH:UNKNOWN. ");
            builder.Append("Taught words:");

            if (knowledge == null || knowledge.Count == 0)
            {
                builder.Append(" none.");
            }
            else
            {
                foreach (VocabularyEntry entry in knowledge.Entries)
                {
                    if (entry == null || entry.hypothesis == null)
                    {
                        continue;
                    }

                    builder.Append(" ");
                    builder.Append(entry.Word);
                    builder.Append(" (");
                    builder.Append(entry.hypothesis.Describe());
                    builder.Append(")");
                }
            }

            builder.Append(" Instruction: ");
            builder.Append(text);
            return builder.ToString();
        }

        /// <summary>Pulls the target word out of the model's reply without a JSON dependency.</summary>
        private static string ExtractWord(string responseJson)
        {
            const string key = "\"response\":\"";
            int start = responseJson.IndexOf(key, StringComparison.Ordinal);
            if (start < 0)
            {
                return null;
            }

            start += key.Length;
            int end = responseJson.IndexOf('"', start);
            if (end < 0)
            {
                return null;
            }

            string body = responseJson.Substring(start, end - start)
                .Replace("\\n", " ")
                .Replace("\\\"", "\"")
                .Trim();

            int marker = body.IndexOf("FETCH:", StringComparison.OrdinalIgnoreCase);
            if (marker >= 0)
            {
                body = body.Substring(marker + "FETCH:".Length).Trim();
            }

            string[] parts = body.Split(' ', '\n', '\r', '\t');
            return parts.Length > 0 ? parts[0].Trim().Trim('.', ',', '!', '"') : null;
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return value
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\n", "\\n")
                .Replace("\r", string.Empty);
        }

        public void Configure(string newEndpoint, string newModel)
        {
            endpoint = newEndpoint;
            model = newModel;
        }
    }
}
