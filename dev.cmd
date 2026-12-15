@echo off
rem One command for development. The work is in tools\dev.mjs so the same thing runs on macOS and Linux.
rem   dev          the API on 5210 and the screen on 4200
rem   dev api      the API alone
rem   dev web      the screen alone, against a running API
setlocal
where node >nul 2>nul
if errorlevel 1 (
  echo Node is needed for this: the screen runs on it, and this script uses it too.
  echo Install Node 20.19 or newer, then run this again.
  exit /b 1
)
node "%~dp0tools\dev.mjs" %*
