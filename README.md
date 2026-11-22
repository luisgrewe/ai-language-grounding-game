# Stall 7 — Teach Me, Earthling

Unity market-stall game for AI literacy: you teach an alien companion (Zib) language while serving customers. Players discover how models parse speech, map words to objects, and fail — then repair meaning by teaching and confirming.

Product name in builds: **Stall 7**. Scene: `ColonyMarket`.

## Requirements

| | |
|---|---|
| Unity | **6000.6.2f1** (Unity 6) — see `ProjectSettings/ProjectVersion.txt` |
| OS | Developed on macOS. Local Ollama + whisper.cpp scripts assume a Unix shell (`brew` for Whisper). |
| Optional AI | [Ollama](https://ollama.com/) for free-text orders / flavour; [whisper.cpp](https://github.com/ggerganov/whisper.cpp) for voice |

Without Ollama, the game still plays: **T** opens the three-field selector. Free-text (**F2**) and LLM flavour need Ollama. Voice needs Whisper (see below).

## Open & play

1. Open this folder in Unity Hub / the Unity Editor (`6000.6.2f1`).
2. Open `Assets/Scenes/ColonyMarket.unity`.
3. Press **Play**.

On the bootstrap object you can toggle `useLocalLlm`, set `ollamaModel`, and flip phase-2 feature defaults (flavour, voice, etc.).

## Before you play — local AI backends

Start these from a **Terminal** in the **project root**. Unity does not launch them for you.

### Ollama (free-text / LLM)

Unity talks to `http://localhost:11434`.

1. Install [Ollama](https://ollama.com/) if needed.
2. `ollama serve`
3. Once: `ollama pull qwen2.5:7b-instruct`  
   Lighter option: `qwen2.5:3b-instruct`.

Check: `curl http://localhost:11434/api/tags`

**T** (structured selector) works with the LLM off or offline. **F2** (type an order) needs Ollama + the model.

### Whisper (optional voice)

Hold **V** in the F2 order box to dictate. Full detail: [docs/VOICE_SETUP.md](docs/VOICE_SETUP.md).

1. Once: `brew install whisper.cpp`, then `./scripts/start-whisper.sh --download` (~465 MB model → `tools/whisper/models/`, gitignored).
2. Each session: `./scripts/start-whisper.sh` → `http://127.0.0.1:8080/inference`
3. Allow mic access when macOS prompts (Unity Editor or Stall 7 player → **System Settings → Privacy & Security → Microphone**).

## Controls

| Input | Action |
|---|---|
| **WASD** | Move |
| **Left click** | Pick up / hand over |
| **E** | Teach a word (point at object first) |
| **T** | Send order — structured selector (word / color / customer) |
| **F2** | Free-text order (when LLM path is available); toggle type ↔ choices in the order panel |
| **Hold V** | Dictate into the F2 free-text box (voice flag on + whisper-server running) |
| **1 / 2 / 3** | Cycle selector rows |
| **Enter** | Confirm |
| **R** | Interrupt / correct a wrong guess |
| **Tab** | Vocabulary / beliefs |
| **F3** | Brain view (what the model was asked / answered) |
| **Esc** | Cancel prompt / pause |

Hints also appear on the order panel (including **hold V  talk** when voice is enabled) and in the pause menu.

## Feature flags / CLI

Inspector defaults on `GameBootstrap` are on for phase-2 features. Override when launching the player (or Editor) with args. `-baseline` turns every phase-2 switch off; individual flags apply after that.

| Arg | Meaning |
|---|---|
| `-baseline` | All phase-2 features off |
| `-flavour on\|off` | LLM-written alien lines (off → BarkLibrary) |
| `-taughtwords on\|off` | Speak only with taught words (needs flavour) |
| `-ask on\|off` | Ask when unsure |
| `-bluff on\|off` | Confident bluffing (from shift 3) |
| `-careful on\|off` | Careful / fragile handling |
| `-careproposer llm\|nn\|ask` | Who proposes careful handling |
| `-voice on\|off` | Hold-V voice orders |

Example: `-baseline -flavour on` → baseline plus flavour only.

Flavour can also be toggled in the pause menu. Flags are logged per shift for playtest splits.

## Dev notes

- **EditMode tests:** Window → General → Test Runner → EditMode.
- **Smoke gate:** build the player, then run with `-ggsmoke` (log ends with `[Smoke] N passed, M failed`). Uses the real save under `~/Library/Application Support/Stall 7 Team/Stall 7/` — back that folder up first.
- **Live LLM checks:** `-gglive` (not part of the smoke gate).

## Docs

- [docs/VOICE_SETUP.md](docs/VOICE_SETUP.md) — Whisper install, health check, troubleshooting
- `PROGRESS_SINCE_SPRINT2.md` — private working log (**gitignored**; not in the repo for teammates who only clone)
