"""Inventory physical dependencies in E:\\Work*; never follow directory links or delete."""
import collections, datetime, json, os, re, stat
from pathlib import Path

HOME = Path(__file__).resolve().parent.parent
OUT = HOME / 'reports'
OUT.mkdir(exist_ok=True)
roots = sorted(p for p in Path('E:/').iterdir() if p.is_dir() and p.name.lower().startswith('work'))
skip = {'.git', '.svn', '.hg', '__pycache__', 'obj', '.next', '.nuxt', '.turbo', '.docs',
        '.codex', '.agents', '.claude', 'datasets', 'dataset', 'checkpoints', 'weights', 'models',
        'saved', 'intermediate', 'library', 'temp'}
protected = re.compile(r'(?i)(?:^|[\\/])(?:win-unpacked|StreamingAssets|AppBuild|dist[^\\/]*|build|out|release|releases|交付包|发布包|\.stage|runtime|[^\\/]*(?:oneclick|portable|便携版)[^\\/]*)(?:[\\/]|$)')
items, errors, launchers = [], [], []
visited = 0

def link(path):
    return bool(path.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT)

def size(path):
    total, count = 0, 0
    stack = [path]
    while stack:
        current = stack.pop()
        try:
            for entry in os.scandir(current):
                try:
                    s = entry.stat(follow_symlinks=False)
                    if s.st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT: continue
                    if entry.is_dir(follow_symlinks=False): stack.append(entry.path)
                    else: total += s.st_size; count += 1
                except OSError as e: errors.append({'path': entry.path, 'error': str(e)})
        except OSError as e: errors.append({'path': str(current), 'error': str(e)})
    return total, count

for root in roots:
    stack = [root]
    while stack:
        path = stack.pop()
        try:
            visited += 1
            if link(path):
                if path.name.lower().startswith(('node_modules', '.venv', 'venv')) or str(path.resolve()).lower().startswith('f:\\admin\\env\\'):
                    items.append({'path': str(path), 'kind': 'compatibility-link', 'target': str(path.resolve()), 'bytes': 0})
                continue
            name = path.name.lower()
            kind = None
            if (path/'pyvenv.cfg').is_file(): kind = 'venv'
            elif (path/'conda-meta').is_dir(): kind = 'conda'
            elif name.startswith('node_modules'): kind = 'node_modules'
            elif (path/'node.exe').is_file(): kind = 'node-runtime'
            elif (path/'python.exe').is_file(): kind = 'python-runtime'
            elif name in {'vendor', 'third_party', 'third-party', 'thirdparty', '.pnpm-store'}: kind = 'vendor-review'
            elif name == 'packages' and ((path.parent/'packages.config').exists() or any(path.glob('*/lib/*.dll'))): kind = 'nuget-review'
            if kind:
                amount, count = size(path)
                items.append({'path': str(path), 'kind': kind, 'bytes': amount, 'files': count,
                              'protected': bool(protected.search(str(path))), 'manifest': (path.parent/'package.json').is_file() if kind == 'node_modules' else None})
                continue
            if (path/'.dev-env.ps1').is_file(): launchers.append(str(path/'.dev-env.ps1'))
            for entry in os.scandir(path):
                if entry.is_dir(follow_symlinks=False) and entry.name.lower() not in skip:
                    stack.append(Path(entry.path))
        except OSError as e: errors.append({'path': str(path), 'error': str(e)})
    print(json.dumps({'root': str(root), 'items': len(items), 'directories': visited}, ensure_ascii=False), flush=True)
report = {'when': datetime.datetime.now().astimezone().isoformat(), 'roots': list(map(str, roots)),
          'directories': visited, 'items': items, 'errors': errors, 'launchers': launchers,
          'scope': 'E:/Work*; links not traversed; VCS, model/data and Unity build caches excluded; vendor directories require project review'}
(OUT/'e-work-inventory.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps({'roots': len(roots), 'counts': dict(collections.Counter(x['kind'] for x in items)),
                  'physicalGiB': round(sum(x['bytes'] for x in items)/1024**3, 3), 'errors': len(errors)}, ensure_ascii=False))
