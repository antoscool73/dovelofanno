#!/usr/bin/env python3
"""Pulizia di Cloudflare R2 (download.dovelofanno.it): lo spazio occupato non deve mai arrivare a 10 GB.

Scelta di Antonio dell'08/12/2026: oltre i 10 GB R2 si paga (da marzo 2027 0,0185 $/GB al mese). Ogni versione occupa
circa 0,5 GB (installatore, due immagini Docker .tar.gz, sorgenti).

Cosa fa:
- cartelle di versione (`X.Y.Z/`, `X.Y.Z-beta.1/`): tiene le ultime KEEP_VERSIONS (2: quella appena uscita e la
  precedente, a cui il sito punta finché non si lancia tools/site-release.py), più quella di
  site/src/data/release.json e quelle passate con --keep. Le altre si cancellano. Chi vuole una versione vecchia
  trova i sorgenti nel rilascio GitHub e l'immagine su ghcr.io e Docker Hub.
- media/: cancella i file a cui site/src/data/promo.json non punta più, solo se caricati da più di MEDIA_GRACE_DAYS
  giorni (un video nuovo si carica prima di cambiare promo.json).
- prova-qnap/ e qualunque altra cartella: non le tocca, ma le conta.
- Alla fine, se il totale supera ALARM_BYTES (8 GB), esce con errore: il workflow fallisce e GitHub manda un'email.

Usa la AWS CLI (c'è sui runner di GitHub) con le variabili di release.yml: AWS_ACCESS_KEY_ID, AWS_SECRET_ACCESS_KEY,
R2_ENDPOINT, R2_BUCKET. --dry-run mostra cosa farebbe senza cancellare. --listing <file.json> legge l'elenco da un file
(uscita di `aws s3api list-objects-v2`) invece che da R2: serve per le prove, e implica --dry-run.
"""
import argparse
import datetime as dt
import json
import os
import re
import subprocess
import sys
from pathlib import Path

KEEP_VERSIONS = 2
MEDIA_GRACE_DAYS = 14
ALARM_BYTES = 8 * 10**9          # avviso con margine sotto i 10 GB gratuiti
FREE_BYTES = 10 * 10**9
PROTECTED_PREFIXES = ('prova-qnap/',)

VERSION_RE = re.compile(r'^(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.]+))?$')
ROOT = Path(__file__).resolve().parent.parent


def version_key(v):
    """Ordine semver: 1.0.0-beta.1 < 1.0.0; parti numeriche del suffisso confrontate come numeri."""
    m = VERSION_RE.match(v)
    major, minor, patch, pre = int(m[1]), int(m[2]), int(m[3]), m[4]
    if pre is None:
        return (major, minor, patch, 1, ())
    parts = tuple((0, int(p), '') if p.isdigit() else (1, 0, p) for p in pre.split('.'))
    return (major, minor, patch, 0, parts)


def gb(n):
    return f'{n / 10**9:.2f} GB'


def aws(*args):
    cmd = ['aws', *args, '--endpoint-url', os.environ['R2_ENDPOINT']]
    return subprocess.run(cmd, check=True, capture_output=True, text=True).stdout


def list_objects(listing):
    if listing:
        data = json.loads(Path(listing).read_text(encoding='utf-8'))
    else:
        out = aws('s3api', 'list-objects-v2', '--bucket', os.environ['R2_BUCKET'], '--output', 'json')
        data = json.loads(out) if out.strip() else {}
    return [{'key': o['Key'], 'size': int(o['Size']),
             'modified': dt.datetime.fromisoformat(o['LastModified'].replace('Z', '+00:00'))}
            for o in data.get('Contents', [])]


def site_version():
    p = ROOT / 'site' / 'src' / 'data' / 'release.json'
    try:
        return json.loads(p.read_text(encoding='utf-8'))['version']
    except (OSError, KeyError, ValueError):
        return None


def promo_keys():
    p = ROOT / 'site' / 'src' / 'data' / 'promo.json'
    try:
        data = json.loads(p.read_text(encoding='utf-8'))
    except (OSError, ValueError):
        return None
    prefix = 'https://download.dovelofanno.it/'
    return {v[len(prefix):] for v in data.values() if isinstance(v, str) and v.startswith(prefix)}


def plan(objects, keep_extra, now):
    """Restituisce (da cancellare, motivi) senza toccare niente."""
    versions = {}
    for o in objects:
        top = o['key'].split('/', 1)[0]
        if '/' in o['key'] and VERSION_RE.match(top):
            versions.setdefault(top, []).append(o)

    newest = sorted(versions, key=version_key, reverse=True)[:KEEP_VERSIONS]
    keep = set(newest) | {v for v in keep_extra if v}
    delete, notes = [], []
    for v in sorted(versions, key=version_key):
        size = sum(o['size'] for o in versions[v])
        if v in keep:
            notes.append(f'tengo     {v}/ ({gb(size)})')
        else:
            notes.append(f'cancello  {v}/ ({gb(size)})')
            delete.extend(versions[v])

    referenced = promo_keys()
    if referenced is None:
        notes.append('promo.json non leggibile: media/ non si tocca')
    else:
        for o in objects:
            if not o['key'].startswith('media/') or o['key'].endswith('/') or o['key'] in referenced:
                continue
            age = (now - o['modified']).days
            if age >= MEDIA_GRACE_DAYS:
                notes.append(f'cancello  {o["key"]} ({gb(o["size"])}, non usato dalla home, caricato {age} giorni fa)')
                delete.append(o)
            else:
                notes.append(f'tengo     {o["key"]} (non ancora in promo.json, caricato {age} giorni fa)')

    assert not any(o['key'].startswith(PROTECTED_PREFIXES) for o in delete)
    assert not any(o['key'].split('/', 1)[0] in keep for o in delete)
    return delete, notes


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument('--keep', action='append', default=[], help='versione da tenere comunque (anche più volte)')
    ap.add_argument('--dry-run', action='store_true', help='mostra cosa farebbe senza cancellare')
    ap.add_argument('--listing', help='elenco da file JSON (prove); implica --dry-run')
    args = ap.parse_args()
    dry = args.dry_run or bool(args.listing)

    if not args.listing and not all(os.environ.get(k) for k in ('AWS_ACCESS_KEY_ID', 'R2_ENDPOINT', 'R2_BUCKET')):
        print('Segreti R2_* assenti: niente pulizia')
        return 0

    objects = list_objects(args.listing)
    before = sum(o['size'] for o in objects)
    keep_extra = list(dict.fromkeys(v for v in [site_version(), *args.keep] if v))
    print(f'R2 prima della pulizia: {gb(before)} in {len(objects)} file; tengo sempre: {", ".join(v for v in keep_extra if v) or "-"}')

    delete, notes = plan(objects, keep_extra, dt.datetime.now(dt.timezone.utc))
    for n in notes:
        print('  ' + n)

    freed = sum(o['size'] for o in delete)
    if delete and not dry:
        bucket = os.environ['R2_BUCKET']
        # Un file alla volta (pochi file per versione): DeleteObjects vuole impronte che R2 e la AWS CLI non
        # sempre concordano.
        for o in delete:
            aws('s3api', 'delete-object', '--bucket', bucket, '--key', o['key'])
        objects = list_objects(None)
        after = sum(o['size'] for o in objects)
    else:
        after = before - freed

    print(f'{"Cancellerei" if dry else "Cancellati"} {len(delete)} file ({gb(freed)}). '
          f'R2 {"sarebbe" if dry else "è"} a {gb(after)} su {gb(FREE_BYTES)} gratuiti.')
    if after > ALARM_BYTES:
        print(f'::error::R2 occupa {gb(after)}, oltre la soglia di {gb(ALARM_BYTES)} (gratis fino a {gb(FREE_BYTES)}). '
              'Guardare media/ e prova-qnap/ nella dashboard di R2.')
        return 1
    return 0


if __name__ == '__main__':
    sys.exit(main())
