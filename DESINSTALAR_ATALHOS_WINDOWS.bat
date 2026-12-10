@echo off
chcp 65001 >nul 2>&1
echo Removendo atalhos do VLibras_Adaptor da Area de Trabalho e do Menu Iniciar...
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$desk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'VLibras Adaptor (Janela de Libras).lnk'; " ^
  "$sm   = Join-Path ([Environment]::GetFolderPath('Programs')) 'VLibras Adaptor (Janela de Libras).lnk'; " ^
  "if (Test-Path $desk) { Remove-Item $desk -Force }; " ^
  "if (Test-Path $sm)   { Remove-Item $sm -Force }"
echo [OK] Atalhos removidos com sucesso!
timeout /t 3 >nul
