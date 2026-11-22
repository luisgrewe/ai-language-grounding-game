# Voice orders (phase 2 step 11)

**Choice:** local [whisper.cpp](https://github.com/ggerganov/whisper.cpp) `whisper-server` over HTTP.

Why not whisper.unity: keeps Stall 7 a managed Unity build with no native plugin / IL2CPP binding risk. The game already depends on a local HTTP AI process (Ollama); whisper-server matches that pattern.

Unity posts multipart WAV audio to `http://127.0.0.1:8080/inference` (`WhisperClient`), 16 kHz mono, max 8 s. Hold **V** (≈0.3 s) in the F2 free-text order box to record; on release the transcript is pasted into the text field. Edit if needed, then Enter — same confirm path as typing (LLM parse → selector prefill).

## Setup (macOS)

1. Install whisper.cpp (provides `whisper-server`):
   ```bash
   brew install whisper.cpp
   ```
2. Download the multilingual `small` model once (~465 MB):
   ```bash
   ./scripts/start-whisper.sh --download
   ```
   Model path: `tools/whisper/models/ggml-small.bin` (gitignored; not committed).
3. Start the server (durable restart):
   ```bash
   ./scripts/start-whisper.sh
   ```
   Equivalent manual command:
   ```bash
   whisper-server \
     -m tools/whisper/models/ggml-small.bin \
     --host 127.0.0.1 --port 8080 \
     -l auto --inference-path /inference
   ```
4. Health check: `curl -s -o /dev/null -w "%{http_code}\n" http://127.0.0.1:8080/` → `200`.
5. In play mode, open the F2 order box and **hold V** to talk. On release the transcript is pasted into the text field; edit if needed, then Enter.

Mic usage description is set in Player Settings (`microphoneUsageDescription`). On first use macOS may ask for microphone access for the Unity Editor or the `Stall 7` player — allow it under **System Settings → Privacy & Security → Microphone**.

## Quick transcribe test (same path as Unity)

```bash
# 16 kHz mono WAV
say -o /tmp/order.aiff "bring the red apple please"
afconvert /tmp/order.aiff /tmp/order.wav -f WAVE -d LEI16@16000 -c 1
curl -s -X POST "http://127.0.0.1:8080/inference" \
  -F "file=@/tmp/order.wav;type=audio/wav" \
  -F "response_format=json" \
  -F "temperature=0.0"
```

## No microphone / CI

Call `WhisperClient.TranscribeFile("/path/to/order.wav")` or run the player with a pre-recorded WAV against the same server. The smoke test does not require the server to be up (voice stays optional behind `-voice on`).
