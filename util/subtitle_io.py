# -*- coding: utf-8 -*-
"""
Leitura/Escrita universal de legendas (.srt, .vtt, .ass/.ssa, .txt) +
Transcrição Offline para PCs fracos via faster-whisper (CTranslate2 INT8 + Silero VAD).
"""

from __future__ import annotations

import os
import re
import subprocess
import tempfile
from dataclasses import asdict, dataclass
from pathlib import Path
from typing import Any, Callable, Dict, List, Optional

from .libras_gloss import LibrasGlossCompiler, get_gloss_compiler


@dataclass
class SubtitleCue:
    index: int
    start: float
    end: float
    text: str
    gloss: str = ""

    @property
    def duration(self) -> float:
        return max(0.1, self.end - self.start)

    def to_dict(self) -> Dict[str, Any]:
        return asdict(self)


_SRT_VTT_TIME_RE = re.compile(
    r"(?:(?P<h>\d{1,2}):)?(?P<m>\d{2}):(?P<s>\d{2})[,.](?P<ms>\d{1,3})"
)
_TAG_STRIP_RE = re.compile(
    r"</?(?:i|b|u|s|font|span|br|p|div|c|ruby|rt|v|lang)\b[^>]*>|\{\\[^}]+\}",
    re.IGNORECASE,
)


def parse_timestamp(ts: str) -> float:
    m = _SRT_VTT_TIME_RE.search(ts.strip())
    if not m:
        raise ValueError(f"Timestamp inválido: {ts!r}")
    h = int(m.group("h") or 0)
    mins = int(m.group("m"))
    secs = int(m.group("s"))
    ms_raw = m.group("ms").ljust(3, "0")[:3]
    return h * 3600.0 + mins * 60.0 + secs + int(ms_raw) / 1000.0


def format_srt_timestamp(seconds: float) -> str:
    seconds = max(0.0, float(seconds))
    total_ms = int(round(seconds * 1000))
    h, rem = divmod(total_ms, 3_600_000)
    m, rem = divmod(rem, 60_000)
    s, ms = divmod(rem, 1000)
    return f"{h:02d}:{m:02d}:{s:02d},{ms:03d}"


def clean_subtitle_text(raw: str) -> str:
    txt = _TAG_STRIP_RE.sub("", raw)
    txt = txt.replace("\\N", " ").replace("\\n", " ")
    txt = re.sub(r"\s+", " ", txt).strip()
    return txt


def parse_subtitle_content(
    content: str,
    ext: str = ".srt",
    compiler: Optional[LibrasGlossCompiler] = None,
) -> List[SubtitleCue]:
    """Lê conteúdo .srt, .vtt, .ass/.ssa ou .txt e anexa a Glosa Libras de cada trecho."""
    comp = compiler or get_gloss_compiler()
    # Remove BOM UTF-8 se presente e normaliza quebras de linha
    text = content.lstrip("\ufeff").replace("\r\n", "\n").replace("\r", "\n")
    ext_lower = ext.lower()
    cues: List[SubtitleCue] = []

    if ext_lower in (".ass", ".ssa"):
        # Formato SubStation Alpha: Dialogue: Layer,Start,End,Style,Name,MarginL,MarginR,MarginV,Effect,Text
        for line in text.split("\n"):
            if not line.startswith("Dialogue:"):
                continue
            parts = line[len("Dialogue:") :].split(",", 9)
            if len(parts) < 10:
                continue
            start_s = _parse_ass_time(parts[1])
            end_s = _parse_ass_time(parts[2])
            cleaned = clean_subtitle_text(parts[9])
            if cleaned and end_s > start_s:
                cues.append(
                    SubtitleCue(
                        index=len(cues) + 1,
                        start=round(start_s, 3),
                        end=round(end_s, 3),
                        text=cleaned,
                        gloss=comp.translate_to_gloss(cleaned),
                    )
                )
        return cues

    # Parser unificado para .srt e .vtt
    if "-->" in text:
        blocks = re.split(r"\n\s*\n", text.strip())
        for block in blocks:
            lines = [ln.strip() for ln in block.split("\n") if ln.strip()]
            if not lines or lines[0].upper().startswith(("WEBVTT", "NOTE", "STYLE", "REGION")):
                continue
            arrow_idx = next((idx for idx, ln in enumerate(lines) if "-->" in ln), -1)
            if arrow_idx == -1:
                continue
            time_line = lines[arrow_idx]
            left, right = time_line.split("-->", 1)
            right_ts = right.strip().split()[0]
            try:
                start_s = parse_timestamp(left)
                end_s = parse_timestamp(right_ts)
            except ValueError:
                continue
            body = clean_subtitle_text(" ".join(lines[arrow_idx + 1 :]))
            if body:
                if end_s <= start_s:
                    end_s = start_s + 2.0
                cues.append(
                    SubtitleCue(
                        index=len(cues) + 1,
                        start=round(start_s, 3),
                        end=round(end_s, 3),
                        text=body,
                        gloss=comp.translate_to_gloss(body),
                    )
                )
        return cues

    # Fallback para texto puro (.txt): aloca ~0.45s por palavra (mínimo 2.2s por linha)
    cursor = 0.0
    for line in text.split("\n"):
        cleaned = clean_subtitle_text(line)
        if not cleaned:
            continue
        words = max(1, len(cleaned.split()))
        dur = max(2.2, round(words * 0.55, 2))
        cues.append(
            SubtitleCue(
                index=len(cues) + 1,
                start=round(cursor, 3),
                end=round(cursor + dur, 3),
                text=cleaned,
                gloss=comp.translate_to_gloss(cleaned),
            )
        )
        cursor += dur + 0.2
    return cues


def _parse_ass_time(ts: str) -> float:
    # H:MM:SS.cs
    parts = ts.strip().split(":")
    if len(parts) != 3:
        return 0.0
    return int(parts[0]) * 3600.0 + int(parts[1]) * 60.0 + float(parts[2])


def parse_subtitle_file(path: str | Path) -> List[SubtitleCue]:
    p = Path(path)
    raw_bytes = p.read_bytes()
    for enc in ("utf-8-sig", "utf-8", "cp1252", "latin-1"):
        try:
            content = raw_bytes.decode(enc)
            break
        except UnicodeDecodeError:
            continue
    else:
        content = raw_bytes.decode("utf-8", errors="replace")
    return parse_subtitle_content(content, ext=p.suffix)


def write_srt(cues: List[SubtitleCue]) -> str:
    blocks: List[str] = []
    for idx, cue in enumerate(cues, start=1):
        blocks.append(
            f"{idx}\n{format_srt_timestamp(cue.start)} --> {format_srt_timestamp(cue.end)}\n{cue.text}"
        )
    return "\n\n".join(blocks) + ("\n" if blocks else "")


def probe_media_duration(media_path: str | Path) -> float:
    """Obtém duração exata de um vídeo/áudio via ffprobe."""
    try:
        out = subprocess.check_output(
            [
                "ffprobe",
                "-v",
                "error",
                "-show_entries",
                "format=duration",
                "-of",
                "default=noprint_wrappers=1:nokey=1",
                str(media_path),
            ],
            text=True,
            timeout=15,
        ).strip()
        return max(0.5, float(out))
    except Exception:
        return 0.0


# Cache singleton de modelos Whisper em memória para não recarregar a cada requisição
_WHISPER_MODELS: Dict[str, Any] = {}


def transcribe_media_local_whisper(
    media_path: str | Path,
    model_size: str = "tiny",
    language: Optional[str] = "pt",
    cpu_threads: int = 0,
    on_progress: Optional[Callable[[int], None]] = None,
) -> List[SubtitleCue]:
    """
    Transcreve áudio/vídeo localmente usando faster-whisper quantizado em INT8 + Silero VAD.
    Ideal para PCs fracos (TIER 0/1):
      - tiny (int8): ~75 MB disco, ~160 MB RAM
      - base (int8): ~145 MB disco, ~240 MB RAM
      - small (int8): ~465 MB disco, ~550 MB RAM
    """
    from faster_whisper import WhisperModel

    threads = cpu_threads or max(1, min(4, os.cpu_count() or 2))
    cache_dir = Path(__file__).resolve().parent.parent / "local_cache" / "whisper_models"
    cache_dir.mkdir(parents=True, exist_ok=True)

    key = f"{model_size}:int8:{threads}"
    if key not in _WHISPER_MODELS:
        _WHISPER_MODELS[key] = WhisperModel(
            model_size,
            device="cpu",
            compute_type="int8",
            cpu_threads=threads,
            download_root=str(cache_dir),
        )
    model = _WHISPER_MODELS[key]

    # Decodifica áudio mono 16kHz s16le direto em memória via pipe FFmpeg -> NumPy float32
    # (Elimina arquivo temporário .wav em disco e evita incompatibilidade PyAV 19 metadata_errors)
    import numpy as np

    pcm_bytes = subprocess.check_output(
        [
            "ffmpeg",
            "-y",
            "-i",
            str(media_path),
            "-vn",
            "-ac",
            "1",
            "-ar",
            "16000",
            "-f",
            "s16le",
            "-acodec",
            "pcm_s16le",
            "-loglevel",
            "error",
            "pipe:1",
        ]
    )
    audio_f32 = np.frombuffer(pcm_bytes, dtype=np.int16).astype(np.float32) / 32768.0
    total_dur = max(0.1, len(audio_f32) / 16000.0)

    lang_arg = None if (not language or language == "auto") else language.split("-")[0].lower()
    segments, info = model.transcribe(
        audio_f32,
        language=lang_arg,
        beam_size=2,
        vad_filter=True,
        vad_parameters={"min_silence_duration_ms": 350},
    )
    total_dur = max(0.1, getattr(info, "duration", 0.0) or total_dur)
    compiler = get_gloss_compiler()
    cues: List[SubtitleCue] = []
    for seg in segments:
        cleaned = clean_subtitle_text(seg.text)
        if not cleaned:
            continue
        cues.append(
            SubtitleCue(
                index=len(cues) + 1,
                start=round(float(seg.start), 3),
                end=round(max(float(seg.start) + 0.4, float(seg.end)), 3),
                text=cleaned,
                gloss=compiler.translate_to_gloss(cleaned),
            )
        )
        if on_progress:
            pct = min(99, int((seg.end / total_dur) * 100))
            on_progress(pct)
    if on_progress:
        on_progress(100)
    return cues
