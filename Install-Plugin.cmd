@echo off
setlocal
where codex >nul 2>&1 || goto no_cli
call codex plugin marketplace add "%~dp0." || goto failed
call codex plugin add token-pulse@token-pulse-local || goto failed
echo Installed. Open a new Codex chat to use Token Pulse.
call "%~dp0Start.cmd"
pause
exit /b 0
:no_cli
echo Codex CLI not found. Use Start.cmd for portable mode.
pause
exit /b 1
:failed
echo Plugin installation failed. If upgrading, check the marketplace path in the guide.
echo Portable mode is available via Compare.cmd or Start.cmd.
pause
exit /b 1
