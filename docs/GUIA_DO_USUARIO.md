# Guia Fácil do Usuário — VLibras_Adaptor

Este manual foi escrito para **qualquer pessoa** (professores, intérpretes, estudantes, produtores de vídeo e criadores de conteúdo), **sem precisar saber nada de programação**.

---

## Sumário Rápido

1. [Como Instalar em 3 Cliques (Windows e Linux)](#1-como-instalar-em-3-cliques)
2. [Os 3 Modos de Uso (Qual escolher?)](#2-os-3-modos-de-uso-qual-escolher)
3. [Como Revisar ou Ajustar Sinais na Tabela](#3-como-revisar-ou-ajustar-sinais-na-tabela)
4. [Como Usar o Vídeo Gerado no VLC Media Player](#4-como-usar-o-vídeo-gerado-no-vlc-media-player)
5. [Como Usar Fundo Transparente (Chroma Key) em Editores e OBS](#5-como-usar-fundo-transparente-chroma-key-em-editores-e-obs)
6. [Solução Rápida de Problemas (Perguntas Frequentes)](#6-solução-rápida-de-problemas-perguntas-frequentes)

---

## 1. Como Instalar em 3 Cliques

### No Windows 10 ou Windows 11
1. Na página inicial do projeto no GitHub (`https://github.com/ItsHighPlay/VLibras_Adaptor`), clique no botão verde **`<> Code`** e depois em **`Download ZIP`**.
2. Abra sua pasta de `Downloads`, clique com o **botão direito** no arquivo `.zip` baixado e escolha **`Extrair Tudo...`**.
3. Entre na pasta extraída e dê **dois cliques** em **`INSTALAR_E_USAR_WINDOWS.bat`**.

> [!TIP]
> **O que acontece automaticamente:** o instalador monta o programa `VLibras_Adaptor.exe`, verifica se você tem o componente de vídeo `FFmpeg` (baixando uma cópia portátil sozinho caso não tenha), cria o atalho **"VLibras Adaptor (Janela de Libras)"** na sua **Área de Trabalho** e já abre o programa!
> Nas próximas vezes, basta clicar direto no atalho da sua Área de Trabalho.

### No Linux (Ubuntu, Linux Mint, Debian, Fedora)
Abra o terminal dentro da pasta extraída e rode:
```bash
chmod +x INSTALAR_E_USAR_LINUX.sh
./INSTALAR_E_USAR_LINUX.sh
```
O navegador abrirá automaticamente em `http://127.0.0.1:8765` e um ícone será adicionado ao menu de aplicativos do seu sistema.

---

## 2. Os 3 Modos de Uso (Qual escolher?)

Você pode arrastar arquivos com o mouse direto para dentro da janela do programa ou usar os botões do **Bloco 1**:

| O que você tem em mãos? | O que selecionar no programa | O que o programa vai gerar |
| :--- | :--- | :--- |
| **Cenário A:** Tenho apenas um arquivo de legenda (`.srt`, `.vtt`, `.ass` ou um texto copiado) | Clique em **`📂 Escolher SRT...`** *(ou em **`📋 Colar Texto`**)* | Um vídeo **`.mp4` isolado da Janela de Libras** sincronizado com os tempos exatos da legenda (super rápido, não pesa nada no PC). |
| **Cenário B:** Tenho um **Vídeo** + a **Legenda `.SRT`** dele | Escolha o `.SRT` e escolha também o Vídeo em **`🎬 Escolher Vídeo...`** *(se os dois tiverem o mesmo nome na mesma pasta, o programa acha o vídeo sozinho!)* | **Dois vídeos `.mp4`:** 1) a Janela de Libras isolada; e 2) o **seu Vídeo Completo já com o intérprete de Libras no canto** + legenda selecionável. |
| **Cenário C:** Tenho apenas um **Vídeo/Áudio** e **NÃO** tenho legenda `.SRT` | Deixe o `.SRT` vazio e escolha apenas o vídeo em **`🎬 Escolher Vídeo...`** *(requer Python + Whisper Local instalado)* | A inteligência artificial local (**Whisper INT8**) ouve o áudio, cria o `.SRT` sozinha e em seguida gera os vídeos de Libras. |

---

## 3. Como Revisar ou Ajustar Sinais na Tabela

Assim que você carrega um `.SRT`, o **Bloco 3** mostra todas as falas lado a lado:
- **Coluna Esquerda (`Legenda Português`):** o texto falado que aparece escrito. Se você editar essa coluna, a coluna de Glosa ao lado é atualizada sozinha!
- **Coluna Direita (`Glosa VLibras`):** os sinais exatos em letras maiúsculas que o intérprete 3D (**Ícaro**, **Hosana** ou **Guga**) vai sinalizar.

### Dicas práticas para deixar a sinalização perfeita:
- **Expressões compostas usam sublinhado (`_`):** por exemplo, `BOM_DIA`, `BOA_TARDE`, `POR_FAVOR`, `BEM_VINDO`, `LÍNGUA_DE_SINAIS`.
- **Soletração (Datilologia) usa letras separadas por espaço:** se aparecer uma sigla ou nome próprio (ex.: `VLC` ou `Sionna`), escreva separado por espaços (`V L C` ou `S I O N N A`) para o avatar soletrar letra por letra em Libras!
- **Velocidade:** para vídeos com falas rápidas, mantenha a velocidade em **`1.25x (Fluida)`** ou **`1.5x (Rápida)`** no Bloco 2.

---

## 4. Como Usar o Vídeo Gerado no VLC Media Player

Ao final da conversão, clique no botão **`▶ Abrir no VLC`** dentro do próprio programa, ou use uma das duas opções abaixo a qualquer momento:

### Opção 1 — Vídeo Único já Mesclado (`<nome>_com_janela_libras.mp4`)
Se você selecionou **Vídeo + SRT**, basta abrir o arquivo `<nome>_com_janela_libras.mp4` em qualquer player (VLC, celular, TV, YouTube, WhatsApp). A Janela de Libras já estará no canto escolhido!

### Opção 2 — Sincronizar a Janela Isolada sem Recodificar um Filme Grande
Se você tem um filme longo (ex.: 2 horas) e gerou apenas a legenda `<nome>_janela_libras.mp4`:
1. Dê dois cliques no arquivo **`abrir_sincronizado_no_vlc.bat`** salvo na pasta de saída; **OU**
2. Abra o **VLC** → menu **Mídia → Abrir Múltiplos Arquivos...** (`Ctrl+Shift+O`):
   - Clique em **Adicionar...** e escolha seu filme original.
   - Marque a caixinha **Mostrar mais opções** lá embaixo.
   - Marque **Reproduzir outra mídia sincronizadamente** → clique em **Procurar...** → escolha `<nome>_janela_libras.mp4` e dê **Reproduzir**!
   - *Pronto:* ao pausar, avançar ou voltar o filme no VLC, a Janela de Libras acompanha automaticamente!

---

## 5. Como Usar Fundo Transparente (Chroma Key) em Editores e OBS

Quer que apenas o corpo do intérprete 3D apareça sobre o seu vídeo, sem aquela caixa retangular ao redor?
1. No **Bloco 2 (`Fundo da Janela`)**, selecione **`Chroma Key Verde (Avatar Transparente)`**.
2. Se você marcou a opção de juntar com o vídeo no próprio `VLibras_Adaptor`, ele **já recorta o fundo verde automaticamente** para você!
3. Se quiser levar o arquivo `<nome>_janela_libras_chromakey.mp4` para o **OBS Studio**, **CapCut**, **Premiere**, **DaVinci Resolve** ou **Kdenlive**:
   - Coloque o vídeo da Janela de Libras na faixa acima do seu vídeo principal.
   - Aplique o efeito **Chroma Key / Ultra Key** selecionando a cor verde **`#00B140`**.

---

## 6. Solução Rápida de Problemas (Perguntas Frequentes)

| O que aconteceu? | Por que ocorre? | Como resolver em segundos |
| :--- | :--- | :--- |
| **O Windows mostrou "O Windows protegeu o computador (SmartScreen)"** | Aviso padrão do Windows para programas gratuitos sem certificado pago. | Clique em **Mais informações** → **Executar assim mesmo** (ou abra pelo `INSTALAR_E_USAR_WINDOWS.bat`, que desbloqueia e compila localmente no seu PC). |
| **Acentos da legenda apareceram estranhos (`Ã©`, `Ã£`)** | O arquivo `.srt` antigo estava salvo em codificação ANSI/Windows-1252 ou UTF-8 misto. | O `VLibras_Adaptor` já detecta UTF-8 e CP1252 automaticamente; se copiar de um site, use o botão **`📋 Colar Texto`**. |
| **A janela 3D abriu, mas quero converter sem esperar o tempo real do vídeo** | A gravação 3D captura os quadros reais da animação WebGL do avatar. | Para testes rápidos de tempo (1 segundo), clique no botão laranja **`⚡ Modo Rápido Glosa (1s)`**, que gera o `.mp4` da Glosa instantaneamente sem 3D. |
| **Funciona totalmente sem internet?** | O motor 3D (`Ícaro`/`Hosana`/`Guga`) e o dicionário de 22.498 palavras já estão 100% no seu PC. Cada animação individual (~17 KB) é baixada **apenas na 1ª vez** que aquela palavra é usada e fica salva para sempre em `local_cache/bundles/`. | Após rodar um vídeo/legenda uma vez, todos os sinais daquele conteúdo funcionam **100% offline** mesmo com o Wi-Fi desligado! |
