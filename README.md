# VLibras_Adaptor

**Conversor local, gratuito e offline-first** de arquivos de legenda (`.srt`, `.vtt`, `.ass`, `.txt`) e vídeos (`.mp4`, `.mkv`, `.webm`, `.avi`, `.mp3`, `.wav`) para vídeos de **Janela de Libras (`.mp4` H.264 `yuv420p`)** compatíveis com **VLC Media Player**, OBS Studio e editores de vídeo.

Projetado com filosofia **Performance-First** para rodar com fluidez mesmo em **PCs fracos (2–4 GB de RAM, sem placa de vídeo dedicada)**:
- **Executável Nativo Windows (`VLibras_Adaptor.exe` — ~61 KB)** com interface gráfica escura de alto contraste, suporte a arrastar-e-soltar (`.SRT` e vídeos) e edição ao vivo da Glosa Libras.
- **Motor 3D Oficial VLibras (`v7.12.3` Unity WebGL)** hospedado **100% localmente** (`Ícaro`, `Hosana` e `Guga`) com captura direta de *framebuffer* (`preserveDrawingBuffer: true`) e cache local em disco dos pacotes `UnityFS` (~17 KB por sinal).
- **Compilador Morfológico Offline PT-BR → Glosa Libras** indexando os **22.498 sinais oficiais** do dicionário VLibras (`< 0,12 ms` por frase, com suporte a expressões compostas como `BOM_DIA`, flexões verbais/nominais e datilologia `A–Z` automática).
- **Transcrição Local Opcional via `faster-whisper` (`CTranslate2 INT8` + `Silero VAD`)** sem necessidade de PyTorch (~255 MB de RAM total no modo `tiny`).

---

## Principais Recursos

| Modo de Entrada | Saída Gerada | Uso de IA de Áudio |
| :--- | :--- | :--- |
| **1. Apenas Legenda (`.srt`, `.vtt`, `.ass`, `.txt`)** | `<nome>_janela_libras.mp4` + `<nome>_glosa_libras.srt` + atalho VLC | **0%** (instantâneo) |
| **2. Vídeo + Legenda (`.srt`)** | `<nome>_com_janela_libras.mp4` (PiP ABNT ou Chroma Key) + `<nome>_janela_libras.mp4` | **0%** (usa seu `.srt`) |
| **3. Vídeo/Áudio sem Legenda** | Transcreve `.srt` com **Whisper Local INT8** + gera os vídeos `.mp4` acima | **`faster-whisper` INT8** |

- **Estilos de Fundo da Janela de Libras:**
  - **Quadro Escuro Acessível (`#101827`)** — alto contraste inspirado na norma **ABNT NBR 15290**.
  - **Chroma Key Verde (`#00B140`)** — recorta o fundo do estúdio para sobrepor apenas o intérprete 3D transparente sobre o vídeo.
  - **Quadro Claro (`#F8FAFC`)**.
- **Modo Rápido de Contingência (Sem WebGL 3D):** gera o `.mp4` sincronizado com a Glosa Libras direto via `FFmpeg` em ~1 segundo para máquinas muito antigas sem WebGL 1.0.

---

## Como Usar no Windows (Executável com Interface Gráfica)

### Pré-requisito único no Windows
- **FFmpeg** disponível no `PATH` (`winget install Gyan.FFmpeg`) e um navegador moderno instalado (Edge ou Chrome) para renderização WebGL 3D.

### Passo a Passo
1. Dê dois cliques em **`VLibras_Adaptor.exe`** na raiz do projeto *(ou recompile quando quiser clicando em `desktop_app\build_windows.bat`)*.
2. **Arraste seu arquivo `.srt`** (e opcionalmente o vídeo `.mp4`/`.mkv`) para dentro da janela, ou clique em **`📂 Escolher SRT...`**.
3. Revise ou edite qualquer fala/glosa diretamente na tabela central e escolha o avatar (**Ícaro**, **Hosana** ou **Guga**) e o estilo de fundo.
4. Clique em **`🎬 GERAR VÍDEO 3D DA JANELA DE LIBRAS (.MP4)`**.
5. Ao concluir, clique em **`📂 Abrir Pasta`** ou **`▶ Abrir no VLC`**.

---

## Como Usar no Linux / WSL ou Web Studio (`Python 3.10+`)

```bash
# 1. Criar ambiente virtual (via uv ou venv) e instalar dependências
uv venv .venv
uv pip install --python .venv/bin/python -r requerimentos.txt

# 2. Abrir o Web Studio Local no navegador (http://127.0.0.1:8765)
.venv/bin/python vlibras_adaptor.py --serve --port 8765

# 3. Ou converter via linha de comando (CLI) direto de um .SRT:
.venv/bin/python vlibras_adaptor.py --srt legenda.srt -o saida_libras

# 4. Ou transcrever um vídeo com Whisper Local (tiny INT8) + gerar vídeo PiP:
.venv/bin/python vlibras_adaptor.py --video aula.mp4 --whisper-model tiny -o saida_libras
```

---

## Como Sincronizar a Janela Isolada no VLC Media Player (Sem Recodificar o Filme)

Se você gerou apenas o vídeo isolado `<nome>_janela_libras.mp4` a partir de um `.srt`, pode assisti-lo sincronizado com qualquer filme no **VLC**:
1. Abra o **VLC Media Player** → **Mídia → Abrir Múltiplos Arquivos...** (`Ctrl+Shift+O`).
2. Adicione o vídeo principal.
3. Marque **Mostrar mais opções** → marque **Reproduzir outra mídia sincronizadamente** (`--input-slave`) e selecione `<nome>_janela_libras.mp4`.
4. *(Atalho automático)* Ou execute o arquivo `abrir_sincronizado_no_vlc.bat` gerado junto na pasta de saída!

---

## Benchmarks Medidos (4 vCPUs / 3,8 GiB RAM)

- **Tamanho do `VLibras_Adaptor.exe`:** `~61 KB` (`.NET Framework 4.8` nativo do Windows 10/11).
- **Inicialização do léxico de 22.498 sinais VLibras:** `23,5 ms` (`40–111 µs` por frase traduzida para Glosa).
- **Pico de RAM com `faster-whisper` (`tiny` INT8 + Silero VAD):** `255,0 MB` RSS (~10× menor que PyTorch Whisper).

---

## Licença

Distribuído sob a licença **MIT** (veja `LICENSE`). Os arquivos WebGL 3D em `web_local/unity/` pertencem à Suíte aberta VLibras (LGPLv3).

---

## Agradecimentos & Referência de Uso

- **Agradecimento e Referência Base:** Projeto acadêmico **[LanCap — `mateusandrade98/lancap`](https://github.com/mateusandrade98/lancap)**, utilizado como referência de uso, estudo inicial e inspiração para a criação desta ferramenta acessível e offline de legendagem para Libras.
- **Suíte [VLibras (`spbgovbr-vlibras`)](https://github.com/spbgovbr-vlibras)** (Governo Federal / LAVID-UFPB) pelos avatares 3D (`Ícaro`, `Hosana` e `Guga`) e dicionário aberto de sinais em Libras.
- **[faster-whisper](https://github.com/SYSTRAN/faster-whisper)** (`CTranslate2`) e **[FFmpeg](https://ffmpeg.org/)** pelo pipeline local de áudio e vídeo de alta eficiência.
