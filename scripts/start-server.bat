@echo off
setlocal
cd /d %~dp0..\server

if not exist venv (
    echo Creating virtual environment...
    python -m venv venv
)

call venv\Scripts\activate.bat

echo Installing dependencies...
pip install -r requirements.txt

echo Starting Astra AI Server on http://127.0.0.1:23333
python -m uvicorn app.main:app --host 127.0.0.1 --port 23333 --reload

endlocal
