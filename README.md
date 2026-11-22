# Stall 7 — AI Language Grounding Game

Unity project where you teach an alien companion language while running a market stall. Open `Assets/Scenes/ColonyMarket.unity` and press Play.

## Before you play — local AI backends

Run these from a **Terminal** in the **project root** (`ai-language-grounding-game`). The Unity app does not start them for you.

### Ollama (required for free-text / LLM features)

Unity talks to Ollama at `http://localhost:11434`.

1. Install [Ollama](https://ollama.com/) if needed.
2. Start the server: `ollama serve`
3. Pull the default model (once): `ollama pull qwen2.5:7b-instruct`

Without Ollama, the game still works: press **T** and use the three-field selector. Free-text orders (**F2**) need Ollama running with the model available.

### Whisper (optional, for voice orders)

For dictation into the F2 order box:

1. Once: `brew install whisper.cpp`, then `./scripts/start-whisper.sh --download`
2. Each session while you want voice: `./scripts/start-whisper.sh`
3. In play mode, open F2 and **hold V** to talk; release pastes the transcript into the field.

Full setup, health checks, and troubleshooting: [docs/VOICE_SETUP.md](docs/VOICE_SETUP.md). On first use, macOS may ask for microphone access for the Unity Editor or the Stall 7 player — allow it under **System Settings → Privacy & Security → Microphone**.
