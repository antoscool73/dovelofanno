#!/usr/bin/env python3
"""Report di lunedì, mercoledì e venerdì su Telegram: chi scarica e guarda DoveLoFanno (richiesta di Antonio, 14/12/2026).

Fonti (ognuna facoltativa: se manca la credenziale o la fonte non risponde, il report lo dice e va avanti):
- Cloudflare R2 (download.dovelofanno.it): letture riuscite (GetObject) per file dall'ultimo report, dataset GraphQL
  r2OperationsAdaptiveGroups (al massimo 31 giorni per interrogazione). Variabili CF_API_TOKEN, CF_ACCOUNT_ID, R2_BUCKET.
  Attenzione: un file grande scaricato a pezzi (Range, risposta 206) conta più letture; il report separa 200 e 206.
  Anche ~/aggiorna-V.sh dell'UN62 scarica da qui l'immagine docker-amd64: una lettura per versione è di Antonio.
- Docker Hub: pull totali (differenza dall'ultimo report) e ultimo pull per tag. Tanti tag tirati nello stesso
  secondo = robot (scanner o mirror), non persone.
- ghcr.io: «Total downloads» letto dalla pagina del pacchetto (GitHub non lo dà via API per i container).
- GitHub: visite, persone diverse, provenienze, pagine viste (token GH_TRAFFIC_TOKEN, serve accesso in scrittura al
  repository: il GITHUB_TOKEN delle Actions non ha il permesso), stelle, fork, download delle release (GITHUB_TOKEN).
  I clone non si riportano: quasi tutti vengono dalla CI.
- GitHub Sponsors: se il profilo è approvato, quanti sponsor e quanto al mese (GraphQL, token GH_TRAFFIC_TOKEN, che
  deve essere di Antonio). Finché non è approvato lo dice: all'approvazione il ramo «sostieni» va portato su main.
  Il registro delle donazioni resta quello privato (Registro donazioni DoveLoFanno.xlsx): questo è solo un avviso.
- Visite al sito (Cloudflare Web Analytics, senza cookie): dataset rumPageloadEventsAdaptiveGroups, variabile
  CF_SITE_TAG (il «site tag» della dashboard, non il token del beacon). Stesso CF_API_TOKEN di R2.

Lo stato tra un report e l'altro sta in <stato>/ultimo.json, ogni report si aggiunge a <stato>/storico.jsonl
(GitHub tiene il traffico solo 14 giorni: lo storico resta). Il workflow tiene la cartella nel ramo «statistiche».

Uso: python tools/report-stats.py --state <cartella> [--no-send]
Con --no-send stampa il messaggio invece di mandarlo (TELEGRAM_BOT_TOKEN e TELEGRAM_CHAT_ID non servono).
"""
import argparse
import datetime as dt
import html
import json
import os
import re
import sys
import urllib.error
import urllib.request
from pathlib import Path

REPO = os.environ.get('GITHUB_REPOSITORY', 'antoscool73/dovelofanno')
DOCKER_REPO = os.environ.get('DOCKERHUB_IMAGE', 'antoscool73/dovelofanno')
GHCR_PAGE = f'https://github.com/{REPO}/pkgs/container/dovelofanno'
MAX_RANGE = dt.timedelta(days=30)          # R2: massimo 31 giorni per interrogazione
FIRST_RANGE = dt.timedelta(days=7)         # primo report: ultima settimana
UA = 'dovelofanno-report'
try:
    from zoneinfo import ZoneInfo
    ROME = ZoneInfo('Europe/Rome')
except Exception:                          # Windows senza tzdata: ora solare
    ROME = dt.timezone(dt.timedelta(hours=1))


def local(t):
    if isinstance(t, str):
        t = dt.datetime.fromisoformat(t[:19] + '+00:00')
    return t.astimezone(ROME).strftime('%d/%m %H:%M')


def http(url, data=None, headers=None, timeout=30):
    req = urllib.request.Request(url, data=data, headers={'User-Agent': UA, **(headers or {})})
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.read().decode('utf-8')


def http_json(url, data=None, headers=None):
    return json.loads(http(url, data, headers))


def gh(path, token):
    h = {'Accept': 'application/vnd.github+json', 'X-GitHub-Api-Version': '2022-11-28'}
    if token:
        h['Authorization'] = f'Bearer {token}'
    return http_json(f'https://api.github.com/repos/{REPO}{path}', headers=h)


def iso(t):
    return t.strftime('%Y-%m-%dT%H:%M:%SZ')


# --- fonti -----------------------------------------------------------------------------------------------------------

R2_QUERY = '''
query ($acc: string!, $from: Time!, $to: Time!, $bucket: string!) {
  viewer {
    accounts(filter: {accountTag: $acc}) {
      r2OperationsAdaptiveGroups(limit: 2000, filter: {datetime_geq: $from, datetime_leq: $to,
                                 bucketName: $bucket, actionType: "GetObject"}) {
        sum { requests }
        dimensions { objectName responseStatusCode }
      }
    }
  }
}'''


def r2_reads(since, until):
    token, acc, bucket = (os.environ.get(k) for k in ('CF_API_TOKEN', 'CF_ACCOUNT_ID', 'R2_BUCKET'))
    if not (token and acc and bucket):
        raise RuntimeError('mancano CF_API_TOKEN, CF_ACCOUNT_ID o R2_BUCKET')
    data = cf_graphql(R2_QUERY, {'acc': acc, 'from': iso(since), 'to': iso(until), 'bucket': bucket})
    files = {}
    for g in data['r2OperationsAdaptiveGroups']:
        name, code = g['dimensions']['objectName'], g['dimensions']['responseStatusCode']
        f = files.setdefault(name, {'full': 0, 'partial': 0})
        if code == 200:
            f['full'] += g['sum']['requests']
        elif code == 206:
            f['partial'] += g['sum']['requests']
    return {k: v for k, v in files.items() if v['full'] or v['partial']}


RUM_QUERY = '''
query ($acc: string!, $from: Time!, $to: Time!, $site: string!) {
  viewer {
    accounts(filter: {accountTag: $acc}) {
      rumPageloadEventsAdaptiveGroups(limit: 200, filter: {datetime_geq: $from, datetime_leq: $to, siteTag: $site},
                                      orderBy: [count_DESC]) {
        count
        sum { visits }
        dimensions { requestPath }
      }
    }
  }
}'''


def cf_graphql(query, variables):
    token = os.environ.get('CF_API_TOKEN')
    body = json.dumps({'query': query, 'variables': variables}).encode()
    res = http_json('https://api.cloudflare.com/client/v4/graphql', body,
                    {'Authorization': f'Bearer {token}', 'Content-Type': 'application/json'})
    if res.get('errors'):
        raise RuntimeError('; '.join(e.get('message', str(e)) for e in res['errors']))
    return res['data']['viewer']['accounts'][0]


def site_visits(since, until):
    acc, site = os.environ.get('CF_ACCOUNT_ID'), os.environ.get('CF_SITE_TAG')
    if not (os.environ.get('CF_API_TOKEN') and acc and site):
        raise RuntimeError('mancano CF_API_TOKEN, CF_ACCOUNT_ID o CF_SITE_TAG')
    groups = cf_graphql(RUM_QUERY, {'acc': acc, 'from': iso(since), 'to': iso(until), 'site': site})
    groups = groups['rumPageloadEventsAdaptiveGroups']
    return {'pageviews': sum(g['count'] for g in groups), 'visits': sum(g['sum']['visits'] for g in groups),
            'paths': [[g['dimensions']['requestPath'], g['count']] for g in groups[:8]]}


SPONSORS_QUERY = '''query { viewer { hasSponsorsListing
  sponsorshipsAsMaintainer(first: 100, includePrivate: true, activeOnly: true) {
    totalCount nodes { createdAt tier { monthlyPriceInDollars isOneTime } } } } }'''


def sponsors(token):
    if not token:
        raise RuntimeError('manca GH_TRAFFIC_TOKEN')
    res = json.loads(http('https://api.github.com/graphql', json.dumps({'query': SPONSORS_QUERY}).encode(),
                          {'Authorization': f'Bearer {token}', 'Content-Type': 'application/json'}))
    if res.get('errors'):
        raise RuntimeError('; '.join(e.get('message', str(e)) for e in res['errors']))
    v = res['data']['viewer']
    nodes = v['sponsorshipsAsMaintainer']['nodes']
    return {'listing': v['hasSponsorsListing'], 'count': v['sponsorshipsAsMaintainer']['totalCount'],
            'monthly': sum(n['tier']['monthlyPriceInDollars'] for n in nodes if n['tier'] and not n['tier']['isOneTime']),
            'created': sorted(n['createdAt'] for n in nodes)}


def dockerhub():
    info = http_json(f'https://hub.docker.com/v2/repositories/{DOCKER_REPO}/')
    tags = http_json(f'https://hub.docker.com/v2/repositories/{DOCKER_REPO}/tags?page_size=50')['results']
    return {'pulls': info.get('pull_count'), 'stars': info.get('star_count'),
            'tags': {t['name']: t.get('tag_last_pulled') for t in tags}}


def ghcr():
    page = http(GHCR_PAGE)
    m = re.search(r'Total downloads.{0,400}?title="(\d+)"', page, re.S)
    if not m:
        raise RuntimeError('numero non trovato nella pagina del pacchetto')
    return int(m[1])


def github(traffic_token, token):
    repo = gh('', token)
    rel = gh('/releases?per_page=100', token)
    out = {'stars': repo['stargazers_count'], 'forks': repo['forks_count'],
           'release_downloads': {a['name']: a['download_count'] for r in rel for a in r['assets']}}
    if traffic_token:
        views = gh('/traffic/views?per=day', traffic_token)
        out['views'] = {v['timestamp'][:10]: [v['count'], v['uniques']] for v in views['views']}
        out['referrers'] = [[r['referrer'], r['count'], r['uniques']] for r in gh('/traffic/popular/referrers', traffic_token)]
        out['paths'] = [[p['path'], p['count'], p['uniques']] for p in gh('/traffic/popular/paths', traffic_token)]
    return out


# --- messaggio -------------------------------------------------------------------------------------------------------

def kind(name):
    n = name.rsplit('/', 1)[-1]
    if n.endswith('-setup.exe'):
        return 'Windows'
    if '-docker-' in n:
        return 'Docker ' + n.split('-docker-')[1].split('.')[0]
    if n.endswith('-sorgenti.zip'):
        return 'sorgenti'
    if name.startswith('media/'):
        return 'video sito'
    return None


def delta(new, old):
    if new is None or old is None:
        return ''
    d = new - old
    return f' (+{d})' if d > 0 else ' (=)' if d == 0 else f' ({d})'


def build(now, since, cur, old, errors):
    e = html.escape
    lines = [f'📊 <b>DoveLoFanno</b> — report del {local(now)}', f'<i>dal {local(since)}</i>', '']

    sv = cur.get('site')
    if sv is not None:
        lines.append(f'<b>Sito</b>: {sv["visits"]} visite, {sv["pageviews"]} pagine viste')
        if sv['paths']:
            lines.append('  ' + e(', '.join(f'{p} {c}' for p, c in sv['paths'][:5])))
        lines.append('')

    r2 = cur.get('r2')
    lines.append('<b>Download da dovelofanno.it</b>')
    if r2 is None:
        lines.append('  non disponibile')
    else:
        main = {k: v for k, v in r2.items() if kind(k) and kind(k) != 'video sito'}
        if not main:
            lines.append('  nessuno')
        for name, v in sorted(main.items(), key=lambda kv: -kv[1]['full']):
            extra = f' + {v["partial"]} a pezzi' if v['partial'] else ''
            lines.append(f'  {kind(name)} {e(name.split("/")[0])}: <b>{v["full"]}</b>{extra}')
        videos = sum(v['full'] + v['partial'] for k, v in r2.items() if kind(k) == 'video sito')
        if videos:
            lines.append(f'  video della home: {videos} letture')
    lines.append('')

    dh, odh = cur.get('dockerhub'), old.get('dockerhub') or {}
    if dh:
        lines.append(f'<b>Docker Hub</b>: {dh["pulls"]} pull{delta(dh["pulls"], odh.get("pulls"))}')
        recent = {}
        for tag, t in dh['tags'].items():
            if t and t > iso(since):
                recent.setdefault(t[:16], []).append(tag)      # stesso minuto = stessa richiesta
        for t, tags in sorted(recent.items()):
            # più versioni X.Y.Z diverse nello stesso minuto: nessuno installa quattro versioni insieme
            who = ' ← robot' if len([x for x in tags if x.count('.') == 2]) >= 2 else ''
            lines.append(f'  {local(t + ":00")}: {e(", ".join(sorted(tags)))}{who}')
    if cur.get('ghcr') is not None:
        lines.append(f'<b>ghcr.io</b>: {cur["ghcr"]} download{delta(cur["ghcr"], old.get("ghcr"))}')
    lines.append('')

    g, og = cur.get('github'), old.get('github') or {}
    if g:
        lines.append(f'<b>GitHub</b>: ⭐ {g["stars"]}{delta(g["stars"], og.get("stars"))}, '
                     f'fork {g["forks"]}{delta(g["forks"], og.get("forks"))}')
        if 'views' in g:
            days = [d for d in g['views'] if d >= since.strftime('%Y-%m-%d')]
            cnt = sum(g['views'][d][0] for d in days)
            uniq = max([g['views'][d][1] for d in days] or [0])
            lines.append(f'  visite {cnt} (persone al giorno fino a {uniq})')
            if g['referrers']:
                lines.append('  da: ' + e(', '.join(f'{r} {c}' for r, c, _ in g['referrers'][:5])) + ' (14 gg)')
        rd, ord_ = g['release_downloads'], og.get('release_downloads') or {}
        new = sum(rd.values()) - sum(ord_.get(k, 0) for k in rd) if ord_ else None
        if new:
            lines.append(f'  download dalle release: +{new}')

    sp, osp = cur.get('sponsors'), old.get('sponsors') or {}
    if sp is not None:
        lines.append('')
        if not sp['listing']:
            lines.append('<b>Donazioni</b>: profilo GitHub Sponsors non ancora approvato')
        else:
            if not osp.get('listing'):
                lines.append('🎉 <b>GitHub Sponsors approvato</b>: portare il ramo «sostieni» su main')
            new = [c for c in sp['created'] if c > iso(since)]
            lines.append(f'<b>Donazioni</b>: {sp["count"]} sponsor attivi{delta(sp["count"], osp.get("count"))}, '
                         f'{sp["monthly"]} $ al mese' + (f', <b>{len(new)} nuovi</b>' if new else ''))

    if errors:
        lines += ['', '⚠️ ' + e('; '.join(errors))]
    return '\n'.join(lines).rstrip()


def send(text):
    token, chat = os.environ.get('TELEGRAM_BOT_TOKEN'), os.environ.get('TELEGRAM_CHAT_ID')
    if not (token and chat):
        raise SystemExit('mancano TELEGRAM_BOT_TOKEN o TELEGRAM_CHAT_ID')
    body = json.dumps({'chat_id': chat, 'text': text, 'parse_mode': 'HTML',
                       'disable_web_page_preview': True}).encode()
    try:
        http(f'https://api.telegram.org/bot{token}/sendMessage', body, {'Content-Type': 'application/json'})
    except urllib.error.HTTPError as ex:
        raise SystemExit(f'Telegram ha risposto {ex.code}: {ex.read().decode(errors="replace")[:300]}')


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--state', required=True, type=Path)
    ap.add_argument('--no-send', action='store_true')
    args = ap.parse_args()
    args.state.mkdir(parents=True, exist_ok=True)
    last_file = args.state / 'ultimo.json'
    old = json.loads(last_file.read_text(encoding='utf-8')) if last_file.exists() else {}

    now = dt.datetime.now(dt.timezone.utc).replace(microsecond=0)
    since = dt.datetime.fromisoformat(old['time'].replace('Z', '+00:00')) if old.get('time') else now - FIRST_RANGE
    since = max(since, now - MAX_RANGE)

    cur, errors = {'time': iso(now), 'since': iso(since)}, []
    traffic_token = os.environ.get('GH_TRAFFIC_TOKEN')
    sources = [('site', 'sito', lambda: site_visits(since, now)),
               ('r2', 'R2', lambda: r2_reads(since, now)),
               ('dockerhub', 'Docker Hub', dockerhub),
               ('ghcr', 'ghcr.io', ghcr),
               ('github', 'GitHub', lambda: github(traffic_token, os.environ.get('GITHUB_TOKEN'))),
               ('sponsors', 'Sponsors', lambda: sponsors(traffic_token))]
    for key, label, fn in sources:
        try:
            cur[key] = fn()
        except Exception as ex:            # una fonte che non va non ferma il report
            msg = ex.read().decode(errors='replace')[:200] if isinstance(ex, urllib.error.HTTPError) else str(ex)
            errors.append(f'{label}: {msg}')
            cur[key] = None

    text = build(now, since, cur, old, errors)
    if args.no_send:
        print(text)
    else:
        send(text)
    # i valori cumulativi non letti stavolta restano quelli vecchi, così la prossima differenza è giusta
    for key in ('dockerhub', 'ghcr', 'github', 'sponsors'):
        if cur[key] is None and key in old:
            cur[key] = old[key]
    if not args.no_send:
        last_file.write_text(json.dumps(cur, ensure_ascii=False, indent=1) + '\n', encoding='utf-8', newline='\n')
        with open(args.state / 'storico.jsonl', 'a', encoding='utf-8', newline='\n') as f:
            f.write(json.dumps(cur, ensure_ascii=False) + '\n')


if __name__ == '__main__':
    main()
