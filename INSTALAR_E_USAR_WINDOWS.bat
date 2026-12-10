@echo off
chcp 65001 >nul 2>&1
title Instalador Facil — VLibras_Adaptor (Janela de Libras)
cd /d "%~dp0"

echo ============================================================================
echo   VLibras_Adaptor — Instalacao e Montagem Automatica (Sem Programacao!)
echo ============================================================================
echo.

REM [1/4] Desbloqueia arquivos baixados da internet (Mark-of-the-Web do ZIP)
echo [1/4] Preparando e desbloqueando arquivos locais...
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -Path '%~dp0' -Recurse | Unblock-File -ErrorAction SilentlyContinue" >nul 2>&1

REM [2/4] Compila/Atualiza o executavel VLibras_Adaptor.exe usando o .NET nativo do Windows
echo [2/4] Montando o aplicativo nativo VLibras_Adaptor.exe...
set CSC_EXE="C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist %CSC_EXE% set CSC_EXE="C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"

if exist %CSC_EXE% (
    %CSC_EXE% /nologo /optimize+ /target:winexe ^
      /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
      /out:"%~dp0VLibras_Adaptor.exe" ^
      "%~dp0desktop_app\VLibrasAdaptor.cs"
    if errorlevel 1 (
        echo [AVISO] Usando executavel pre-compilado existente.
    ) else (
        echo       [OK] VLibras_Adaptor.exe montado com sucesso a partir do codigo-fonte!
    )
)

REM [3/4] Verifica o FFmpeg (necessario para salvar os videos .MP4) e baixa automaticamente se faltar
echo [3/4] Verificando motor de video FFmpeg...
set FFMPEG_OK=0
where ffmpeg >nul 2>&1 && set FFMPEG_OK=1
if exist "%~dp0bin\ffmpeg.exe" set FFMPEG_OK=1
if exist "%LOCALAPPDATA%\Microsoft\WinGet\Links\ffmpeg.exe" set FFMPEG_OK=1

if "%FFMPEG_OK%"=="1" (
    echo       [OK] FFmpeg ja esta pronto para uso!
) else (
    echo       FFmpeg nao encontrado. Baixando e configurando automaticamente para voce...
    where winget >nul 2>&1
    if not errorlevel 1 (
        echo       Tentando instalacao rapida via Windows Package Manager ^(winget^)...
        winget install --id Gyan.FFmpeg -e --silent --accept-source-agreements --accept-package-agreements
    )
    where ffmpeg >nul 2>&1 && set FFMPEG_OK=1
    if exist "%LOCALAPPDATA%\Microsoft\WinGet\Links\ffmpeg.exe" set FFMPEG_OK=1

    if "%FFMPEG_OK%"=="0" (
        echo       Baixando pacote portatil oficial do FFmpeg para a pasta local .\bin\ ^(sem exigir Administrador^)...
        if not exist "%~dp0bin" mkdir "%~dp0bin"
        powershell -NoProfile -ExecutionPolicy Bypass -Command ^
          "$ErrorActionPreference='Stop'; [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12; " ^
          "$zip='%TEMP%\ffmpeg_vlibras_portable.zip'; $ext='%TEMP%\ffmpeg_vlibras_ext'; " ^
          "Invoke-WebRequest -UseBasicParsing -Uri 'https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip' -OutFile $zip; " ^
          "if (Test-Path $ext) { Remove-Item $ext -Recurse -Force }; Expand-Archive -Path $zip -DestinationPath $ext -Force; " ^
          "Get-ChildItem -Path $ext -Recurse -Include 'ffmpeg.exe','ffprobe.exe' | Copy-Item -Destination '%~dp0bin\' -Force; " ^
          "Remove-Item $zip -Force -ErrorAction SilentlyContinue; Remove-Item $ext -Recurse -Force -ErrorAction SilentlyContinue"
        if exist "%~dp0bin\ffmpeg.exe" (
            echo       [OK] FFmpeg portatil instalado em .\bin\ffmpeg.exe!
        ) else (
            echo       [AVISO] Nao foi possivel baixar o FFmpeg automaticamente. Verifique sua conexao com a internet.
        )
    )
)

REM [4/4] Cria Atalho na Area de Trabalho e no Menu Iniciar
echo [4/4] Criando atalho "VLibras Adaptor" na sua Area de Trabalho...
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$ws = New-Object -ComObject WScript.Shell; " ^
  "$desk = [Environment]::GetFolderPath('Desktop'); " ^
  "$s1 = $ws.CreateShortcut((Join-Path $desk 'VLibras Adaptor (Janela de Libras).lnk')); " ^
  "$s1.TargetPath = '%~dp0VLibras_Adaptor.exe'; " ^
  "$s1.WorkingDirectory = '%~dp0'; " ^
  "$s1.IconLocation = 'shell32.dll,115'; " ^
  "$s1.Description = 'Conversor facil de SRT e Videos para Janela de Libras (.MP4 / VLC)'; " ^
  "$s1.Save(); " ^
  "$sm = [Environment]::GetFolderPath('Programs'); " ^
  "$s2 = $ws.CreateShortcut((Join-Path $sm 'VLibras Adaptor (Janela de Libras).lnk')); " ^
  "$s2.TargetPath = '%~dp0VLibras_Adaptor.exe'; " ^
  "$s2.WorkingDirectory = '%~dp0'; " ^
  "$s2.IconLocation = 'shell32.dll,115'; " ^
  "$s2.Save()" >nul 2>&1

echo.
echo ============================================================================
echo   TUDO PRONTO! Abrindo o VLibras_Adaptor agora...
echo   (Da proxima vez, basta clicar no atalho na sua Area de Trabalho!)
echo ============================================================================
start "" "%~dp0VLibras_Adaptor.exe"
timeout /t 3 >nul
exit /b 0
