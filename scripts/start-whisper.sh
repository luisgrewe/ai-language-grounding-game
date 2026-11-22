#!/usr/bin/env bash
# Start local whisper.cpp whisper-server for Stall 7 voice orders (Unity → POST /inference).
# Default: multilingual Whisper small on 127.0.0.1:8080.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
MODEL="${WHISPER_MODEL:-$ROOT/tools/whisper/models/ggml-small.bin}"
HOST="${WHISPER_HOST:-127.0.0.1}"
PORT="${WHISPER_PORT:-8080}"
LANG_OPT="${WHISPER_LANGUAGE:-auto}"
MODEL_URL="${WHISPER_MODEL_URL:-https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin}"
BIN="${WHISPER_SERVER_BIN:-}"

if [[ -z "$BIN" ]]; then
  if command -v whisper-server >/dev/null 2>&1; then
    BIN="$(command -v whisper-server)"
  elif [[ -x /opt/homebrew/bin/whisper-server ]]; then
    BIN=/opt/homebrew/bin/whisper-server
  elif [[ -x /usr/local/bin/whisper-server ]]; then
    BIN=/usr/local/bin/whisper-server
  fi
fi

download_model() {
  mkdir -p "$(dirname "$MODEL")"
  echo "Downloading multilingual Whisper small → $MODEL"
  curl -L --fail --progress-bar -o "$MODEL.partial" "$MODEL_URL"
  mv "$MODEL.partial" "$MODEL"
}

if [[ "${1:-}" == "--download" ]]; then
  download_model
  exit 0
fi

if [[ -z "${BIN:-}" || ! -x "$BIN" ]]; then
  echo "whisper-server not found. Install with: brew install whisper.cpp" >&2
  exit 1
fi

if [[ ! -f "$MODEL" ]]; then
  if [[ "${1:-}" == "--with-download" || "${WHISPER_DOWNLOAD:-}" == "1" ]]; then
    download_model
  else
    echo "Missing model: $MODEL" >&2
    echo "Download once with: $0 --download" >&2
    echo "Or: curl -L -o \"$MODEL\" \"$MODEL_URL\"" >&2
    exit 1
  fi
fi

if curl -sf -o /dev/null "http://${HOST}:${PORT}/"; then
  echo "whisper-server already responding on http://${HOST}:${PORT}/"
  exit 0
fi

SIZE="$(du -h "$MODEL" 2>/dev/null | awk '{print $1}')"
echo "Starting whisper-server (multilingual small, lang=${LANG_OPT})"
echo "  binary: $BIN"
echo "  model:  $MODEL (${SIZE:-?})"
echo "  listen: http://${HOST}:${PORT}/inference"
exec "$BIN" -m "$MODEL" --host "$HOST" --port "$PORT" -l "$LANG_OPT" --inference-path /inference
