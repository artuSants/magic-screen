@echo off
chcp 65001 >nul
title Escrever na Tela - atualizar e abrir
cd /d "%~dp0"

where git >nul 2>nul
if errorlevel 1 (
  echo Git nao encontrado neste PC.
  echo Instale o Git ou baixe a versao nova pelo GitHub e rode o compilar-e-abrir.bat.
  pause
  exit /b 1
)

echo Baixando a versao mais nova...
git pull
if errorlevel 1 (
  echo.
  echo Nao consegui atualizar. Veja a mensagem acima.
  pause
  exit /b 1
)

call compilar-e-abrir.bat
