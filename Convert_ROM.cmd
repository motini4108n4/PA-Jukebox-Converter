@echo off
"%~dp0rom-trial\python-runtime\python.exe" -B "%~dp0rom-trial\direct_export.py" %*
exit /b %ERRORLEVEL%
