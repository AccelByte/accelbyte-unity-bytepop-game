@echo off
rem Sets up your AGS namespace for Byte Pop. See "Set Up AGS" in README.md.
setlocal
set "SETUP=%~dp0Tools\ags_setup\setup_ags.py"
py -3 --version >nul 2>&1 && (py -3 "%SETUP%" %* & goto done)
python --version >nul 2>&1 && (python "%SETUP%" %* & goto done)
echo Python 3 is not installed. Get it from https://www.python.org/downloads/ and run this again.
exit /b 1
:done
exit /b %ERRORLEVEL%
