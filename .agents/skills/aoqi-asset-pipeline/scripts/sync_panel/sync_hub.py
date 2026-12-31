"""Asset Hub loopback companion. No dependencies beyond Python 3.9+."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import sys
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
import webbrowser
import xml.etree.ElementTree as ET
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1] if HERE.name == 'asset_hub' else HERE.parents[4]
HUB = ROOT / 'LocalAssets/asset_hub'
NAMES = ('ExternalData', 'LocalAssets')
HOST = '127.0.0.1:18764'
ORIGIN = 'http://' + HOST
HOME = Path.home()
SUPPORT = (Path(os.environ['LOCALAPPDATA']) if os.name == 'nt'
           else HOME / 'Library/Application Support' if sys.platform == 'darwin'
           else HOME / '.local/state')
SNAPSHOT = SUPPORT / 'Aoqi-Restart' / ('sync-' + hashlib.sha256(str(ROOT).encode()).hexdigest()[:12] + '.json')
LOCK = threading.Lock()


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def client():
    paths = [SUPPORT / 'Syncthing/config.xml', HOME / '.local/state/syncthing/config.xml',
             HOME / '.config/syncthing/config.xml']
    config = os.environ.get('AOQI_SYNCTHING_CONFIG') or next((p for p in paths if p.is_file()), None)
    key = os.environ.get('AOQI_SYNCTHING_KEY')
    if not key and config:
        key = ET.parse(config).findtext('gui/apikey')
    if not key:
        raise ValueError('找不到本机 Syncthing 配置。可设置 AOQI_SYNCTHING_CONFIG 指向 config.xml 后重启。')
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())

    def request(path, method='GET', body=None, **params):
        url = 'http://127.0.0.1:8384/rest/' + path + '?' + urllib.parse.urlencode(params)
        data = None if body is None else json.dumps(body).encode()
        req = urllib.request.Request(url, data, {'X-API-Key': key, 'Content-Type': 'application/json'}, method=method)
        with opener.open(req, timeout=90 if path == 'db/scan' else 6) as response:
            return json.loads(response.read() or b'null')
    return request


def folders(api):
    all_folders = api('config/folders')
    result = {}
    for name in NAMES:
        matches = [f for f in all_folders if Path(f['path']).expanduser().resolve() == ROOT / name]
        if len(matches) != 1:
            raise ValueError('请检查本机 Syncthing 的共享路径是否指向 ' + str(ROOT / name))
        result[name] = matches[0]
    own = api('system/status')['myID']
    peers = {d['deviceID'] for f in result.values() for d in f['devices']} - {own}
    if len(peers) != 1:
        raise ValueError('请确认两个目录只与同一台对端设备共享。')
    peer = peers.pop()
    shared = [f for f in all_folders if any(d['deviceID'] == peer for d in f['devices'])]
    if not all(f in shared for f in result.values()):
        raise ValueError('请先在 Syncthing 中将两个目录共享给同一台设备。')
    return result, peer, len(shared)


def index_entries(nodes, prefix=''):
    for node in nodes or []:
        path = prefix + node['name']
        if node['type'] == 'FILE_INFO_TYPE_DIRECTORY':
            yield from index_entries(node.get('children'), path + '/')
        else:
            yield path, [node.get('size'), node.get('modTime')]


def changes(old, new):
    rows = []
    for name in NAMES:
        before, after = old[name], new[name]
        for path in sorted(before.keys() | after.keys()):
            if before.get(path) != after.get(path):
                action = '新增' if path not in before else '删除' if path not in after else '修改'
                rows.append([name, path, action, ''])
    return rows


def transfer_rows(api, name, fid, peer, outgoing, count):
    if not count:
        return []
    args = dict(folder=fid, perpage=500)
    if outgoing:
        args['device'] = peer
    result = []
    for page in range(1, (count + 499) // 500 + 1):
        data = api('db/remoteneed' if outgoing else 'db/need', page=page, **args)
        for group in ('files', 'progress', 'queued', 'rest'):
            for item in data.get(group) or []:
                result.append([name, item['name'], '待发送' if outgoing else '待接收',
                               '删除' if item.get('deleted') else ''])
    return result


def report(api, action):
    config, peer, count = folders(api)
    device = api('config/devices/' + peer)
    if action in ('pause', 'resume'):
        if count != 2:
            raise ValueError('这台设备还共享其他目录，请到 Syncthing 管理页操作。')
        api('config/devices/' + peer, 'PATCH', {'paused': action == 'pause'})
        device = api('config/devices/' + peer)
    if action == 'scan':
        if any(f['paused'] for f in config.values()):
            raise ValueError('文件夹已暂停，请先在管理页恢复文件夹。可使用面板的设备暂停功能保留扫描。')
        for f in config.values():
            api('db/scan', 'POST', folder=f['id'])
    online = api('system/connections')['connections'].get(peer, {}).get('connected', False) and not device['paused']
    info, queue = [], []
    for name, f in config.items():
        fid = f['id']
        if f['paused']:
            info.append(dict(name=name, state='已暂停', files=None, size=None, send=None,
                             receive=None, mode=f['type'], errors=0))
            continue
        s = api('db/status', folder=fid)
        remote = api('db/completion', folder=fid, device=peer) if online else {}
        valid = remote.get('remoteState') == 'valid'
        outgoing = remote.get('needItems') if valid else None
        incoming = s['needTotalItems']
        state = ('有错误' if s['errors'] or s.get('invalid')
                 else '扫描中' if 'scan' in s['state'] else '同步中' if s['state'] != 'idle' or incoming or outgoing
                 else '等待连接' if not online else '待确认' if not valid else '已同步')
        info.append(dict(name=name, state=state, files=s['localFiles'], size=s['localBytes'],
                         send=outgoing, receive=incoming, mode=f['type'], errors=s['errors']))
        queue.extend(transfer_rows(api, name, fid, peer, False, incoming))
        queue.extend(transfer_rows(api, name, fid, peer, True, outgoing))
    labels = {f['id']: name for name, f in config.items()}
    events = []
    for e in reversed(api('events/disk', limit=500, timeout=1) or []):
        d = e['data']
        name = labels.get(d.get('folderID') or d.get('folder'))
        if name and d.get('type') != 'dir':
            events.append([name, d['path'], {'added':'新增','modified':'修改','deleted':'删除'}.get(d['action'], d['action']),
                           '本机' if e['type'] == 'LocalChangeDetected' else '对端', e['time']])
    stable = all(row['state'] == '已同步' for row in info)
    diff, stamp = None, None
    if SNAPSHOT.exists():
        snap = json.loads(SNAPSHOT.read_text(encoding='utf-8'))
        stamp = snap['time']
    if action == 'baseline' and not stable:
        raise ValueError('请等两个目录都显示已同步后再更新快照。')
    if all(not f['paused'] for f in config.values()):
        current = {name: dict(index_entries(api('db/browse', folder=f['id']))) for name, f in config.items()}
        if action == 'baseline' or (not stamp and stable):
            SNAPSHOT.parent.mkdir(parents=True, exist_ok=True)
            stamp = int(time.time() * 1000)
            snap = dict(time=stamp, files=current)
            tmp = SNAPSHOT.with_suffix('.tmp')
            tmp.write_text(json.dumps(snap, ensure_ascii=False), encoding='utf-8')
            tmp.replace(SNAPSHOT)
        if stamp:
            diff = changes(snap['files'], current)
    return dict(peer=device.get('name') or peer[:7], paused=device['paused'], online=online,
                canPause=count == 2, stable=stable, folders=info, queue=queue, events=events, diff=diff, stamp=stamp)


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def reply(self, data, mime='application/json', code=200):
        if isinstance(data, dict):
            data = json.dumps(data, ensure_ascii=False).encode()
        self.send_response(code)
        self.send_header('Content-Type', mime + '; charset=utf-8')
        self.send_header('Cache-Control', 'no-store')
        self.send_header('X-Content-Type-Options', 'nosniff')
        self.send_header('Content-Security-Policy', "default-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; frame-ancestors 'self' file:; base-uri 'none'; form-action 'none'")
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        if self.headers.get('Host') != HOST or self.path != '/':
            return self.send_error(404)
        self.reply((HERE / 'panel.html').read_bytes(), 'text/html')

    def do_POST(self):
        if (self.headers.get('Host') != HOST or self.headers.get('Origin') != ORIGIN
                or self.headers.get('X-Aoqi') != 'hub'
                or self.path not in ('/status','/pause','/resume','/scan','/baseline')):
            return self.send_error(403)
        try:
            with LOCK:
                result = report(client(), self.path[1:])
        except urllib.error.HTTPError as e:
            return self.reply(dict(error=f'Syncthing 返回 HTTP {e.code}，请检查本机权限及共享状态。'), code=502)
        except (OSError, ET.ParseError, KeyError, json.JSONDecodeError):
            return self.reply(dict(error='无法读取同步状态。请确认 Syncthing 正在运行，管理地址为 127.0.0.1:8384。'), code=503)
        except ValueError as e:
            return self.reply(dict(error=str(e)), code=409)
        self.reply(result)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--open', action='store_true')
    options = parser.parse_args()
    try:
        server = ThreadingHTTPServer(('127.0.0.1', 18764), Handler)
    except OSError:
        if options.open:
            webbrowser.open((HUB / 'index.html').as_uri() + '#sync')
        sys.exit('Port 18764 in use. Check the running Asset Hub.')
    if options.open:
        webbrowser.open((HUB / 'index.html').as_uri() + '#sync')
    print('Aoqi Asset Hub  |  ' + ORIGIN + '  |  Ctrl+C to stop', flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
