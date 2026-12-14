# Stall 7 — Teach Me, Earthling

Unity market-stall game for AI literacy: you teach an alien companion (Zib) language while serving customers. Players discover how models parse speech, map words to objects, and fail — then repair meaning by teaching and confirming.

Product name in builds: **Stall 7**. Scene: `ColonyMarket`.

## Requirements

| | |
|---|---|
| Unity | **6000.6.2f1** (Unity 6) — see `ProjectSettings/ProjectVersion.txt` |
| OS | Developed on macOS. Local Ollama scripts assume a Unix shell. |
| Optional AI | [Ollama](https://ollama.com/) for natural-language color teaching, free-text orders, and flavour |

Ollama is optional for basic gameplay, but required for the full AI-enhanced experience shown here. With a local model ready (default: `qwen3:4b`), Qwen can interpret free-text orders and sentence-based color lessons and write Zib's dialogue and shift reviews. Without Ollama, the same shifts, word blocks, corrections, and scoring still work: structured orders and one-word teaching remain available, **F2** uses templates while the model is loading or offline, and generated text uses local fallbacks. A typed order is always a draft: review the word, color, and recipient before pressing **Enter**. Generated dialogue and diary pages are labelled separately from their local fallbacks.
Recent spoken lines are included as context for Qwen's flavour dialogue to encourage fresh reactions instead of repeated quips.

## Demo screenshots

These screenshots show Qwen-generated content in the running game:

![Brain View showing Zib's Qwen-generated wrench thought](docs/screenshots/brainview-qwen-thought.png)

![Qwen-generated shift diary at the end of a shift](docs/screenshots/qwen-shift-diary.png)

## Open & play

1. Open this folder in Unity Hub / the Unity Editor (`6000.6.2f1`).
2. Open `Assets/Scenes/ColonyMarket.unity`.
3. Press **Play**.

On the bootstrap object you can toggle `useLocalLlm`, set `ollamaModel`, and flip phase-2 feature defaults (flavour, etc.).

## Before you play — local AI backends

Run Ollama on the **same computer as the Editor or standalone player**. Unity does not launch a server or download weights. No server is needed on a machine used only to edit the project.

### Ollama (free-text / LLM)

Unity talks to `http://localhost:11434`.

1. Install [Ollama](https://ollama.com/) if needed.
2. Start the Ollama app, or run `ollama serve` if it isn't already listening.
3. Once: `ollama pull qwen3:4b` (or set the bootstrap's model to the exact installed tag).

Check: `ollama list` should include that tag. On Windows, `curl.exe http://localhost:11434/api/tags` checks the endpoint Unity uses.

**T** opens the word blocks without a model call. **F2** asks a ready model for a structured interpretation, with a 10-second deadline; on a timeout or unusable reply the selector shows what the templates could recover. The model does not see the customer's answer key. It can propose handling for delicate stock, but the player confirms and Unity validates the action. Customer patience does not drain while an order, teaching phrase, or care suggestion is waiting for inference.

### Play one feature order

When a Shift 2 customer asks for **something blue**, point at the **blue crate**, press **E**, type `blue` and press **Enter**. With Ollama ready, try `This crate is blue` instead: confirm the proposed **color** before it enters memory. Pointing at a red item and typing `blue` is rejected without changing memory. **Tab** lets you inspect the belief. Press **T**: choose **BLUE** under Color and the waiting customer, then **Enter**. Or press **F2** and type `bring customer one something blue`; review before sending.

Shift 2 asks for red, blue, yellow, green and purple once each in shuffled order. Teach green on the plant and Zib can also deliver the green berry. Press **1** to cycle colors and **2** to cycle customers. A requested item is replenished if the last match was sold. **R** interrupts a wrong guess; point at the intended example and press **E**, then retry with **T**. **Esc** on a clarification or care choice cancels rather than choosing an answer. Success triggers Gloating and a wrong delivery triggers Sulking.

### Shifts 3–5

- **3 · Color and Object** — Point at a red crate, press **E** and type `red crate`. Zib remembers the two words separately. If Zib already knows blue, try the blue crate using **T**. The first three shifts share one vocabulary. Short color-and-name lessons work offline.
- **4 · Which Customer?** — Numbers refer to counter positions and are reused when customers leave. In **T**, press **1**, **2** or **3** to select that customer directly. Use **O** for object and **C** for color. Changing customer fills untouched fields and preserves your own choices. Confirm with **Enter**. In Shifts 4 and 5, while Zib is fetching or carrying an item, press **1**, **2** or **3** to redirect that same item to a customer. Press **T** to replace the whole order.
- **5 · Fragile Friday** — Five orders cover the flask, power cell and critter, then repeat two of them. Confirm or change Zib's handling suggestion. Zib remembers choices for each hazard and whether the counter was crowded. Continue after the last report to replay this shift.

Vocabulary and handling examples carry over between shifts and saved sessions unless you choose fresh memory. In the Unity Editor, recompiling scripts during Play Mode resumes from the start of the saved shift.

At shift end the ledger appears immediately. Accuracy is correct **judged assistant deliveries** divided by all judged assistant deliveries; cancellations, player handovers, and timeouts aren't successes. Time to mark an item is separate from typed-order interpretation time. With flavour enabled, Zib's diary shows a local draft, then a model-written review if it passes the checks in time. Continuing never waits for Ollama. The next shift clears shift counters, not vocabulary or history.

## Controls

| Input | Action |
|---|---|
| **WASD** | Move |
| **Left click** | Pick up / hand over |
| **E** | Teach a word (point at object first); in Shift 2, describe its color and confirm the suggested word |
| **T** | Send order — structured selector (Shift 2: color / customer) |
| **F2** | Free-text order (type); toggle type ↔ choices in the order panel |
| **1 / 2 / 3** | Cycle columns in Shifts 1–3. Select a customer by number in Shifts 4–5. |
| **O / C** | Change object / color in the Shift 4–5 selector |
| **Enter** | Confirm |
| **R** | Interrupt / correct a wrong guess |
| **Tab** | Vocabulary / beliefs |
| **F3** | Brain view (model status, request and answer); **F5** there retries a missing model or offline server |
| **Esc** | Cancel prompt / abort hung free-text understand / pause |

Hints also appear on the order panel and in the pause menu.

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

Example: `-baseline -flavour on` → baseline plus flavour only.

Flavour can also be toggled in the pause menu. Flags are logged per shift for playtest splits.

## Dev notes

- **EditMode tests:** Window → General → Test Runner → EditMode.
- **Offline smoke gate:** build the desktop player and run with `-ggsmoke` (on Windows, for example `.\Stall7.exe -ggsmoke -logFile smoke.log`). Includes real keyboard input, navigation, corrections, all five Shift 2 orders, and debrief. The log ends with `[Smoke] N passed, M failed`. Run again with `-ggsmokereload` to check persistence. These modes use the separate `validation-smoke` profile, never the player's normal save.
- **Live Ollama checks:** run the same player with `-gglive -logFile live.log` on the model machine. The `[Live]` report checks invented words, recipient, color-only orders, a blue teaching phrase, and an actual three-bullet model review for a fixed shift. A missing model or failed semantic check exits nonzero. Live checks and UI audits use a separate validation profile.
