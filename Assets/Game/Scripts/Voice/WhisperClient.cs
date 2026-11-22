using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace GroundingGame.Voice
{
    /// <summary>
    /// Talks to a local whisper.cpp <c>whisper-server</c> over HTTP. Chosen over whisper.unity so the
    /// game stays a plain managed build with no native plugin risk; the server is the same kind of
    /// local process as Ollama. Default: <c>http://127.0.0.1:8080/inference</c>, multilingual
    /// <c>small</c> model. Hold V records from the mic (or a WAV path for tests).
    /// </summary>
    public class WhisperClient : MonoBehaviour
    {
        public const string DefaultUrl = "http://127.0.0.1:8080/inference";
        public const int SampleRate = 16000;
        public const int MaxSeconds = 8;

        [SerializeField] private string serverUrl = DefaultUrl;

        private AudioClip recording;
        private string micDevice;
        private bool holding;
        private float startedAt;

        public bool Available { get; private set; }

        public bool IsHolding { get { return holding; } }

        public string LastTranscript { get; private set; }

        public string LastError { get; private set; }

        public event Action<string> Transcribed;

        public event Action<string> Failed;

        private void Start()
        {
            StartCoroutine(Probe());
        }

        private IEnumerator Probe()
        {
            // whisper-server serves a small UI at `/`; HEAD `/inference` is 404 even when healthy.
            string probeUrl = serverUrl;
            try
            {
                var uri = new Uri(serverUrl);
                probeUrl = uri.GetLeftPart(UriPartial.Authority) + "/";
            }
            catch (Exception)
            {
                // keep serverUrl
            }

            using (UnityWebRequest req = UnityWebRequest.Get(probeUrl))
            {
                req.timeout = 2;
                yield return req.SendWebRequest();
                Available = req.result == UnityWebRequest.Result.Success || req.responseCode == 200;
            }
        }

        public void BeginHold()
        {
            if (holding)
            {
                return;
            }

            LastError = null;
            micDevice = Microphone.devices != null && Microphone.devices.Length > 0 ? Microphone.devices[0] : null;
            if (string.IsNullOrEmpty(micDevice))
            {
                LastError = "no microphone";
                Failed?.Invoke(LastError);
                return;
            }

            recording = Microphone.Start(micDevice, false, MaxSeconds, SampleRate);
            holding = recording != null;
            startedAt = Time.realtimeSinceStartup;
            if (!holding)
            {
                LastError = "microphone failed to start";
                Failed?.Invoke(LastError);
            }
        }

        public void EndHold(string initialPrompt = null)
        {
            if (!holding)
            {
                return;
            }

            holding = false;
            int position = Microphone.GetPosition(micDevice);
            Microphone.End(micDevice);
            if (recording == null || position < SampleRate / 4)
            {
                recording = null;
                LastError = "recording too short";
                Failed?.Invoke(LastError);
                return;
            }

            float[] samples = new float[position];
            recording.GetData(samples, 0);
            recording = null;
            byte[] wav = ToWav(samples, SampleRate);
            StartCoroutine(Send(wav, initialPrompt));
        }

        /// <summary>Stop an in-progress hold without sending audio (panel closed, cancelled).</summary>
        public void CancelHold()
        {
            if (!holding)
            {
                return;
            }

            holding = false;
            if (!string.IsNullOrEmpty(micDevice))
            {
                Microphone.End(micDevice);
            }

            recording = null;
        }

        /// <summary>Transcribe a WAV file; used when there is no mic (smoke / CI).</summary>
        public void TranscribeFile(string path, string initialPrompt = null)
        {
            if (!File.Exists(path))
            {
                LastError = "missing wav";
                Failed?.Invoke(LastError);
                return;
            }

            StartCoroutine(Send(File.ReadAllBytes(path), initialPrompt));
        }

        private IEnumerator Send(byte[] wav, string initialPrompt)
        {
            var form = new WWWForm();
            form.AddBinaryData("file", wav, "order.wav", "audio/wav");
            form.AddField("response_format", "json");
            form.AddField("temperature", "0.0");
            if (!string.IsNullOrEmpty(initialPrompt))
            {
                form.AddField("initial_prompt", initialPrompt);
            }

            using (UnityWebRequest req = UnityWebRequest.Post(serverUrl, form))
            {
                req.timeout = 20;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    LastError = req.error ?? ("http " + req.responseCode);
                    Failed?.Invoke(LastError);
                    yield break;
                }

                string body = req.downloadHandler != null ? req.downloadHandler.text : null;
                LastTranscript = ReadText(body);
                if (string.IsNullOrEmpty(LastTranscript))
                {
                    LastError = "empty transcript";
                    Failed?.Invoke(LastError);
                    yield break;
                }

                Transcribed?.Invoke(LastTranscript);
            }
        }

        [Serializable]
        private class InferenceResponse
        {
            public string text;
        }

        private static string ReadText(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            // JsonUtility unescapes \n / \" so transcripts match what whisper-server returns.
            InferenceResponse parsed = JsonUtility.FromJson<InferenceResponse>(json);
            if (parsed != null && !string.IsNullOrEmpty(parsed.text))
            {
                return parsed.text.Trim();
            }

            const string key = "\"text\"";
            int index = json.IndexOf(key, StringComparison.Ordinal);
            if (index < 0)
            {
                return json.Trim().Trim('"');
            }

            int start = json.IndexOf('"', index + key.Length);
            if (start < 0)
            {
                return null;
            }

            start++;
            int end = json.IndexOf('"', start);
            if (end <= start)
            {
                return null;
            }

            return UnescapeJson(json.Substring(start, end - start)).Trim();
        }

        private static string UnescapeJson(string value)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf('\\') < 0)
            {
                return value;
            }

            var builder = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c != '\\' || i + 1 >= value.Length)
                {
                    builder.Append(c);
                    continue;
                }

                char next = value[++i];
                switch (next)
                {
                    case 'n':
                        builder.Append('\n');
                        break;
                    case 'r':
                        builder.Append('\r');
                        break;
                    case 't':
                        builder.Append('\t');
                        break;
                    case '"':
                    case '\\':
                    case '/':
                        builder.Append(next);
                        break;
                    default:
                        builder.Append(next);
                        break;
                }
            }

            return builder.ToString();
        }

        private static byte[] ToWav(float[] samples, int rate)
        {
            short[] pcm = new short[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                float clamped = Mathf.Clamp(samples[i], -1f, 1f);
                pcm[i] = (short)(clamped * short.MaxValue);
            }

            int dataLength = pcm.Length * 2;
            using (var stream = new MemoryStream(44 + dataLength))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataLength);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(rate);
                writer.Write(rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataLength);
                for (int i = 0; i < pcm.Length; i++)
                {
                    writer.Write(pcm[i]);
                }

                return stream.ToArray();
            }
        }
    }
}
