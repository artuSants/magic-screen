@echo off
chcp 65001 >nul
title Escrever na Tela - compilar e abrir
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"

if not exist "%CSC%" (
  echo Nao encontrei o compilador csc.exe do .NET Framework neste Windows.
  echo Ele normalmente ja vem instalado no Windows 10/11.
  pause
  exit /b 1
)

echo Compilando EscreverNaTela.exe ...
set "ICONFLAG="
if exist app.ico set "ICONFLAG=/win32icon:app.ico"
"%CSC%" /nologo /codepage:65001 /target:winexe /platform:anycpu %ICONFLAG% /out:EscreverNaTela.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll Program.cs

if errorlevel 1 (
  echo.
  echo A compilacao falhou. Copie a mensagem de erro acima e mande para o Muse.
  pause
  exit /b 1
)

echo Pronto! Abrindo o aplicativo...
start "" EscreverNaTela.exe
