#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BACKEND_DIR="$ROOT_DIR/backend"
FRONTEND_DIR="$ROOT_DIR/frontend"
VENV_PY="$ROOT_DIR/.venv/bin/python"

if [ ! -x "$VENV_PY" ]; then
  python3 -m venv "$ROOT_DIR/.venv"
  "$VENV_PY" -m pip install -r "$BACKEND_DIR/requirements.txt"
fi

(cd "$BACKEND_DIR" && "$VENV_PY" -m alembic upgrade head)

if command -v npm >/dev/null 2>&1 && [ -d "$FRONTEND_DIR/node_modules" ]; then
  echo "Starting FastAPI (:8000) and Vite (:5173)..."
  (cd "$BACKEND_DIR" && "$VENV_PY" -m uvicorn app.main:app --host 127.0.0.1 --port 8000 --reload) &
  BACK_PID=$!
  trap 'kill $BACK_PID 2>/dev/null || true' EXIT
  (cd "$FRONTEND_DIR" && npm run dev)
else
  echo "Starting Mawaidi JO Unified Server on http://127.0.0.1:8000..."
  (cd "$BACKEND_DIR" && "$VENV_PY" -m uvicorn app.main:app --host 127.0.0.1 --port 8000)
fi
