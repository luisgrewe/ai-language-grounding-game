using System;
using System.Collections;
using System.Text;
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
        [SerializeField] private string model = "deepseek-r1:14b";
        [SerializeField] private float timeoutSeconds = 90f;

        private readonly RuleBasedInterpreter fallback = new RuleBasedInterpreter();
        private bool announcedFallback;

        public event Action FellBack;

        public string Name { get { return "Ollama:" + model; } }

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
                    Debug.LogWarning("[OllamaInterpreter] Backend unavailable, opening structured choices: " + request.error);
                    NoteFallback();
                    ActionProposal draft = fallback.Parse(text);
                    draft.failureReason = InterpretFailure.BackendUnavailable;
                    onComplete?.Invoke(draft);
                    yield break;
                }

                onComplete?.Invoke(ParseReply(request.downloadHandler.text, text));
            }
        }

        private void NoteFallback()
        {
            if (!announcedFallback)
            {
                announcedFallback = true;
                FellBack?.Invoke();
            }
        }

        private string BuildPrompt(string text)
        {
            var builder = new StringBuilder();
            builder.AppendLine("Extract the player's delivery instruction. Reply with exactly one line.");
            builder.AppendLine("Format: FETCH|target word or phrase|color or blank|customer slot number or blank");
            builder.AppendLine("The target is the object name or taught word, not a color. Put a separately stated color in the color field.");
            builder.AppendLine("If the instruction is not a delivery or has no target, reply INVALID.");
            builder.AppendLine("Keep the player's target term, even if untaught. Only fill color and slot when explicit. Never guess missing fields.");
            builder.Append("Player instruction: ").Append(text);
            return builder.ToString();
        }

        [Serializable]
        private class GenerateReply
        {
            public string response;
        }

        private static ActionProposal ParseReply(string json, string text)
        {
            GenerateReply reply;
            try
            {
                reply = JsonUtility.FromJson<GenerateReply>(json);
            }
            catch (ArgumentException)
            {
                return ActionProposal.Failed(text, InterpretFailure.NoRecognisedAction);
            }

            string response = reply?.response;
            if (string.IsNullOrWhiteSpace(response))
            {
                return ActionProposal.Failed(text, InterpretFailure.NoRecognisedAction);
            }

            string fetchLine = null;
            foreach (string rawLine in response.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim().Trim('`').Trim();
                if (line.StartsWith("FETCH|", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(line, "INVALID", StringComparison.OrdinalIgnoreCase))
                {
                    fetchLine = line;
                    break;
                }
            }

            if (fetchLine == null)
            {
                fetchLine = response.Trim();
            }

            if (string.Equals(fetchLine, "INVALID", StringComparison.OrdinalIgnoreCase))
            {
                return ActionProposal.Failed(text, InterpretFailure.NoRecognisedAction);
            }

            string[] fields = fetchLine.Split('|');
            if (fields.Length != 4 ||
                !string.Equals(fields[0].Trim(), "FETCH", StringComparison.OrdinalIgnoreCase))
            {
                return ActionProposal.Failed(text, InterpretFailure.NoRecognisedAction);
            }

            string target = fields[1].Trim();
            string recipient = fields[3].Trim();
            int slot = 0;
            if (target.Length == 0 || (recipient.Length > 0 && (!int.TryParse(recipient, out slot) || slot < 1)))
            {
                return ActionProposal.Failed(text, InterpretFailure.NoTargetWord);
            }

            return new ActionProposal
            {
                actionType = GameActionType.Fetch,
                targetWord = target,
                color = fields[2].Trim(),
                recipientSlot = slot,
                rawText = text
            };
        }

        private static string Escape(string value)
        {
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");
        }

        public void Configure(string newEndpoint, string newModel)
        {
            endpoint = newEndpoint;
            model = newModel;
        }
    }
}
