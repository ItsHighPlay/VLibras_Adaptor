@echo off
REM Compila o executavel nativo VLibras_Adaptor.exe usando o compilador .NET 4.8 incluso no Windows 10/11
set CSC="C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist %CSC% set CSC="C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"

echo Compilando VLibras_Adaptor.exe...
%CSC% /nologo /optimize+ /target:winexe ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /out:"%~dp0..\VLibras_Adaptor.exe" ^
  "%~dp0VLibrasAdaptor.cs"

if %ERRORLEVEL% EQU 0 (
    echo [OK] Executavel gerado em "%~dp0..\VLibras_Adaptor.exe"
) else (
    echo [ERRO] Falha na compilacao.
)
