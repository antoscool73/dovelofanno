#!/usr/bin/env python3
"""Prepara il video promozionale per la home di dovelofanno.it (docs/sito.md, «Video promozionale»).

Dal file finito (per esempio l'MP4 esportato da Google Vids) fa:
  - dovelofanno-promo.mp4   H.264 + AAC, 1080p, +faststart (parte subito in streaming), per tutti i browser;
  - dovelofanno-promo.webm  VP9 + Opus, più leggero, per i browser che lo leggono;
  - site/public/img/promo.jpg  la copertina (un fotogramma a --copertina secondi, 1280x720).
Poi stampa i comandi per caricarli su R2 (cartella media/) e ricorda di mettere ready=true in site/src/data/promo.json.

Uso: python tools/promo-video.py <video> [--copertina 12] [--uscita cartella]
Serve ffmpeg nel PATH.
"""
import argparse
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent


def ffmpeg(*args):
    subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", *args], check=True)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("video", type=Path)
    ap.add_argument("--copertina", type=float, default=12.0, help="secondo del fotogramma di copertina")
    ap.add_argument("--uscita", type=Path, default=Path("promo-out"))
    a = ap.parse_args()
    out = a.uscita
    out.mkdir(parents=True, exist_ok=True)
    scale = "scale='min(1920,iw)':-2"
    mp4, webm = out / "dovelofanno-promo.mp4", out / "dovelofanno-promo.webm"
    ffmpeg("-i", str(a.video), "-vf", scale, "-c:v", "libx264", "-preset", "slow", "-crf", "22", "-pix_fmt", "yuv420p",
           "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", str(mp4))
    ffmpeg("-i", str(a.video), "-vf", scale, "-c:v", "libvpx-vp9", "-crf", "33", "-b:v", "0", "-row-mt", "1",
           "-c:a", "libopus", "-b:a", "128k", str(webm))
    poster = ROOT / "site" / "public" / "img" / "promo.jpg"
    ffmpeg("-ss", str(a.copertina), "-i", str(a.video), "-frames:v", "1", "-vf", "scale=1280:720", "-q:v", "4", str(poster))
    probe = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "json", str(mp4)],
                           capture_output=True, text=True, check=True)
    secs = round(float(json.loads(probe.stdout)["format"]["duration"]))
    for f in (mp4, webm, poster):
        print(f"{f}  {f.stat().st_size / 1e6:.1f} MB")
    print(f"\nDurata: {secs // 60}:{secs % 60:02d}")
    print("\nCaricamento su R2 (bucket dei download, cartella media/), per esempio con wrangler:")
    for f in (mp4, webm):
        ctype = "video/mp4" if f.suffix == ".mp4" else "video/webm"
        print(f'  npx wrangler r2 object put "<bucket>/media/{f.name}" --file "{f}" --content-type {ctype} --remote')
    print("\nPoi in site/src/data/promo.json: ready=true (e «durata» se serve), npm run build, commit.")


if __name__ == "__main__":
    main()
