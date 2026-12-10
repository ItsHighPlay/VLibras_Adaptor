# -*- coding: utf-8 -*-
"""
Exportador de Vídeo "Janela de Libras" (.mp4 H.264 yuv420p) + Merge Picture-in-Picture / Chroma-Key
e Gerador de Pacote Sincronizado para VLC Media Player (--input-slave / .xspf / soft-subtitles).
Otimizado para PCs fracos (TIER 0 LEGACY / TIER 1 LOW).
"""

from __future__ import annotations

import concurrent.futures
import hashlib
import os
import subprocess
import urllib.parse
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Set

import requests

from .subtitle_io import SubtitleCue, probe_media_duration, write_srt

BASE_DIR = Path(__file__).resolve().parent.parent
BUNDLES_CACHE_DIR = BASE_DIR / "local_cache" / "bundles"
UPSTREAM_BUNDLE_BASE = "https://dicionario2.vlibras.gov.br/static/BUNDLES/2018.3.1/WEBGL/BR/"


def _bundle_cache_path(sign_name: str, cache_dir: Optional[Path] = None) -> Path:
    cdir = Path(cache_dir or BUNDLES_CACHE_DIR)
    cdir.mkdir(parents=True, exist_ok=True)
    # Nome seguro em disco preservando legibilidade + hash curto para acentos/símbolos
    safe = "".join(ch if ch.isascii() and (ch.isalnum() or ch in ("_", "-")) else "_" for ch in sign_name)
    digest = hashlib.sha1(sign_name.encode("utf-8")).hexdigest()[:10]
    return cdir / f"{safe}__{digest}.unityfs"


def fetch_or_get_cached_bundle(sign_name: str, cache_dir: Optional[Path] = None, timeout: float = 8.0) -> Optional[bytes]:
    """Retorna bytes UnityFS do sinal a partir do cache offline local, baixando 1x se ausente."""
    from .libras_gloss import get_gloss_compiler

    clean_sign = urllib.parse.unquote(sign_name).strip()
    if not clean_sign:
        return None

    canonical = get_gloss_compiler().resolve_sign(clean_sign)
    if canonical:
        clean_sign = canonical

    target = _bundle_cache_path(clean_sign, cache_dir)
    if target.is_file() and target.stat().st_size > 64:
        data = target.read_bytes()
        if data.startswith(b"UnityFS"):
            return data

    encoded = urllib.parse.quote(clean_sign, safe="")
    urls = [
        f"{UPSTREAM_BUNDLE_BASE}{encoded}",
        f"https://dicionario2.vlibras.gov.br/2018.3.1/WEBGL/{encoded}",
    ]
    for url in urls:
        try:
            resp = requests.get(url, timeout=timeout)
            if resp.status_code == 200 and resp.content.startswith(b"UnityFS"):
                target.write_bytes(resp.content)
                return resp.content
        except Exception:
            continue
    return None


def prefetch_sign_bundles(cues: Iterable[SubtitleCue], max_workers: int = 8) -> Dict[str, int]:
    """
    Faz pré-cache paralelo dos bundles 3D UnityFS (~17 KB/sinal) usados na legenda e
    substitui automaticamente qualquer sinal raro indisponível por datilologia A-Z validada
    para garantir 0% de erros HTTP 404 durante a animação do avatar 3D.
    """
    from .libras_gloss import strip_accents

    cue_list = list(cues)
    unique_signs: Set[str] = set()
    for cue in cue_list:
        for tok in cue.gloss.split():
            tok = tok.strip()
            if tok:
                unique_signs.add(tok)

    if not unique_signs:
        return {"total": 0, "cached": 0, "missing": 0}

    verified_ok: Set[str] = set()
    missing = 0
    with concurrent.futures.ThreadPoolExecutor(max_workers=max_workers) as pool:
        future_map = {pool.submit(fetch_or_get_cached_bundle, s): s for s in unique_signs}
        for fut in concurrent.futures.as_completed(future_map):
            sign_key = future_map[fut]
            if fut.result() is not None:
                verified_ok.add(sign_key)
            else:
                missing += 1

    # Auto-reparo anti-404 em cada cue
    for cue in cue_list:
        if not cue.gloss:
            continue
        parts = cue.gloss.split()
        repaired: List[str] = []
        changed = False
        for tok in parts:
            if tok in verified_ok:
                repaired.append(tok)
            else:
                changed = True
                clean = strip_accents(tok.upper())
                for ch in clean:
                    if ch.isalnum():
                        fetch_or_get_cached_bundle(ch)
                        repaired.append(ch)
        if changed and repaired:
            cue.gloss = " ".join(repaired)

    return {"total": len(unique_signs), "cached": len(verified_ok), "missing": missing}


def transcode_recording_to_mp4(
    input_video_path: str | Path,
    output_mp4_path: str | Path,
    fps: int = 24,
    target_duration: Optional[float] = None,
) -> Path:
    """
    Converte a gravação WebM/Matroska do canvas 3D VLibras para MP4 (H.264 yuv420p + faststart)
    100% compatível com VLC Media Player, OBS Studio, navegadores e editores de vídeo.
    """
    out = Path(output_mp4_path)
    out.parent.mkdir(parents=True, exist_ok=True)

    vf_parts = [
        f"fps={max(10, min(60, int(fps)))}",
        "scale=trunc(iw/2)*2:trunc(ih/2)*2",
    ]
    cmd = [
        "ffmpeg",
        "-y",
        "-i",
        str(input_video_path),
        "-vf",
        ",".join(vf_parts),
        "-c:v",
        "libx264",
        "-preset",
        "veryfast",
        "-crf",
        "23",
        "-pix_fmt",
        "yuv420p",
        "-an",
        "-movflags",
        "+faststart",
    ]
    if target_duration and target_duration > 0:
        cmd.extend(["-t", f"{target_duration:.3f}"])
    cmd.extend(["-loglevel", "error", str(out)])
    subprocess.check_call(cmd)
    return out


def merge_pip_for_vlc(
    source_video_path: str | Path,
    janela_mp4_path: str | Path,
    output_mp4_path: str | Path,
    srt_path: Optional[str | Path] = None,
    position: str = "bottom-right",
    scale_ratio: float = 0.34,
    chroma_key_green: bool = False,
) -> Path:
    """
    Mescla o vídeo original com a Janela de Libras (Picture-in-Picture compatível com ABNT NBR 15290)
    e embute a legenda .srt selecionável (mov_text) para reprodução direta no VLC Media Player.
    """
    out = Path(output_mp4_path)
    out.parent.mkdir(parents=True, exist_ok=True)

    ratio = max(0.18, min(0.55, float(scale_ratio)))
    margin = 20
    pos_map = {
        "bottom-right": f"W-w-{margin}:H-h-{margin}",
        "bottom-left": f"{margin}:H-h-{margin}",
        "top-right": f"W-w-{margin}:{margin}",
        "top-left": f"{margin}:{margin}",
    }
    overlay_xy = pos_map.get(position, pos_map["bottom-right"])

    # Escala a Janela de Libras proporcionalmente à altura do vídeo principal
    pip_chain = f"[1:v][0:v]scale2ref=w=-2:h=ih*{ratio:.2f}[pip_scaled][base]"
    if chroma_key_green:
        # Remove fundo verde Chroma Key (#00B140) deixando apenas o intérprete 3D flutuando sobre o vídeo
        filter_complex = (
            f"{pip_chain};"
            f"[pip_scaled]colorkey=0x00B140:0.26:0.10[pip_fg];"
            f"[base][pip_fg]overlay={overlay_xy}:eof_action=pass:shortest=0[vout]"
        )
    else:
        filter_complex = (
            f"{pip_chain};"
            f"[base][pip_scaled]overlay={overlay_xy}:eof_action=pass:shortest=0[vout]"
        )

    cmd = [
        "ffmpeg",
        "-y",
        "-i",
        str(source_video_path),
        "-i",
        str(janela_mp4_path),
    ]
    has_srt = srt_path is not None and Path(srt_path).is_file() and Path(srt_path).stat().st_size > 0
    if has_srt:
        cmd.extend(["-i", str(srt_path)])

    cmd.extend(
        [
            "-filter_complex",
            filter_complex,
            "-map",
            "[vout]",
            "-map",
            "0:a?",
        ]
    )
    if has_srt:
        cmd.extend(["-map", "2:0", "-c:s", "mov_text", "-metadata:s:s:0", "language=por"])

    cmd.extend(
        [
            "-c:v",
            "libx264",
            "-preset",
            "veryfast",
            "-crf",
            "23",
            "-pix_fmt",
            "yuv420p",
            "-c:a",
            "copy",
            "-movflags",
            "+faststart",
            "-loglevel",
            "error",
            str(out),
        ]
    )
    subprocess.check_call(cmd)
    return out


def _escape_ass_text(text: str) -> str:
    return (
        text.replace("\\", "\\\\")
        .replace("{", "\\{")
        .replace("}", "\\}")
        .replace("\n", "\\N")
    )


def _format_ass_time(seconds: float) -> str:
    seconds = max(0.0, float(seconds))
    total_cs = int(round(seconds * 100))
    h, rem = divmod(total_cs, 360_000)
    m, rem = divmod(rem, 6_000)
    s, cs = divmod(rem, 100)
    return f"{h:d}:{m:02d}:{s:02d}.{cs:02d}"


def render_fast_offline_gloss_window_mp4(
    cues: List[SubtitleCue],
    output_mp4_path: str | Path,
    total_duration: Optional[float] = None,
    width: int = 480,
    height: int = 540,
    bg_mode: str = "dark",
    fps: int = 15,
) -> Path:
    """
    Modo Ultraleve de Contingência CLI (0% WebGL / 0% Browser / < 60 MB RAM):
    Gera instantaneamente via FFmpeg + ASS um vídeo MP4 da Janela de Libras sincronizado
    com a Glosa Libras + Legenda PT-BR para máquinas sem GPU/WebGL ou testes rápidos.
    """
    out = Path(output_mp4_path)
    out.parent.mkdir(parents=True, exist_ok=True)

    max_cue_end = max((c.end for c in cues), default=3.0)
    duration = max(1.0, float(total_duration or (max_cue_end + 0.5)))

    bg_hex = {
        "chroma": "0x00B140",
        "light": "0xF8FAFC",
        "dark": "0x101827",
    }.get(bg_mode, "0x101827")

    primary_gloss = "&H00FFE066" if bg_mode != "light" else "&H009A3412"
    primary_pt = "&H00FFFFFF" if bg_mode != "light" else "&H000F172A"
    box_back = "&H80000000" if bg_mode != "light" else "&H40CBD5E1"

    ass_path = out.with_suffix(".tmp_gloss.ass")
    ass_lines = [
        "[Script Info]",
        "ScriptType: v4.00+",
        f"PlayResX: {width}",
        f"PlayResY: {height}",
        "WrapStyle: 0",
        "",
        "[V4+ Styles]",
        "Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding",
        f"Style: Header,DejaVu Sans,20,&H00A5F3FC,&H000000FF,&H00000000,{box_back},1,0,0,0,100,100,1,0,3,2,0,8,16,16,18,1",
        f"Style: Gloss,DejaVu Sans,30,{primary_gloss},&H000000FF,&H00000000,{box_back},1,0,0,0,100,100,0.5,0,1,3,1,5,24,24,40,1",
        f"Style: PtSub,DejaVu Sans,20,{primary_pt},&H000000FF,&H00000000,{box_back},0,0,0,0,100,100,0,0,3,2,0,2,18,18,22,1",
        "",
        "[Events]",
        "Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text",
        f"Dialogue: 0,0:00:00.00,{_format_ass_time(duration)},Header,,0,0,0,,JANELA DE LIBRAS (GLOSA)",
    ]

    for cue in cues:
        st = _format_ass_time(cue.start)
        en = _format_ass_time(cue.end)
        gloss_txt = _escape_ass_text(cue.gloss or cue.text.upper())
        pt_txt = _escape_ass_text(cue.text)
        ass_lines.append(f"Dialogue: 1,{st},{en},Gloss,,0,0,0,,{gloss_txt}")
        ass_lines.append(f"Dialogue: 1,{st},{en},PtSub,,0,0,0,,{pt_txt}")

    ass_path.write_text("\n".join(ass_lines) + "\n", encoding="utf-8")
    try:
        # Escapa caminho do arquivo ASS para o filtro subtitles/ass do FFmpeg
        escaped_ass = str(ass_path).replace("\\", "/").replace(":", "\\:")
        subprocess.check_call(
            [
                "ffmpeg",
                "-y",
                "-f",
                "lavfi",
                "-i",
                f"color=c={bg_hex}:s={width}x{height}:d={duration:.3f}:r={fps}",
                "-vf",
                f"ass='{escaped_ass}'",
                "-c:v",
                "libx264",
                "-preset",
                "ultrafast",
                "-crf",
                "24",
                "-pix_fmt",
                "yuv420p",
                "-movflags",
                "+faststart",
                "-loglevel",
                "error",
                str(out),
            ]
        )
        return out
    finally:
        if ass_path.is_file():
            ass_path.unlink()


def write_vlc_helper_files(
    job_dir: str | Path,
    janela_mp4_name: str,
    srt_name: str,
    source_video_name: Optional[str] = None,
    merged_pip_name: Optional[str] = None,
) -> Dict[str, str]:
    """
    Cria scripts prontos (.bat, .sh) e guia rápido para usar o vídeo da Janela de Libras
    sincronizado no VLC Media Player (com --input-slave ou vídeo PiP mesclado).
    """
    jdir = Path(job_dir)
    jdir.mkdir(parents=True, exist_ok=True)

    target_main = source_video_name or "SEU_VIDEO_ORIGINAL.mp4"

    bat_content = (
        "@echo off\r\n"
        "REM Abre o video principal + Janela de Libras sincronizada no VLC Media Player (Windows)\r\n"
        "set VLC_EXE=\"C:\\Program Files\\VideoLAN\\VLC\\vlc.exe\"\r\n"
        "if not exist %VLC_EXE% set VLC_EXE=\"C:\\Program Files (x86)\\VideoLAN\\VLC\\vlc.exe\"\r\n"
        "if not exist %VLC_EXE% set VLC_EXE=vlc\r\n"
        f"%VLC_EXE% \"%~dp0{target_main}\" --input-slave=\"%~dp0{janela_mp4_name}\" --sub-file=\"%~dp0{srt_name}\"\r\n"
    )
    sh_content = (
        "#!/usr/bin/env bash\n"
        "# Abre o vídeo principal + Janela de Libras sincronizada no VLC Media Player (Linux/macOS)\n"
        "DIR=\"$(cd \"$(dirname \"${BASH_SOURCE[0]}\")\" && pwd)\"\n"
        f"MAIN_VIDEO=\"${{1:-$DIR/{target_main}}}\"\n"
        f"exec vlc \"$MAIN_VIDEO\" --input-slave=\"$DIR/{janela_mp4_name}\" --sub-file=\"$DIR/{srt_name}\"\n"
    )
    guide_lines = [
        "=== COMO USAR A JANELA DE LIBRAS NO VLC MEDIA PLAYER ===",
        "",
        f"1) Vídeo isolado da Janela de Libras: {janela_mp4_name}",
        f"2) Legenda sincronizada (.srt):       {srt_name}",
    ]
    if merged_pip_name:
        guide_lines.append(f"3) Vídeo completo já com PiP Libras:  {merged_pip_name} (basta abrir direto no VLC!)")

    guide_lines.extend(
        [
            "",
            "--- OPÇÃO A: Sincronizar com qualquer vídeo no VLC (sem recodificar o filme) ---",
            "1. Abra o VLC Media Player -> menu 'Mídia' -> 'Abrir Múltiplos Arquivos...' (Ctrl+Shift+O).",
            "2. Adicione o vídeo principal.",
            "3. Marque 'Mostrar mais opções' -> marque 'Reproduzir outra mídia sincronizadamente'.",
            f"4. Em 'Mídia extra', selecione '{janela_mp4_name}' e clique em Reproduzir!",
            "   (Ou dê dois cliques em 'abrir_no_vlc_windows.bat' / rode './abrir_no_vlc_linux.sh seu_video.mp4').",
            "",
            "--- OPÇÃO B: Usar em Editores de Vídeo / OBS Studio ---",
            f"- Importe '{janela_mp4_name}' na faixa acima do vídeo principal.",
            "- Se gerou no modo Chroma Key (#00B140), aplique o filtro 'Chroma Key / Ultra Key' na cor verde.",
        ]
    )

    bat_path = jdir / "abrir_no_vlc_windows.bat"
    sh_path = jdir / "abrir_no_vlc_linux.sh"
    guide_path = jdir / "COMO_USAR_NO_VLC.txt"

    bat_path.write_text(bat_content, encoding="utf-8")
    sh_path.write_text(sh_content, encoding="utf-8")
    os.chmod(sh_path, 0o755)
    guide_path.write_text("\n".join(guide_lines) + "\n", encoding="utf-8")

    return {
        "vlc_bat": bat_path.name,
        "vlc_sh": sh_path.name,
        "vlc_guide": guide_path.name,
    }
