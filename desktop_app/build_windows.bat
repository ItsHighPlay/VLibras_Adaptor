@echo off
REM Compila o executavel nativo LanCapLibras.exe usando o compilador .NET 4.8 incluso no Windows 10/11
set CSC="C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist %CSC% set CSC="C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"

echo Compilando LanCapLibras.exe...
%CSC% /nologo /optimize+ /target:winexe ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /out:"%~dp0..\LanCapLibras.exe" ^
  "%~dp0LanCapLibras.cs"

if %ERRORLEVEL% EQU 0 (
    echo [OK] Executavel gerado em "%~dp0..\LanCapLibras.exe"
) else (
    echo [ERRO] Falha na compilacao.
)
