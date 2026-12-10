# VLibras_Adaptor

**Conversor local, gratuito e offline-first** de arquivos de legenda (`.srt`, `.vtt`, `.ass`, `.txt`) e vídeos (`.mp4`, `.mkv`, `.webm`, `.avi`, `.mp3`, `.wav`) para vídeos de **Janela de Libras (`.mp4` H.264)** prontos para **VLC Media Player**, OBS Studio, aulas, palestras e editores de vídeo.

Feito para funcionar em **qualquer computador (inclusive PCs fracos de 2–4 GB de RAM)** e para **qualquer pessoa usar sem precisar saber programação** — enquanto mantém **100% do código aberto e visível** dentro do próprio aplicativo através do botão **`</> Ver Código Usado`**.

> ### Central de Documentação Fácil
> - **[Guia Fácil do Usuário (Sem Programação & FAQ)](docs/GUIA_DO_USUARIO.md)** — passo a passo ilustrado para converter `.SRT` e vídeos, usar no VLC Media Player e aplicar fundo transparente (Chroma Key) no OBS/CapCut/Premiere.
> - **[Guia Fácil de Modificação, Ponte 3D VLibras & API REST](docs/GUIA_DE_MODIFICACAO.md)** — receitas prontas para personalizar cores, ensinar novas gírias em Libras, recompilar o `.exe` em 1 segundo sem Visual Studio, ativar emoções faciais 3D e integrar via HTTP.
> - **[Como Contribuir (`CONTRIBUTING.md`)](CONTRIBUTING.md)** — como testar suas melhorias rapidamente.

---

## Instalação Fácil para Qualquer Pessoa (Sem Programação!)

### No Windows 10 ou Windows 11 (Em 3 Cliques)

1. Nesta página do GitHub, clique no botão verde **`<> Code`** (canto superior direito) e clique em **`Download ZIP`**.
2. Clique com o botão direito no arquivo `.zip` baixado → **`Extrair Tudo...`** (descompacte em uma pasta, como `Documentos`).
3. Abra a pasta extraída e **dê dois cliques em `INSTALAR_E_USAR_WINDOWS.bat`**.

**O que o `INSTALAR_E_USAR_WINDOWS.bat` faz sozinho para você:**
- Desbloqueia os arquivos baixados e monta o aplicativo **`VLibras_Adaptor.exe`** usando o `.NET` que já vem no Windows.
- Verifica se você tem o motor de vídeo **FFmpeg**; se não tiver, **baixa e configura uma cópia portátil automaticamente** (sem exigir conhecimentos técnicos nem mexer no sistema).
- Cria o atalho **"VLibras Adaptor (Janela de Libras)"** direto na sua **Área de Trabalho** e no **Menu Iniciar**.
- Já abre o programa pronto para você escolher seu arquivo `.SRT` ou seu Vídeo!

*(Se um dia quiser remover os atalhos da Área de Trabalho, basta clicar em `DESINSTALAR_ATALHOS_WINDOWS.bat`).*

### No Linux (Ubuntu / Mint / Debian / Fedora)

Abra a pasta extraída e execute:
```bash
chmod +x INSTALAR_E_USAR_LINUX.sh
./INSTALAR_E_USAR_LINUX.sh
```
Ele verifica o `ffmpeg`, cria o ambiente Python isolado automaticamente, adiciona o ícone no seu menu de aplicativos e abre o estúdio visual em `http://127.0.0.1:8765`.

---

## Como Usar o Programa (Passo a Passo Simples)

1. **Escolha ou Arraste seus Arquivos:**
   - **Só Legenda (`.srt`, `.vtt`, `.ass`, `.txt`):** Clique em **`📂 Escolher SRT...`** (ou arraste o arquivo `.srt` para dentro da janela). *Processamento imediato, sem pesar no PC.*
   - **Vídeo + Legenda (`.srt`):** Arraste o vídeo e a legenda juntos para gerar tanto a **Janela de Libras isolada** quanto o **Vídeo Completo já com o intérprete no canto**.
   - **Vídeo sem Legenda:** Selecione apenas o vídeo para transcrever o áudio localmente via **Whisper Local (`INT8`)**.
2. **Personalize a Janela de Libras:**
   - Escolha o intérprete 3D (**Ícaro**, **Hosana** ou **Guga**), a velocidade e o fundo (**Quadro Escuro ABNT `#101827`**, **Chroma Key Verde `#00B140` para intérprete transparente** ou **Quadro Claro**).
   - Revise ou edite qualquer palavra em Português ou em **Glosa Libras** direto na tabela central.
3. **Gere o Vídeo `.MP4`:**
   - Clique no botão verde **`🎬 GERAR VÍDEO 3D JANELA DE LIBRAS (.MP4)`** *(ou em **`⚡ Modo Rápido Glosa (1s)`** para computadores muito antigos sem WebGL 3D)*.
   - Ao terminar, clique em **`📂 Abrir Pasta`** ou **`▶ Abrir no VLC`**.

---

## Transparência: Veja o Código e os Comandos Usados (`</> Ver Código Usado`)

Tanto no aplicativo Windows (**`VLibras_Adaptor.exe`**) quanto no **Web Studio**, há um botão dedicado **`</> Ver Código Usado`** que exibe em tempo real os comandos executados na sua conversão e todo o código-fonte do projeto.

### Arquitetura Interna

```mermaid
flowchart LR
    A["Entrada: .SRT / .VTT ou Vídeo"] --> B["Parser & Whisper Local INT8"]
    B --> C["Compilador Offline PT-BR -> Glosa (22.498 Sinais)"]
    C --> D["Motor 3D VLibras WebGL Local (preserveDrawingBuffer)"]
    D --> E["Captura Canvas 24 FPS + FFmpeg H.264 yuv420p"]
    E --> F["janela_libras.mp4 + Vídeo PiP / VLC --input-slave"]
```

### Mapa do Código-Fonte Aberto

| Arquivo | Linguagem | O que ele faz |
| :--- | :--- | :--- |
| [`INSTALAR_E_USAR_WINDOWS.bat`](INSTALAR_E_USAR_WINDOWS.bat) | Batch / PowerShell | Montador de 1 clique: compila o `.exe`, baixa `FFmpeg` portátil se faltar e cria atalho na Área de Trabalho. |
| [`desktop_app/VLibrasAdaptor.cs`](desktop_app/VLibrasAdaptor.cs) | C# (`.NET 4.8`) | Interface gráfica nativa Windows (`~65 KB`), servidor HTTP local embutido, compilador de Glosa e inspetor de código. |
| [`desktop_app/studio_recorder.html`](desktop_app/studio_recorder.html) | HTML5 / JavaScript | Gravador automático `MediaRecorder` + `canvas.captureStream()` do Avatar 3D com suporte a Chroma Key `#00B140`. |
| [`vlibras_adaptor.py`](vlibras_adaptor.py) | Python (`FastAPI`) | Servidor Web Studio multiplataforma + linha de comando (CLI). |
| [`util/libras_gloss.py`](util/libras_gloss.py) | Python | Compilador morfológico offline PT-BR → Glosa Libras validado nos 22.498 sinais oficiais (`40–111 µs` por frase). |
| [`util/subtitle_io.py`](util/subtitle_io.py) | Python | Leitor universal `.srt`/`.vtt`/`.ass` + transcrição `faster-whisper` (`INT8` via *pipe* FFmpeg direto em RAM). |
| [`util/video_exporter.py`](util/video_exporter.py) | Python | Cache offline dos pacotes 3D `UnityFS` (~17 KB/sinal), codificação `.mp4` e mesclagem Picture-in-Picture p/ VLC. |

### Principais Comandos Usados por Baixo dos Panos

```javascript
// 1. Ponte Same-Origin com o Motor 3D Unity WebGL do VLibras (sem bloqueio de CORS):
unityWindow.postMessage({
  type: "unity",
  object: "PlayerManager",
  method: "playNow",
  params: "OLÁ BEM_VINDO JANELA LIBRAS"
}, "*");
```

```bash
# 2. Conversão da captura 3D WebM para MP4 universal (H.264 yuv420p) compatível com VLC e celulares:
ffmpeg -y -i _temp_capture.webm -vf "fps=24,scale=trunc(iw/2)*2:trunc(ih/2)*2" \
  -c:v libx264 -preset veryfast -crf 23 -pix_fmt yuv420p -an -movflags +faststart janela_libras.mp4

# 3. Sincronização direta da Janela de Libras no VLC Media Player (sem recodificar o filme original):
vlc "seu_filme.mp4" --input-slave="janela_libras.mp4" --sub-file="legenda.srt"
```

---

## Como Sincronizar a Janela Isolada Manualmente no VLC Media Player

Se quiser abrir `janela_libras.mp4` junto com qualquer filme no **VLC** sem recodificar o vídeo principal:
1. No **VLC**, abra **Mídia → Abrir Múltiplos Arquivos...** (`Ctrl+Shift+O`) e adicione seu vídeo.
2. Marque **Mostrar mais opções** → **Reproduzir outra mídia sincronizadamente** e escolha o arquivo `<nome>_janela_libras.mp4` gerado.
3. *(Ou dê dois cliques no arquivo `abrir_sincronizado_no_vlc.bat` criado automaticamente na pasta de saída!)*

---

## Licença

Distribuído sob a licença **MIT** (veja [`LICENSE`](LICENSE)). Os arquivos WebGL 3D em `web_local/unity/` pertencem à Suíte aberta VLibras (LGPLv3).

---

## Agradecimentos & Referência de Uso

- **Agradecimento e Referência Base:** Projeto acadêmico **[LanCap — `mateusandrade98/lancap`](https://github.com/mateusandrade98/lancap)**, utilizado como referência de uso, estudo inicial e inspiração para a concepção desta ferramenta acessível e offline de legendagem para Libras.
- **Suíte [VLibras (`spbgovbr-vlibras`)](https://github.com/spbgovbr-vlibras)** (Governo Federal / LAVID-UFPB) pelos avatares 3D (`Ícaro`, `Hosana` e `Guga`) e dicionário aberto de sinais em Libras.
- **[faster-whisper](https://github.com/SYSTRAN/faster-whisper)** (`CTranslate2`) e **[FFmpeg](https://ffmpeg.org/)** pelo pipeline local de áudio e vídeo de baixo consumo.
