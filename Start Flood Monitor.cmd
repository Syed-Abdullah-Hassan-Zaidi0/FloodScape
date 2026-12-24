@echo off
rem Starts the website with the .NET SDK on drive H and opens it in the browser.
setlocal
set "DOTNET_ROOT=H:\dotnet"
set "DOTNET_CLI_HOME=H:\dotnet\cli-home"
set "NUGET_PACKAGES=H:\dotnet\nuget-packages"
set "NUGET_HTTP_CACHE_PATH=H:\dotnet\nuget-cache"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
cd /d "%~dp0FloodDestruction"
"%DOTNET_ROOT%\dotnet.exe" build FloodDestruction.csproj -v q --nologo -nodeReuse:false -p:UseSharedCompilation=false || (pause & exit /b 1)
rem The browser opens only when the website answers.
start "" /min powershell -NoProfile -Command "for($i=0;$i -lt 150;$i++){try{$null=Invoke-WebRequest http://localhost:5128 -UseBasicParsing -TimeoutSec 10;Start-Process http://localhost:5128;break}catch{Start-Sleep 2}}"
echo Starting. The browser opens by itself when the website is ready. This can take a few minutes.
echo Keep this window open. Closing it stops the website.
"%DOTNET_ROOT%\dotnet.exe" run --no-build --launch-profile http
pause
