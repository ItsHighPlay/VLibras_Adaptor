#!/usr/bin/env bash
set -e
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$DIR"

echo "============================================================================"
echo "  VLibras_Adaptor — Instalação Fácil e Abertura Automática (Linux)"
echo "============================================================================"

# 1. Verifica FFmpeg
if ! command -v ffmpeg >/dev/null 2>&1; then
  echo "[1/3] FFmpeg não encontrado. Tentando instalar..."
  if command -v apt-get >/dev/null 2>&1; then
    sudo apt-get update && sudo apt-get install -y ffmpeg
  elif command -v dnf >/dev/null 2>&1; then
    sudo dnf install -y ffmpeg
  elif command -v pacman >/dev/null 2>&1; then
    sudo pacman -Sy --noconfirm ffmpeg
  else
    echo "Por favor, instale o pacote 'ffmpeg' no gerenciador do seu sistema."
    exit 1
  fi
else
  echo "[1/3] [OK] FFmpeg encontrado!"
fi

# 2. Cria ambiente Python isolado via uv (sem exigir python3-venv global)
echo "[2/3] Preparando ambiente local..."
export PATH="$HOME/.local/bin:$PATH"
if [ ! -x "$DIR/.venv/bin/python" ]; then
  if ! command -v uv >/dev/null 2>&1; then
    curl -LsSf https://astral.sh/uv/install.sh | sh
    export PATH="$HOME/.local/bin:$PATH"
  fi
  uv venv "$DIR/.venv"
  uv pip install --python "$DIR/.venv/bin/python" -r "$DIR/requerimentos.txt"
else
  echo "      [OK] Ambiente virtual já configurado!"
fi

# 3. Cria atalho no menu de aplicativos do Linux
mkdir -p "$HOME/.local/share/applications"
cat <<EOF > "$HOME/.local/share/applications/vlibras-adaptor.desktop"
[Desktop Entry]
Type=Application
Name=VLibras Adaptor (Janela de Libras)
Comment=Conversor fácil de SRT e Vídeos para Janela de Libras (.MP4 / VLC)
Exec=$DIR/INSTALAR_E_USAR_LINUX.sh
Terminal=true
Categories=AudioVideo;Video;Accessibility;
EOF

echo "[3/3] Tudo pronto! Abrindo o VLibras_Adaptor Studio em http://127.0.0.1:8765 ..."
(sleep 1.5 && command -v xdg-open >/dev/null 2>&1 && xdg-open "http://127.0.0.1:8765" >/dev/null 2>&1 || true) &
exec "$DIR/.venv/bin/python" "$DIR/vlibras_adaptor.py" --serve --host 127.0.0.1 --port 8765
