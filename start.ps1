# Mawaidi JO (مواعيدي الأردن) — Windows Unified Startup Script
$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$BackendDir = Join-Path $Root "backend"
$FrontendDir = Join-Path $Root "frontend"
$VenvPython = Join-Path $Root ".venv\Scripts\python.exe"

if (-not (Test-Path $VenvPython)) {
    Write-Host "Creating Python virtual environment..." -ForegroundColor Cyan
    python -m venv (Join-Path $Root ".venv")
    & $VenvPython -m pip install -r (Join-Path $BackendDir "requirements.txt")
}

Push-Location $BackendDir
try {
    Write-Host "Running Alembic migrations..." -ForegroundColor Cyan
    & $VenvPython -m alembic upgrade head
} finally {
    Pop-Location
}

$NodeExe = Get-Command node -ErrorAction SilentlyContinue
if (-not $NodeExe) {
    $LocalNode = Join-Path $Root ".tools\node\node.exe"
    if (Test-Path $LocalNode) {
        $env:PATH = "$(Join-Path $Root '.tools\node');$env:PATH"
        $NodeExe = $LocalNode
    }
}

if ($NodeExe -and (Test-Path (Join-Path $FrontendDir "node_modules"))) {
    Write-Host "Starting Backend (http://127.0.0.1:8000) and Frontend Vite Dev Server (http://127.0.0.1:5173)..." -ForegroundColor Green
    $BackendProc = Start-Process -FilePath $VenvPython -ArgumentList "-m uvicorn app.main:app --host 127.0.0.1 --port 8000 --reload" -WorkingDirectory $BackendDir -PassThru
    try {
        Push-Location $FrontendDir
        npm run dev
    } finally {
        Pop-Location
        if ($BackendProc -and -not $BackendProc.HasExited) {
            Stop-Process -Id $BackendProc.Id -Force
        }
    }
} else {
    Write-Host "Starting Mawaidi JO Unified Server on http://127.0.0.1:8000 (Swagger at /docs)..." -ForegroundColor Green
    Push-Location $BackendDir
    try {
        & $VenvPython -m uvicorn app.main:app --host 127.0.0.1 --port 8000
    } finally {
        Pop-Location
    }
}
