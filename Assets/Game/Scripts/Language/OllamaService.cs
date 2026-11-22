using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace GroundingGame.Language
{
    public enum LlmStatus
    {
        Disabled,
        Checking,
        Ready,
        Offline,
        ModelMissing
    }

    /// <summary>
    /// Priority order for the one request Ollama works on at a time. Parsing a player's order is
    /// what someone is waiting on, so it always goes first and cuts off anything cosmetic.
    /// </summary>
    public enum LlmLane
    {
        Instruction = 0,
        Background = 1,
        Flavour = 2
    }

    public class LlmResult
    {
        public bool ok;
        public bool timedOut;
        public bool preempted;
        public bool expired;
        public string body;
        public string content;
        public string error;
        public float seconds;
        public LlmTrace trace;
    }

    /// <summary>One exchange with the model, kept for the brain view.</summary>
    public class LlmTrace
    {
        public int id;
        public LlmLane lane;
        public string label;
        public string model;
        public string request;
        public string reply;
        public string status = "queued";
        public string verdict;
        public string finalText;
        public float seconds;
        public float queuedAt;
    }

    public class LlmHandle
    {
        internal LlmLane lane;
        internal string path;
        internal string body;
        internal float timeout;
        internal float expiresAt;
        internal Action<LlmResult> done;
        internal UnityWebRequest request;
        internal bool finished;
        internal bool cancelled;
        internal bool preempted;

        public LlmTrace Trace { get; internal set; }

        public bool Finished { get { return finished; } }
    }

    /// <summary>
    /// The single connection to the local Ollama server, shared by order parsing and by everything
    /// the alien says for flavour. Requests are queued by lane and sent one at a time; an order
    /// arriving while a flavour line is being written aborts that line, so how fast a typed order
    /// is understood never depends on how chatty the alien is being.
    /// </summary>
    public class OllamaService : MonoBehaviour
    {
        public const string KeepAlive = "30m";
        public const int TraceCapacity = 24;

        private const float WarmUpTimeoutSeconds = 90f;

        [Serializable]
        private class TagList
        {
            public ModelTag[] models;
        }

        [Serializable]
        private class ModelTag
        {
            public string name;
        }

        [Serializable]
        private class ShowReply
        {
            public string[] capabilities;
        }

        [Serializable]
        private class ChatReply
        {
            public ChatMessage message;
        }

        [Serializable]
        private class ChatRequest
        {
            public ChatTurn[] messages;
        }

        [Serializable]
        private class ChatTurn
        {
            public string role;
            public string content;
        }

        [Serializable]
        private class ChatMessage
        {
            public string content;
        }

        [SerializeField] private string baseUrl = "http://localhost:11434";
        [SerializeField] private string model = "qwen2.5:7b-instruct";

        private readonly List<LlmHandle> queue = new List<LlmHandle>();
        private readonly List<LlmTrace> traces = new List<LlmTrace>();
        private LlmHandle current;
        private Coroutine warmUp;
        private int nextTraceId;
        private float flavourResumeAt;

        public LlmStatus Status { get; private set; }

        public string Model { get { return model; } }

        public string BaseUrl { get { return baseUrl; } }

        public bool IsReady { get { return Status == LlmStatus.Ready; } }

        public bool SupportsThink { get; private set; }

        /// <summary>Seconds the last warm-up took, for the log.</summary>
        public float WarmUpSeconds { get; private set; }

        /// <summary>True while flavour must wait, e.g. an order panel is open or an order is being read.</summary>
        public Func<bool> FlavourHold { get; set; }

        /// <summary>Newest last.</summary>
        public IReadOnlyList<LlmTrace> Traces { get { return traces; } }

        public int FlavourRequestsSent { get; private set; }

        public int Preemptions { get; private set; }

        public event Action<LlmStatus> StatusChanged;

        public event Action<LlmTrace> Traced;

        public void Configure(string url, string modelName)
        {
            baseUrl = string.IsNullOrEmpty(url) ? baseUrl : url.TrimEnd('/');
            model = string.IsNullOrEmpty(modelName) ? model : modelName.Trim();
            Recheck();
        }

        /// <summary>Checks the server and the model again and loads the model into memory.</summary>
        public void Recheck()
        {
            if (warmUp != null)
            {
                StopCoroutine(warmUp);
            }

            warmUp = StartCoroutine(WarmUp());
        }

        /// <summary>Called between shifts: re-checks a missing backend, or keeps a loaded model resident.</summary>
        public void KeepWarm()
        {
            if (Status == LlmStatus.Checking)
            {
                return;
            }

            if (!IsReady)
            {
                Recheck();
                return;
            }

            Submit(LlmLane.Background, "keep-warm", "/api/generate",
                "{\"model\":" + Quote(model) + ",\"keep_alive\":\"" + KeepAlive + "\"}",
                WarmUpTimeoutSeconds, null);
        }

        private IEnumerator WarmUp()
        {
            SetStatus(LlmStatus.Checking);

            bool reachable = false;
            bool installed = false;
            yield return Get("/api/tags", 3f, (ok, body) =>
            {
                reachable = ok;
                installed = ok && HasModel(body);
            });

            if (!reachable)
            {
                Debug.LogWarning("[OllamaService] No Ollama server at " + baseUrl + ". Typed orders and flavour are off; the selector still works.");
                SetStatus(LlmStatus.Offline);
                warmUp = null;
                yield break;
            }

            if (!installed)
            {
                Debug.LogWarning("[OllamaService] Model " + model + " is not installed. Run: ollama pull " + model);
                SetStatus(LlmStatus.ModelMissing);
                warmUp = null;
                yield break;
            }

            bool shown = false;
            Submit(LlmLane.Instruction, "capabilities", "/api/show", "{\"model\":" + Quote(model) + "}", 5f, result =>
            {
                ShowReply show = null;
                if (result.ok)
                {
                    try
                    {
                        show = JsonUtility.FromJson<ShowReply>(result.body);
                    }
                    catch (ArgumentException)
                    {
                    }
                }

                SupportsThink = show != null && show.capabilities != null &&
                                Array.IndexOf(show.capabilities, "thinking") >= 0;
                shown = true;
            });

            while (!shown)
            {
                yield return null;
            }

            // Loading the weights takes far longer than a gameplay request, hence its own timeout.
            float started = Time.realtimeSinceStartup;
            bool responded = false;
            bool answered = false;
            string loadBody = "{\"model\":" + Quote(model) + ",\"stream\":false,\"keep_alive\":\"" + KeepAlive +
                              "\",\"options\":{\"num_predict\":1}" + (SupportsThink ? ",\"think\":false" : string.Empty) +
                              ",\"messages\":[{\"role\":\"user\",\"content\":\"hi\"}]}";
            Submit(LlmLane.Instruction, "warm-up", "/api/chat", loadBody, WarmUpTimeoutSeconds, result =>
            {
                responded = result.ok;
                answered = true;
            });

            while (!answered)
            {
                yield return null;
            }

            WarmUpSeconds = Time.realtimeSinceStartup - started;
            if (responded)
            {
                Debug.Log(string.Format("[OllamaService] {0} loaded after {1:0.0}s (thinking {2}).",
                    model, WarmUpSeconds, SupportsThink ? "off" : "not supported"));
            }

            SetStatus(responded ? LlmStatus.Ready : LlmStatus.Offline);
            warmUp = null;
        }

        /// <summary>
        /// Queues a request. The callback runs exactly once: with the reply, or with ok false when the
        /// request failed, timed out, expired in the queue or was pre-empted by an order.
        /// </summary>
        public LlmHandle Submit(LlmLane lane, string label, string path, string body, float timeout,
            Action<LlmResult> done, float maxQueueSeconds = 0f)
        {
            var trace = new LlmTrace
            {
                id = ++nextTraceId,
                lane = lane,
                label = label,
                model = model,
                request = body,
                queuedAt = Time.realtimeSinceStartup
            };

            var handle = new LlmHandle
            {
                lane = lane,
                path = path,
                body = body,
                timeout = Mathf.Max(0.5f, timeout),
                expiresAt = maxQueueSeconds > 0f ? Time.realtimeSinceStartup + maxQueueSeconds : float.MaxValue,
                done = done,
                Trace = trace
            };

            AddTrace(trace);

            int index = queue.Count;
            for (int i = 0; i < queue.Count; i++)
            {
                if (queue[i].lane > lane)
                {
                    index = i;
                    break;
                }
            }

            queue.Insert(index, handle);

            if (lane == LlmLane.Instruction && current != null && current.lane != LlmLane.Instruction)
            {
                Preempt(current);
            }

            Pump();
            return handle;
        }

        public void Cancel(LlmHandle handle)
        {
            if (handle == null || handle.finished)
            {
                return;
            }

            handle.cancelled = true;
            if (handle == current)
            {
                AbortCurrent();
            }
            else if (queue.Remove(handle))
            {
                Complete(handle, new LlmResult { error = "cancelled" }, "cancelled");
            }
        }

        /// <summary>Drops every queued flavour request, e.g. when the flavour switch is turned off.</summary>
        public void CancelFlavour()
        {
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (queue[i].lane == LlmLane.Flavour)
                {
                    LlmHandle handle = queue[i];
                    queue.RemoveAt(i);
                    Complete(handle, new LlmResult { error = "cancelled" }, "cancelled");
                }
            }

            if (current != null && current.lane == LlmLane.Flavour)
            {
                current.cancelled = true;
                AbortCurrent();
            }
        }

        public void RecordVerdict(LlmTrace trace, string verdict, string finalText)
        {
            if (trace == null)
            {
                return;
            }

            trace.verdict = verdict;
            trace.finalText = finalText;
            Traced?.Invoke(trace);
        }

        private void Update()
        {
            Pump();
        }

        private void Pump()
        {
            if (current != null)
            {
                return;
            }

            bool hold = FlavourHold != null && FlavourHold();
            if (hold)
            {
                // A short grace after a panel closes, so a line queued meanwhile cannot jump in
                // front of the order that panel was about to send.
                flavourResumeAt = Time.realtimeSinceStartup + 0.5f;
            }

            for (int i = 0; i < queue.Count; i++)
            {
                LlmHandle handle = queue[i];
                if (Time.realtimeSinceStartup > handle.expiresAt)
                {
                    queue.RemoveAt(i);
                    Complete(handle, new LlmResult { expired = true, error = "expired in queue" }, "expired");
                    i--;
                    continue;
                }

                if (handle.lane == LlmLane.Flavour && (hold || Time.realtimeSinceStartup < flavourResumeAt))
                {
                    continue;
                }

                queue.RemoveAt(i);
                current = handle;
                if (handle.lane == LlmLane.Flavour)
                {
                    FlavourRequestsSent++;
                }

                StartCoroutine(Run(handle));
                return;
            }
        }

        private IEnumerator Run(LlmHandle handle)
        {
            float started = Time.realtimeSinceStartup;
            handle.Trace.status = "sending";
            Traced?.Invoke(handle.Trace);

            using (var request = new UnityWebRequest(baseUrl + handle.path, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(handle.body));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = Mathf.Max(1, Mathf.CeilToInt(handle.timeout));
                handle.request = request;

                UnityWebRequestAsyncOperation operation = null;
                string sendError = null;
                try
                {
                    operation = request.SendWebRequest();
                }
                catch (InvalidOperationException e)
                {
                    // Thrown when the player settings forbid plain HTTP.
                    sendError = e.Message;
                }

                if (operation != null)
                {
                    while (!operation.isDone)
                    {
                        yield return null;
                    }
                }

                var result = new LlmResult { seconds = Time.realtimeSinceStartup - started };
                if (sendError != null)
                {
                    result.error = sendError;
                }
                else if (handle.preempted || handle.cancelled)
                {
                    result.preempted = handle.preempted;
                    result.error = handle.preempted ? "pre-empted by an order" : "cancelled";
                }
                else if (request.result == UnityWebRequest.Result.Success)
                {
                    result.ok = true;
                    result.body = request.downloadHandler.text;
                    result.content = ContentOf(result.body);
                }
                else
                {
                    result.error = request.error;
                    result.timedOut = request.error != null &&
                                      request.error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0;
                }

                handle.request = null;
                if (current == handle)
                {
                    current = null;
                }

                string status = result.ok ? "ok" : result.preempted ? "pre-empted" : result.timedOut ? "timed out" :
                    handle.cancelled ? "cancelled" : "failed";
                Complete(handle, result, status);
            }

            Pump();
        }

        private void Preempt(LlmHandle handle)
        {
            handle.preempted = true;
            Preemptions++;
            AbortCurrent();
        }

        private void AbortCurrent()
        {
            if (current != null && current.request != null)
            {
                current.request.Abort();
            }
        }

        private void Complete(LlmHandle handle, LlmResult result, string status)
        {
            if (handle.finished)
            {
                return;
            }

            handle.finished = true;
            result.trace = handle.Trace;
            handle.Trace.status = status;
            handle.Trace.seconds = result.seconds;
            handle.Trace.reply = result.ok ? (result.content ?? result.body) : result.error;
            Traced?.Invoke(handle.Trace);

            if (handle.done != null)
            {
                handle.done(result);
            }
        }

        private void AddTrace(LlmTrace trace)
        {
            traces.Add(trace);
            if (traces.Count > TraceCapacity)
            {
                traces.RemoveAt(0);
            }

            Traced?.Invoke(trace);
        }

        private IEnumerator Get(string path, float timeout, Action<bool, string> done)
        {
            using (UnityWebRequest request = UnityWebRequest.Get(baseUrl + path))
            {
                request.timeout = Mathf.Max(1, Mathf.CeilToInt(timeout));

                UnityWebRequestAsyncOperation operation;
                try
                {
                    operation = request.SendWebRequest();
                }
                catch (InvalidOperationException e)
                {
                    Debug.LogWarning("[OllamaService] " + e.Message);
                    done(false, e.Message);
                    yield break;
                }

                yield return operation;

                bool ok = request.result == UnityWebRequest.Result.Success;
                done(ok, ok ? request.downloadHandler.text : request.error);
            }
        }

        private void SetStatus(LlmStatus status)
        {
            if (Status == status)
            {
                return;
            }

            Status = status;
            StatusChanged?.Invoke(status);
        }

        private bool HasModel(string tagsJson)
        {
            TagList tags = null;
            try
            {
                tags = JsonUtility.FromJson<TagList>(tagsJson);
            }
            catch (ArgumentException)
            {
            }

            if (tags == null || tags.models == null)
            {
                return false;
            }

            for (int i = 0; i < tags.models.Length; i++)
            {
                string name = tags.models[i].name;
                if (name == model || name == model + ":latest")
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// A complete /api/chat body. The schema goes in Ollama's "format" so the reply is valid JSON of
        /// that shape by construction.
        /// </summary>
        public string BuildChatBody(string system, IList<string[]> turns, string schemaJson, float temperature, int numPredict)
        {
            var builder = new StringBuilder();
            builder.Append("{\"model\":").Append(Quote(model));
            builder.Append(",\"stream\":false,\"keep_alive\":\"").Append(KeepAlive).Append('"');
            builder.Append(",\"options\":{\"temperature\":")
                .Append(temperature.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture))
                .Append(",\"num_predict\":").Append(numPredict).Append('}');
            if (!string.IsNullOrEmpty(schemaJson))
            {
                builder.Append(",\"format\":").Append(schemaJson);
            }

            if (SupportsThink)
            {
                builder.Append(",\"think\":false");
            }

            builder.Append(",\"messages\":[").Append(Message("system", system));
            for (int i = 0; i < turns.Count; i++)
            {
                builder.Append(',').Append(Message(turns[i][0], turns[i][1]));
            }

            builder.Append("]}");
            return builder.ToString();
        }

        /// <summary>The model's message content out of a full /api/chat response, or null.</summary>
        public static string ContentOf(string chatJson)
        {
            if (string.IsNullOrWhiteSpace(chatJson))
            {
                return null;
            }

            try
            {
                ChatReply reply = JsonUtility.FromJson<ChatReply>(chatJson);
                return reply != null && reply.message != null ? reply.message.content : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>The (role, content) pairs of a request body built by <see cref="BuildChatBody"/>.</summary>
        public static List<string[]> MessagesOf(string requestJson)
        {
            var messages = new List<string[]>();
            if (string.IsNullOrWhiteSpace(requestJson))
            {
                return messages;
            }

            try
            {
                ChatRequest request = JsonUtility.FromJson<ChatRequest>(requestJson);
                if (request != null && request.messages != null)
                {
                    foreach (ChatTurn turn in request.messages)
                    {
                        messages.Add(new[] { turn.role, turn.content });
                    }
                }
            }
            catch (ArgumentException)
            {
            }

            return messages;
        }

        public static string Message(string role, string content)
        {
            return "{\"role\":\"" + role + "\",\"content\":" + Quote(content) + "}";
        }

        public static string Quote(string value)
        {
            var builder = new StringBuilder("\"");
            foreach (char c in value ?? string.Empty)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < ' ')
                        {
                            builder.Append("\\u").Append(((int)c).ToString("x4"));
                        }
                        else
                        {
                            builder.Append(c);
                        }

                        break;
                }
            }

            return builder.Append('"').ToString();
        }
    }
}
