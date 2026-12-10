#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
VLibras_Adaptor — Whisper Local (INT8) + VLibras 3D Widget Local + Exportador Janela de Libras (.mp4 / VLC)
Focado em PCs fracos (TIER 0 LEGACY / TIER 1 LOW) e operação 100% gratuita/local.

Modos de uso:
  1) Iniciar o Web Studio Local (Upload de .SRT ou Vídeo + Gravação 3D Avatar Ícaro/Hosana/Guga):
       .venv/bin/python vlibras_adaptor.py --serve --port 8765

  2) Linha de comando (CLI) a partir de um arquivo .SRT/.VTT existente:
       .venv/bin/python vlibras_adaptor.py --srt legenda.srt

  3) Linha de comando (CLI) transcrevendo um vídeo com Whisper Local + gerando vídeo PiP para VLC:
       .venv/bin/python vlibras_adaptor.py --video aula.mp4 --whisper-model tiny
"""

from __future__ import annotations

import argparse
import json
import os
import shutil
import time
import uuid
import zipfile
from pathlib import Path
from typing import Any, Dict, List, Optional

from fastapi import FastAPI, File, Form, HTTPException, Response, UploadFile
from fastapi.responses import FileResponse, HTMLResponse
from fastapi.staticfiles import StaticFiles
from pydantic import BaseModel

from util.libras_gloss import get_gloss_compiler
from util.subtitle_io import (
    SubtitleCue,
    parse_subtitle_content,
    parse_subtitle_file,
    probe_media_duration,
    transcribe_media_local_whisper,
    write_srt,
)
from util.video_exporter import (
    fetch_or_get_cached_bundle,
    merge_pip_for_vlc,
    prefetch_sign_bundles,
    render_fast_offline_gloss_window_mp4,
    transcode_recording_to_mp4,
    write_vlc_helper_files,
)

BASE_DIR = Path(__file__).resolve().parent
WEB_DIR = BASE_DIR / "web_local"
UNITY_DIR = WEB_DIR / "unity"
JOBS_DIR = BASE_DIR / "output_local"
JOBS_DIR.mkdir(parents=True, exist_ok=True)

app = FastAPI(
    title="VLibras_Adaptor — Whisper INT8 + VLibras 3D Janela de Libras",
    version="2.0.0-local",
)

if UNITY_DIR.is_dir():
    app.mount("/unity", StaticFiles(directory=str(UNITY_DIR)), name="unity")


class GlossRequest(BaseModel):
    text: str


class FastRenderRequest(BaseModel):
    bg_mode: str = "dark"
    fps: int = 15
    merge_pip: bool = True
    pip_position: str = "bottom-right"
    pip_scale: float = 0.34
    cues: Optional[List[Dict[str, Any]]] = None


def _job_dir(job_id: str) -> Path:
    safe_id = "".join(ch for ch in job_id if ch.isalnum() or ch in ("-", "_"))
    if not safe_id:
        raise HTTPException(status_code=400, detail="job_id inválido")
    p = JOBS_DIR / safe_id
    if not p.is_dir():
        raise HTTPException(status_code=404, detail="Projeto/Job não encontrado")
    return p


def _load_job_meta(jdir: Path) -> Dict[str, Any]:
    meta_file = jdir / "job.json"
    if not meta_file.is_file():
        raise HTTPException(status_code=404, detail="Metadados do job não encontrados")
    return json.loads(meta_file.read_text(encoding="utf-8"))


def _save_job_meta(jdir: Path, meta: Dict[str, Any]) -> None:
    (jdir / "job.json").write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")


def _build_vlc_zip(jdir: Path, files_to_pack: List[str]) -> str:
    zip_name = "pacote_janela_libras_vlc.zip"
    zip_path = jdir / zip_name
    with zipfile.ZipFile(zip_path, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        for fname in files_to_pack:
            fpath = jdir / fname
            if fpath.is_file():
                zf.write(fpath, arcname=fname)
    return zip_name


@app.get("/", response_class=HTMLResponse)
def index_page() -> HTMLResponse:
    html_file = WEB_DIR / "index.html"
    if not html_file.is_file():
        raise HTTPException(status_code=500, detail="Interface web_local/index.html não encontrada.")
    return HTMLResponse(html_file.read_text(encoding="utf-8"))


@app.get("/api/health")
def health_check() -> Dict[str, Any]:
    compiler = get_gloss_compiler()
    return {
        "status": "ok",
        "signs_indexed": len(compiler.exact_signs),
        "unity_webgl_local": (UNITY_DIR / "playerweb.wasm.code.unityweb").is_file(),
    }


_SOURCE_FILES_MAP: Dict[str, Path] = {
    "docs/GUIA_DO_USUARIO.md": BASE_DIR / "docs" / "GUIA_DO_USUARIO.md",
    "docs/GUIA_DE_MODIFICACAO.md": BASE_DIR / "docs" / "GUIA_DE_MODIFICACAO.md",
    "vlibras_adaptor.py": BASE_DIR / "vlibras_adaptor.py",
    "util/libras_gloss.py": BASE_DIR / "util" / "libras_gloss.py",
    "util/subtitle_io.py": BASE_DIR / "util" / "subtitle_io.py",
    "util/video_exporter.py": BASE_DIR / "util" / "video_exporter.py",
    "desktop_app/VLibrasAdaptor.cs": BASE_DIR / "desktop_app" / "VLibrasAdaptor.cs",
    "desktop_app/studio_recorder.html": BASE_DIR / "desktop_app" / "studio_recorder.html",
    "INSTALAR_E_USAR_WINDOWS.bat": BASE_DIR / "INSTALAR_E_USAR_WINDOWS.bat",
}


@app.get("/api/source-code")
def api_get_source_code(file: str = "util/libras_gloss.py") -> Dict[str, Any]:
    target = _SOURCE_FILES_MAP.get(file)
    if target is None or not target.is_file():
        raise HTTPException(status_code=404, detail=f"Arquivo de código não listado: {file}")
    return {
        "file": file,
        "available": list(_SOURCE_FILES_MAP.keys()),
        "code": target.read_text(encoding="utf-8", errors="replace"),
    }


@app.post("/api/translate-gloss")
def api_translate_gloss(req: GlossRequest) -> Dict[str, str]:
    compiler = get_gloss_compiler()
    return {"text": req.text, "gloss": compiler.translate_to_gloss(req.text)}


@app.get("/api/bundles/{sign_name:path}")
def api_get_sign_bundle(sign_name: str) -> Response:
    """
    Proxy local Offline-First para os bundles 3D UnityFS (~17 KB) do VLibras.
    Serve do disco (local_cache/bundles/) em < 1 ms; se ainda não existir, baixa 1x e salva.
    """
    clean = sign_name.strip("/").split("?")[0]
    data = fetch_or_get_cached_bundle(clean)
    if data is None:
        raise HTTPException(status_code=404, detail=f"Sinal não encontrado: {clean}")
    return Response(
        content=data,
        media_type="application/octet-stream",
        headers={
            "Access-Control-Allow-Origin": "*",
            "Cache-Control": "public, max-age=31536000, immutable",
        },
    )


@app.post("/api/process")
async def api_process_input(
    subtitle_file: Optional[UploadFile] = File(default=None),
    video_file: Optional[UploadFile] = File(default=None),
    raw_srt_text: str = Form(default=""),
    whisper_model: str = Form(default="tiny"),
    language: str = Form(default="pt"),
    prefetch_bundles: bool = Form(default=True),
) -> Dict[str, Any]:
    """
    Recebe:
      - Arquivo de legenda (.srt, .vtt, .ass, .txt) OU texto colado -> 0% Whisper (instantâneo!)
      - E/OU arquivo de vídeo/áudio (.mp4, .mkv, .webm, .mp3, .wav) -> transcreve com faster-whisper INT8 se não houver legenda
    """
    t0 = time.perf_counter()
    has_sub_upload = subtitle_file is not None and bool(subtitle_file.filename)
    has_vid_upload = video_file is not None and bool(video_file.filename)
    has_raw_text = bool(raw_srt_text and raw_srt_text.strip())

    if not (has_sub_upload or has_vid_upload or has_raw_text):
        raise HTTPException(
            status_code=400,
            detail="Envie um arquivo de legenda (.srt/.vtt/.ass), um vídeo/áudio, ou cole o texto da legenda.",
        )

    job_id = time.strftime("%Y%m%d_%H%M%S") + "_" + uuid.uuid4().hex[:6]
    jdir = JOBS_DIR / job_id
    jdir.mkdir(parents=True, exist_ok=True)

    source_video_name: Optional[str] = None
    media_duration = 0.0

    if has_vid_upload and video_file is not None:
        orig_name = Path(video_file.filename or "video.mp4").name
        safe_vid = "source_" + "".join(ch if ch.isalnum() or ch in (".", "_", "-") else "_" for ch in orig_name)
        vid_path = jdir / safe_vid
        with open(vid_path, "wb") as f:
            shutil.copyfileobj(video_file.file, f)
        source_video_name = safe_vid
        media_duration = probe_media_duration(vid_path)

    cues: List[SubtitleCue] = []
    stt_mode = "subtitle_direct"

    if has_sub_upload and subtitle_file is not None:
        sub_ext = Path(subtitle_file.filename or "legenda.srt").suffix or ".srt"
        raw_bytes = await subtitle_file.read()
        sub_save = jdir / f"input_original{sub_ext}"
        sub_save.write_bytes(raw_bytes)
        cues = parse_subtitle_file(sub_save)
    elif has_raw_text:
        ext_guess = ".srt" if "-->" in raw_srt_text else ".txt"
        cues = parse_subtitle_content(raw_srt_text, ext=ext_guess)
    elif source_video_name:
        stt_mode = f"faster-whisper-{whisper_model}-int8"
        cues = transcribe_media_local_whisper(
            jdir / source_video_name,
            model_size=whisper_model,
            language=language,
        )

    if not cues:
        raise HTTPException(
            status_code=422,
            detail="Nenhuma fala ou linha de legenda pôde ser extraída do arquivo enviado.",
        )

    # Salva legenda.srt e glosa_libras.srt padronizadas
    srt_text = write_srt(cues)
    (jdir / "legenda.srt").write_text(srt_text, encoding="utf-8")

    gloss_cues = [
        SubtitleCue(index=c.index, start=c.start, end=c.end, text=c.gloss or c.text.upper(), gloss=c.gloss)
        for c in cues
    ]
    (jdir / "glosa_libras.srt").write_text(write_srt(gloss_cues), encoding="utf-8")

    max_cue_end = max((c.end for c in cues), default=3.0)
    timeline_duration = round(max(media_duration, max_cue_end + 0.4), 3)

    bundle_stats = {"total": 0, "cached": 0, "missing": 0}
    if prefetch_bundles:
        bundle_stats = prefetch_sign_bundles(cues)

    elapsed_ms = round((time.perf_counter() - t0) * 1000.0, 1)

    meta: Dict[str, Any] = {
        "job_id": job_id,
        "stt_mode": stt_mode,
        "source_video": source_video_name,
        "timeline_duration": timeline_duration,
        "cues": [c.to_dict() for c in cues],
        "bundle_stats": bundle_stats,
        "processing_ms": elapsed_ms,
        "artifacts": {
            "srt": "legenda.srt",
            "gloss_srt": "glosa_libras.srt",
        },
    }
    _save_job_meta(jdir, meta)

    return {
        **meta,
        "source_video_url": f"/api/jobs/{job_id}/media/{source_video_name}" if source_video_name else None,
        "srt_download_url": f"/api/jobs/{job_id}/download/legenda.srt",
        "gloss_srt_download_url": f"/api/jobs/{job_id}/download/glosa_libras.srt",
    }


@app.get("/api/jobs/{job_id}/media/{filename}")
def api_stream_job_media(job_id: str, filename: str) -> FileResponse:
    jdir = _job_dir(job_id)
    fpath = (jdir / Path(filename).name).resolve()
    if not str(fpath).startswith(str(jdir.resolve())) or not fpath.is_file():
        raise HTTPException(status_code=404, detail="Arquivo de mídia não encontrado")
    return FileResponse(fpath)


@app.get("/api/jobs/{job_id}/download/{filename}")
def api_download_artifact(job_id: str, filename: str) -> FileResponse:
    jdir = _job_dir(job_id)
    safe_name = Path(filename).name
    fpath = (jdir / safe_name).resolve()
    if not str(fpath).startswith(str(jdir.resolve())) or not fpath.is_file():
        raise HTTPException(status_code=404, detail="Arquivo não encontrado")
    return FileResponse(fpath, filename=safe_name, media_type="application/octet-stream")


@app.post("/api/jobs/{job_id}/finalize-recording")
async def api_finalize_recording(
    job_id: str,
    recording: UploadFile = File(...),
    fps: int = Form(default=24),
    bg_mode: str = Form(default="dark"),
    merge_pip: bool = Form(default=True),
    pip_position: str = Form(default="bottom-right"),
    pip_scale: float = Form(default=0.34),
    updated_cues_json: str = Form(default=""),
) -> Dict[str, Any]:
    """
    Recebe o WebM gravado do canvas 3D do VLibras Widget, converte para `janela_libras.mp4`
    (H.264 yuv420p compatível com VLC Media Player), opcionalmente mescla PiP no vídeo original
    e gera o pacote `.zip` pronto para VLC.
    """
    t0 = time.perf_counter()
    jdir = _job_dir(job_id)
    meta = _load_job_meta(jdir)

    if updated_cues_json.strip():
        try:
            raw_list = json.loads(updated_cues_json)
            updated_cues = [
                SubtitleCue(
                    index=int(item["index"]),
                    start=float(item["start"]),
                    end=float(item["end"]),
                    text=str(item["text"]),
                    gloss=str(item.get("gloss", "")),
                )
                for item in raw_list
            ]
            (jdir / "legenda.srt").write_text(write_srt(updated_cues), encoding="utf-8")
            meta["cues"] = [c.to_dict() for c in updated_cues]
        except Exception:
            pass

    raw_webm = jdir / "raw_vlibras_capture.webm"
    with open(raw_webm, "wb") as f:
        shutil.copyfileobj(recording.file, f)

    janela_name = "janela_libras_chromakey.mp4" if bg_mode == "chroma" else "janela_libras.mp4"
    janela_mp4 = transcode_recording_to_mp4(
        raw_webm,
        jdir / janela_name,
        fps=fps,
        target_duration=meta.get("timeline_duration"),
    )
    if raw_webm.is_file():
        raw_webm.unlink()

    merged_name: Optional[str] = None
    source_vid = meta.get("source_video")
    if merge_pip and source_vid and (jdir / source_vid).is_file():
        merged_name = "video_com_janela_libras.mp4"
        merge_pip_for_vlc(
            source_video_path=jdir / source_vid,
            janela_mp4_path=janela_mp4,
            output_mp4_path=jdir / merged_name,
            srt_path=jdir / "legenda.srt",
            position=pip_position,
            scale_ratio=pip_scale,
            chroma_key_green=(bg_mode == "chroma"),
        )

    helpers = write_vlc_helper_files(
        job_dir=jdir,
        janela_mp4_name=janela_name,
        srt_name="legenda.srt",
        source_video_name=source_vid,
        merged_pip_name=merged_name,
    )

    pack_list = [
        janela_name,
        "legenda.srt",
        "glosa_libras.srt",
        helpers["vlc_bat"],
        helpers["vlc_sh"],
        helpers["vlc_guide"],
    ]
    zip_name = _build_vlc_zip(jdir, pack_list)

    meta["artifacts"].update(
        {
            "janela_mp4": janela_name,
            "merged_pip_mp4": merged_name,
            "vlc_zip": zip_name,
            **helpers,
        }
    )
    _save_job_meta(jdir, meta)

    return {
        "job_id": job_id,
        "encode_ms": round((time.perf_counter() - t0) * 1000.0, 1),
        "janela_mp4_url": f"/api/jobs/{job_id}/download/{janela_name}",
        "janela_preview_url": f"/api/jobs/{job_id}/media/{janela_name}",
        "merged_pip_url": f"/api/jobs/{job_id}/download/{merged_name}" if merged_name else None,
        "merged_preview_url": f"/api/jobs/{job_id}/media/{merged_name}" if merged_name else None,
        "srt_url": f"/api/jobs/{job_id}/download/legenda.srt",
        "vlc_zip_url": f"/api/jobs/{job_id}/download/{zip_name}",
    }


@app.post("/api/jobs/{job_id}/render-fast")
def api_render_fast_offline(job_id: str, req: FastRenderRequest) -> Dict[str, Any]:
    """
    Modo Ultraleve Instantâneo (0% WebGL): gera `janela_libras_rapida.mp4` direto via FFmpeg
    para PCs muito antigos sem suporte a WebGL 1.0.
    """
    t0 = time.perf_counter()
    jdir = _job_dir(job_id)
    meta = _load_job_meta(jdir)

    raw_cues = req.cues if req.cues is not None else meta.get("cues", [])
    cues = [
        SubtitleCue(
            index=int(c["index"]),
            start=float(c["start"]),
            end=float(c["end"]),
            text=str(c["text"]),
            gloss=str(c.get("gloss", "")),
        )
        for c in raw_cues
    ]
    (jdir / "legenda.srt").write_text(write_srt(cues), encoding="utf-8")

    janela_name = "janela_libras_glosa.mp4"
    janela_mp4 = render_fast_offline_gloss_window_mp4(
        cues=cues,
        output_mp4_path=jdir / janela_name,
        total_duration=meta.get("timeline_duration"),
        bg_mode=req.bg_mode,
        fps=req.fps,
    )

    merged_name: Optional[str] = None
    source_vid = meta.get("source_video")
    if req.merge_pip and source_vid and (jdir / source_vid).is_file():
        merged_name = "video_com_janela_libras.mp4"
        merge_pip_for_vlc(
            source_video_path=jdir / source_vid,
            janela_mp4_path=janela_mp4,
            output_mp4_path=jdir / merged_name,
            srt_path=jdir / "legenda.srt",
            position=req.pip_position,
            scale_ratio=req.pip_scale,
            chroma_key_green=(req.bg_mode == "chroma"),
        )

    helpers = write_vlc_helper_files(
        job_dir=jdir,
        janela_mp4_name=janela_name,
        srt_name="legenda.srt",
        source_video_name=source_vid,
        merged_pip_name=merged_name,
    )
    zip_name = _build_vlc_zip(
        jdir,
        [janela_name, "legenda.srt", "glosa_libras.srt", helpers["vlc_bat"], helpers["vlc_sh"], helpers["vlc_guide"]],
    )

    return {
        "job_id": job_id,
        "encode_ms": round((time.perf_counter() - t0) * 1000.0, 1),
        "janela_mp4_url": f"/api/jobs/{job_id}/download/{janela_name}",
        "janela_preview_url": f"/api/jobs/{job_id}/media/{janela_name}",
        "merged_pip_url": f"/api/jobs/{job_id}/download/{merged_name}" if merged_name else None,
        "merged_preview_url": f"/api/jobs/{job_id}/media/{merged_name}" if merged_name else None,
        "srt_url": f"/api/jobs/{job_id}/download/legenda.srt",
        "vlc_zip_url": f"/api/jobs/{job_id}/download/{zip_name}",
    }


def run_cli_pipeline(args: argparse.Namespace) -> int:
    t0 = time.perf_counter()
    job_id = time.strftime("%Y%m%d_%H%M%S") + "_cli"
    out_dir = Path(args.output_dir).resolve() if args.output_dir else (JOBS_DIR / job_id)
    out_dir.mkdir(parents=True, exist_ok=True)

    source_vid_name: Optional[str] = None
    media_dur = 0.0
    if args.video:
        vpath = Path(args.video).resolve()
        if not vpath.is_file():
            raise FileNotFoundError(f"Vídeo não encontrado: {vpath}")
        source_vid_name = vpath.name
        dst_v = out_dir / source_vid_name
        if dst_v.resolve() != vpath:
            shutil.copy2(vpath, dst_v)
        media_dur = probe_media_duration(dst_v)

    if args.srt:
        spath = Path(args.srt).resolve()
        if not spath.is_file():
            raise FileNotFoundError(f"Legenda não encontrada: {spath}")
        print(f"[1/4] Lendo legenda '{spath.name}' e compilando Glosa Libras...")
        cues = parse_subtitle_file(spath)
    elif args.video:
        print(f"[1/4] Transcrevendo '{args.video}' localmente com faster-whisper ({args.whisper_model}, INT8)...")
        cues = transcribe_media_local_whisper(
            out_dir / source_vid_name,
            model_size=args.whisper_model,
            language=args.language,
        )
    else:
        raise ValueError("Informe --srt <arquivo.srt>, --video <video.mp4>, ou use --serve para abrir o Web Studio.")

    srt_path = out_dir / "legenda.srt"
    srt_path.write_text(write_srt(cues), encoding="utf-8")
    gloss_cues = [
        SubtitleCue(index=c.index, start=c.start, end=c.end, text=c.gloss or c.text.upper(), gloss=c.gloss)
        for c in cues
    ]
    (out_dir / "glosa_libras.srt").write_text(write_srt(gloss_cues), encoding="utf-8")

    print(f"[2/4] Fazendo pré-cache local dos bundles 3D VLibras ({len(cues)} trechos)...")
    stats = prefetch_sign_bundles(cues)
    print(f"      Sinais únicos: {stats['total']} | Em cache offline: {stats['cached']}")

    max_end = max((c.end for c in cues), default=3.0)
    total_dur = max(media_dur, max_end + 0.4)

    janela_name = "janela_libras.mp4"
    print(f"[3/4] Gerando vídeo da Janela de Libras ({janela_name}, {total_dur:.1f}s)...")
    render_fast_offline_gloss_window_mp4(
        cues=cues,
        output_mp4_path=out_dir / janela_name,
        total_duration=total_dur,
        bg_mode=args.bg,
        fps=args.fps,
    )

    merged_name: Optional[str] = None
    if source_vid_name and not args.no_merge:
        merged_name = "video_com_janela_libras.mp4"
        print(f"[4/4] Mesclando Janela de Libras PiP + faixa .srt em '{merged_name}'...")
        merge_pip_for_vlc(
            source_video_path=out_dir / source_vid_name,
            janela_mp4_path=out_dir / janela_name,
            output_mp4_path=out_dir / merged_name,
            srt_path=srt_path,
            position=args.position,
            scale_ratio=args.scale,
            chroma_key_green=(args.bg == "chroma"),
        )

    helpers = write_vlc_helper_files(
        job_dir=out_dir,
        janela_mp4_name=janela_name,
        srt_name="legenda.srt",
        source_video_name=source_vid_name,
        merged_pip_name=merged_name,
    )
    _build_vlc_zip(
        out_dir,
        [janela_name, "legenda.srt", "glosa_libras.srt", helpers["vlc_bat"], helpers["vlc_sh"], helpers["vlc_guide"]],
    )

    dt = time.perf_counter() - t0
    print(f"\n[OK] Concluído em {dt:.2f}s! Arquivos salvos em: {out_dir}")
    print(f"     - Janela de Libras (VLC): {out_dir / janela_name}")
    print(f"     - Legenda SRT:            {srt_path}")
    if merged_name:
        print(f"     - Vídeo Completo PiP:     {out_dir / merged_name}")
    print("     (Para gravar com o Avatar 3D Ícaro/Hosana/Guga do VLibras Widget, rode com --serve)")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(
        description="VLibras_Adaptor — Whisper Local INT8 + VLibras 3D Widget + Janela de Libras para VLC"
    )
    parser.add_argument("--serve", action="store_true", help="Inicia o Web Studio Local com o VLibras 3D Widget")
    parser.add_argument("--host", default="127.0.0.1", help="Host do servidor Web Studio (padrão: 127.0.0.1)")
    parser.add_argument("--port", type=int, default=8765, help="Porta do servidor Web Studio (padrão: 8765)")
    parser.add_argument("--srt", help="Caminho para um arquivo .srt / .vtt / .ass existente")
    parser.add_argument("--video", help="Caminho para um vídeo ou áudio (.mp4, .mkv, .mp3, .wav)")
    parser.add_argument(
        "--whisper-model",
        default="tiny",
        choices=["tiny", "base", "small", "medium"],
        help="Modelo faster-whisper INT8 para PCs fracos (padrão: tiny)",
    )
    parser.add_argument("--language", default="pt", help="Idioma do áudio para o Whisper (padrão: pt, ou auto)")
    parser.add_argument("--bg", default="dark", choices=["dark", "chroma", "light"], help="Fundo da Janela de Libras")
    parser.add_argument("--fps", type=int, default=20, help="FPS do vídeo da Janela de Libras (padrão: 20)")
    parser.add_argument(
        "--position",
        default="bottom-right",
        choices=["bottom-right", "bottom-left", "top-right", "top-left"],
        help="Posição da Janela de Libras no merge PiP",
    )
    parser.add_argument("--scale", type=float, default=0.34, help="Proporção de altura da Janela de Libras (0.18-0.55)")
    parser.add_argument("--no-merge", action="store_true", help="Não recodificar o vídeo principal; gerar só a Janela")
    parser.add_argument("-o", "--output-dir", help="Diretório de saída no modo CLI")

    args = parser.parse_args()

    if args.serve or (not args.srt and not args.video):
        import uvicorn

        print(f"============================================================")
        print(f" VLibras_Adaptor Studio (Whisper INT8 + VLibras 3D Widget)")
        print(f" Abra no navegador: http://{args.host}:{args.port}")
        print(f"============================================================")
        uvicorn.run(app, host=args.host, port=args.port, log_level="info")
        return 0

    return run_cli_pipeline(args)


if __name__ == "__main__":
    raise SystemExit(main())
