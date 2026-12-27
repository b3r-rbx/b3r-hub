@echo off
rem Builds publish\B3RHub.exe. Needs the .NET 10 SDK and Python 3.12 (64-bit).
setlocal
cd /d "%~dp0"
if not defined PYTHON set "PYTHON=py -3.12"

echo [1/3] Getting the build tools for the rhythm engine...
if not exist .venv\Scripts\python.exe (
    %PYTHON% -m venv .venv || goto failed
)
.venv\Scripts\python -m pip install --quiet --disable-pip-version-check --only-binary :all: --require-hashes -r rhythm\requirements.txt || goto failed

echo [2/3] Building the rhythm engine...
.venv\Scripts\python -m PyInstaller --noconfirm --clean --log-level WARN --onefile --console --noupx ^
    --name RhythmEngine --distpath rhythm\dist --workpath rhythm\build --specpath rhythm\build ^
    --add-data "%~dp0rhythm\settings_v2.json;." rhythm\rhythm_engine.py || goto failed

echo [3/3] Building b3r Hub...
dotnet publish B3RHub.csproj -c Release -o publish --nologo -v quiet || goto failed

echo.
echo Done: publish\B3RHub.exe
exit /b 0

:failed
echo.
echo The build failed. The reason is in the lines above.
if not defined CI pause
exit /b 1
