# Guia Fácil de Modificação & Arquitetura — VLibras_Adaptor

Este guia foi criado para que **qualquer pessoa** (estudantes, pesquisadores de acessibilidade, desenvolvedores iniciantes ou avançados) consiga **entender, alterar e recompilar** qualquer parte do `VLibras_Adaptor` em poucos minutos — **sem precisar instalar IDEs gigantes como Visual Studio ou Unity Editor**.

---

## Sumário

1. [Mapa Rápido: "Quero Mudar Isso → Onde Mexo?"](#1-mapa-rápido-quero-mudar-isso--onde-mexo)
2. [Como Recompilar o `VLibras_Adaptor.exe` em 1 Segundo (Sem Visual Studio!)](#2-como-recompilar-o-vlibras_adaptorexe-em-1-segundo-sem-visual-studio)
3. [6 Receitas Práticas de Modificação (Passo a Passo)](#3-6-receitas-práticas-de-modificação-passo-a-passo)
4. [Documentação da Ponte Interna 3D do VLibras (Unity WebGL `postMessage`)](#4-documentação-da-ponte-interna-3d-do-vlibras-unity-webgl-postmessage)
5. [Documentação da API HTTP / REST Local (Para Integrar em Outros Sistemas)](#5-documentação-da-api-http--rest-local-para-integrar-em-outros-sistemas)

---

## 1. Mapa Rápido: "Quero Mudar Isso → Onde Mexo?"

| O que você quer modificar? | Arquivo no Windows (App `.exe`) | Arquivo no Python / Web Studio |
| :--- | :--- | :--- |
| **Adicionar gírias, sinônimos ou verbos PT-BR → Glosa Libras** | [`desktop_app/VLibrasAdaptor.cs`](../desktop_app/VLibrasAdaptor.cs) *(classe `LibrasGlossEngine`, dicionário `_irregular`)* | [`util/libras_gloss.py`](../util/libras_gloss.py) *(dicionários `_IRREGULAR_MAP` e `_STOPWORDS_LIBRAS`)* |
| **Mudar cores, botões ou textos da janela principal** | [`desktop_app/VLibrasAdaptor.cs`](../desktop_app/VLibrasAdaptor.cs) *(método `BuildUi()` e cores `BgDark`, `AccentBlue`)* | [`web_local/index.html`](../web_local/index.html) *(bloco `:root` do CSS no topo)* |
| **Mudar o tamanho (`480x540`), fonte da legenda ou recorte Chroma Key da captura 3D** | [`desktop_app/studio_recorder.html`](../desktop_app/studio_recorder.html) *(função `drawCompositorFrame()`)* | [`web_local/index.html`](../web_local/index.html) *(função `renderCompositorFrame()`)* |
| **Mudar qualidade do MP4, posição PiP ou filtro FFmpeg** | [`desktop_app/VLibrasAdaptor.cs`](../desktop_app/VLibrasAdaptor.cs) *(métodos `TranscodeWebmToMp4` e `MergePipFfmpeg`)* | [`util/video_exporter.py`](../util/video_exporter.py) *(funções `transcode_recording_to_mp4` e `merge_pip_for_vlc`)* |
| **Mudar leitura de `.SRT`/`.VTT`/`.ASS` ou parâmetros do Whisper IA** | [`desktop_app/VLibrasAdaptor.cs`](../desktop_app/VLibrasAdaptor.cs) *(classe `SubtitleParser`)* | [`util/subtitle_io.py`](../util/subtitle_io.py) *(função `transcribe_media_local_whisper`)* |
| **Ver a lista completa dos 22.498 sinais 3D disponíveis** | [`local_cache/vlibras_signs.txt`](../local_cache/vlibras_signs.txt) | [`local_cache/vlibras_signs.txt`](../local_cache/vlibras_signs.txt) |

---

## 2. Como Recompilar o `VLibras_Adaptor.exe` em 1 Segundo (Sem Visual Studio!)

Todo Windows 10 e Windows 11 já vem de fábrica com o compilador C# nativo (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`).

1. Abra o arquivo [`desktop_app/VLibrasAdaptor.cs`](../desktop_app/VLibrasAdaptor.cs) em qualquer editor de texto (Bloco de Notas, Notepad++, VS Code).
2. Faça sua alteração e salve o arquivo.
3. Dê **dois cliques** em [`desktop_app/build_windows.bat`](../desktop_app/build_windows.bat) *(ou em `INSTALAR_E_USAR_WINDOWS.bat`)*.
4. Em menos de **1 segundo**, o novo `VLibras_Adaptor.exe` estará compilado na raiz do projeto!

> [!IMPORTANT]
> **Regra de Ouro para o `csc.exe` nativo do Windows:** o compilador embutido do `.NET Framework 4.8` usa sintaxe **C# 5** (para não exigir que o usuário instale SDKs externos de 500 MB). Portanto, em `VLibrasAdaptor.cs`, use `string.Format("Olá {0}", nome)` em vez de `$"Olá {nome}"`, e `if (obj != null)` em vez de `obj?.Metodo()`.

---

## 3. 6 Receitas Práticas de Modificação (Passo a Passo)

### Receita 1 — Ensinar novas gírias, siglas ou traduções para a Glosa Libras
Suponha que nos seus vídeos apareça muito a abreviação `"pfv"` (por favor) ou `"blz"` (beleza / tudo bem).
1. Verifique em [`local_cache/vlibras_signs.txt`](../local_cache/vlibras_signs.txt) qual é o nome oficial do sinal 3D (ex.: `POR_FAVOR`, `TUDO_BEM`).
2. Em [`util/libras_gloss.py`](../util/libras_gloss.py) (no dicionário `_IRREGULAR_MAP`) e/ou em [`desktop_app/VLibrasAdaptor.cs`](../desktop_app/VLibrasAdaptor.cs) (em `_irregular`), adicione:
   ```python
   "PFV": "POR_FAVOR",
   "BLZ": "TUDO_BEM",
   ```
3. Salve e clique em `desktop_app\build_windows.bat`. Pronto!

---

### Receita 2 — Mudar a Resolução da Janela de Libras (ex.: de `480×540` para `720×720` HD)
1. Abra [`desktop_app/studio_recorder.html`](../desktop_app/studio_recorder.html) (ou [`web_local/index.html`](../web_local/index.html)).
2. Localize a tag `<canvas id="janelaCanvas" width="480" height="540"></canvas>` e troque para:
   ```html
   <canvas id="janelaCanvas" width="720" height="720"></canvas>
   ```
3. Na função `drawCompositorFrame()`, ajuste `const avatarH = capMode === "none" ? H : 600;` (altura reservada para o avatar acima da faixa de legenda).

---

### Receita 3 — Ativar Emoções / Expressões Faciais no Avatar 3D (Feliz, Surpreso, Triste...)
Na língua de sinais, as **expressões não manuais (faciais)** fazem parte da gramática! O motor Unity WebGL local em `web_local/unity/` possui um objeto interno chamado **`EmotionBridge`**.
No seu JavaScript (dentro de `studio_recorder.html` ou `web_local/index.html`), você pode disparar expressões faciais junto com qualquer fala:

```javascript
// Exemplo: se a legenda terminar com "!", aplica expressão de entusiasmo/surpresa (intensidade 1 a 3)
if (cue.text.includes("?")) {
  sendUnity("EmotionBridge", "ApplySurpriseEmotion", 2);
} else if (cue.text.includes("!")) {
  sendUnity("EmotionBridge", "ApplyHappyEmotion", 2);
} else {
  sendUnity("EmotionBridge", "ApplyDefaultEmotion", 2);
}
sendUnity("PlayerManager", "playNow", cue.gloss);
```

---

### Receita 4 — Ajustar a Qualidade de Vídeo ou Velocidade do FFmpeg
Em [`util/video_exporter.py`](../util/video_exporter.py) (`transcode_recording_to_mp4` / `merge_pip_for_vlc`) e em [`desktop_app/VLibrasAdaptor.cs`](../desktop_app/VLibrasAdaptor.cs):
- O parâmetro **`-crf 23`** controla a qualidade visual (valores menores como **`-crf 18`** geram qualidade máxima para cinema/TV; valores maiores como **`-crf 27`** deixam o arquivo `.mp4` bem menor para envio no WhatsApp).
- O parâmetro **`-preset veryfast`** equilibra velocidade em PCs fracos. Para PCs muito antigos, use `-preset ultrafast`; para compressão máxima final, use `-preset medium`.

---

### Receita 5 — Usar um Modelo Whisper Mais Preciso (PCs com mais RAM)
Por padrão, o modo automático usa o modelo **`tiny` (`INT8`, ~255 MB RAM)** para rodar rápido em qualquer notebook simples.
Se o seu computador tem **8 GB+ de RAM** e você quer pontuação e reconhecimento ainda melhores em áudios com ruído:
- No **Web Studio**: basta escolher `base` ou `small` na caixinha **"Whisper (PC Fraco)"**.
- Na **Linha de Comando**: passe `--whisper-model small`.
- No **`VLibrasAdaptor.cs`** (função `RunWhisperViaWsl`): troque `--whisper-model tiny` por `--whisper-model small`.

---

### Receita 6 — Pré-baixar um Pacote de Sinais para Laboratórios 100% Sem Internet
Quer copiar a pasta do `VLibras_Adaptor` em um *pendrive* para computadores de uma escola que **nunca têm acesso à internet**?
Basta rodar este comando Python **uma única vez** em um PC com internet passando um arquivo `.txt` ou `.srt` com as palavras desejadas:

```bash
.venv/bin/python -c "
from util.subtitle_io import SubtitleCue
from util.libras_gloss import get_gloss_compiler
from util.video_exporter import prefetch_sign_bundles

palavras = 'Olá bom dia boa tarde boa noite obrigado por favor escola aula professor aluno estudar Brasil Libras'
glosa = get_gloss_compiler().translate_to_gloss(palavras)
print(prefetch_sign_bundles([SubtitleCue(1, 0, 5, palavras, glosa)]))
"
```
Todos os arquivos `.unityfs` (~17 KB cada) ficarão gravados dentro de `local_cache/bundles/` e funcionarão offline em qualquer máquina para onde você copiar a pasta!

---

## 4. Documentação da Ponte Interna 3D do VLibras (Unity WebGL `postMessage`)

Como o motor 3D WebGL (`web_local/unity/`) possui o *hook* `preserveDrawingBuffer: true` em [`web_local/unity/index.html`](../web_local/unity/index.html), você pode controlá-lo a partir de qualquer página HTML local enviando mensagens `postMessage` para o `<iframe>`:

### Comandos Enviados para o Avatar (`iframe.contentWindow.postMessage`)
Formato: `{ type: "unity", object: "<Objeto>", method: "<Método>", params: <Valor> }`

| `object` | `method` | `params` (Exemplo) | Descrição |
| :--- | :--- | :--- | :--- |
| `PlayerManager` | `setBaseUrl` | `"http://127.0.0.1:8765/api/bundles/"` | Aponta o Unity para o cache local offline de sinais `UnityFS`. |
| `PlayerManager` | `playNow` | `"OLÁ BEM_VINDO"` | Sinaliza imediatamente uma frase em Glosa Libras. |
| `PlayerManager` | `stopAll` | *(omitir)* | Interrompe a animação atual e volta para a pose neutra. |
| `PlayerManager` | `setPauseState` | `1` (pausar) ou `0` (continuar) | Pausa ou retoma o sinal atual. |
| `PlayerManager` | `setSlider` | `1.25` *(número `0.5` a `2.0`)* | Altera a velocidade de execução dos sinais. |
| `PlayerManager` | `Change` | `"icaro"`, `"hosana"` ou `"guga"` | Troca o personagem 3D em tempo real. |
| `PlayerManager` | `setSubtitlesState` | `0` (ocultar) ou `1` (mostrar) | Liga/desliga a legenda interna do próprio Unity. |
| `EmotionBridge` | `ApplyDefaultEmotion` | `2` | Expressão facial neutra. |
| `EmotionBridge` | `ApplyHappyEmotion` | `2` | Expressão facial feliz / entusiasmada. |
| `EmotionBridge` | `ApplySadEmotion` | `2` | Expressão facial triste. |
| `EmotionBridge` | `ApplySurpriseEmotion` | `2` | Expressão facial de surpresa / pergunta. |
| `EmotionBridge` | `ApplyAngryEmotion` | `2` | Expressão facial séria / brava. |

### Eventos Recebidos do Unity (`window.addEventListener("message", ...)`)
Formato recebido: `{ type: "unity_event", event: "<NomeDoEvento>", data: <Dados> }`

- `update_progress`: progresso de carregamento do WebAssembly (`0.0` até `1.0`).
- `on_load_player`: dispara quando o cenário 3D terminou de inicializar e já aceita comandos.
- `on_playing_state_change`: informa mudanças de estado (`playing`, `paused`, `idle`).
- `counter_gloss`: array `[atual, total]` indicando qual palavra da glosa está sendo sinalizada no momento.

---

## 5. Documentação da API HTTP / REST Local (Para Integrar em Outros Sistemas)

Ao iniciar o servidor Python (`python vlibras_adaptor.py --serve --port 8765`), você pode consumi-lo a partir de qualquer linguagem (Python, Node.js, Flutter, C#, PHP):

| Método & Rota | Entrada | Retorno |
| :--- | :--- | :--- |
| `GET /api/health` | — | Status do motor e contagem dos `22498` sinais indexados. |
| `POST /api/translate-gloss` | JSON `{"text": "Bom dia, tudo bem?"}` | JSON `{"text": "...", "gloss": "BOM_DIA TUDO_BEM"}` em `< 1 ms`. |
| `GET /api/bundles/{SINAL}` | Nome do sinal (ex.: `/api/bundles/OLÁ`) | Binário `UnityFS` 3D (servido do cache em disco ou baixado 1×). |
| `POST /api/process` | `multipart/form-data` (`subtitle_file`, `video_file`, `raw_srt_text`, `whisper_model`) | Cria um `job_id`, transcreve/lê o `.SRT`, pré-cacheia os bundles 3D e devolve a lista de `cues` com timestamps e glosas. |
| `POST /api/jobs/{job_id}/render-fast` | JSON `{"bg_mode": "dark", "fps": 20, "merge_pip": true}` | Gera instantaneamente via FFmpeg o MP4 de Glosa + Vídeo PiP + `.ZIP` VLC. |
| `POST /api/jobs/{job_id}/finalize-recording` | `multipart/form-data` (`recording` WebM do canvas 3D) | Codifica o WebM 3D em `janela_libras.mp4` (`H.264 yuv420p`) e mescla no vídeo original. |
| `GET /api/source-code?file=...` | Query `file=util/libras_gloss.py` | Retorna o código-fonte aberto para exibição na UI. |

### Exemplo rápido via `curl`:
```bash
curl -X POST http://127.0.0.1:8765/api/translate-gloss \
  -H "Content-Type: application/json" \
  -d '{"text": "Olá! Seja bem-vindo à aula acessível em Libras."}'
# Resposta: {"text":"...","gloss":"OLÁ BEM_VINDO AULA ACESSÍVEL LIBRAS"}
```
