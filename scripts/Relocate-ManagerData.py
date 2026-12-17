"""One-time copy of the former F: management state to the E: application folder.
No resource directories are moved and nothing is deleted by this script.
"""
import ctypes, json, shutil, sqlite3
from pathlib import Path

OLD = Path(r'F:\admin\env')
HOME = Path(__file__).resolve().parent.parent
REG = HOME/'data/registry'
REG.mkdir(parents=True, exist_ok=True)
MAPPING = {str(OLD/'manager/cli'): str(HOME/'app/cli'), str(OLD/'manager/desktop'): str(HOME/'app/desktop'),
           str(OLD/'manager/scripts'): str(HOME/'scripts'), str(OLD/'registry'): str(REG),
           str(OLD/'reports'): str(HOME/'reports'), str(OLD/'logs'): str(HOME/'logs'),
           str(OLD/'skills'): str(HOME/'skills')}

def replace(text):
    for before, after in MAPPING.items():
        text = text.replace(before, after).replace(before.replace('\\', '/'), after.replace('\\', '/'))
    return text

def rewrite(value):
    if isinstance(value, str): return replace(value)
    if isinstance(value, list): return [rewrite(v) for v in value]
    if isinstance(value, dict): return {k: rewrite(v) for k,v in value.items()}
    return value

def copy_dir(source, target, exclude=()):
    target.mkdir(parents=True, exist_ok=True)
    for path in source.iterdir():
        if path.name in exclude: continue
        dest = target/path.name
        if path.is_junction() or path.is_symlink(): raise RuntimeError(f'Unexpected management link: {path}')
        if path.is_dir(): copy_dir(path,dest)
        elif dest.exists():
            if path.read_bytes() != dest.read_bytes(): raise RuntimeError(f'Conflicting existing file: {dest}')
        else: shutil.copy2(path,dest)

if (REG/'relocation-complete.json').exists(): raise SystemExit('Relocation already completed; not overwriting current database')
# Exclusive Win32 open respects the same operation.lock used by the .NET core.
k=ctypes.WinDLL('kernel32',use_last_error=True)
k.CreateFileW.argtypes=[ctypes.c_wchar_p,ctypes.c_uint32,ctypes.c_uint32,ctypes.c_void_p,ctypes.c_uint32,ctypes.c_uint32,ctypes.c_void_p]
k.CreateFileW.restype=ctypes.c_void_p
k.CloseHandle.argtypes=[ctypes.c_void_p]
handle=k.CreateFileW(str(OLD/'registry/operation.lock'),0xC0000000,0,None,4,0x80,None)
if handle == ctypes.c_void_p(-1).value: raise ctypes.WinError(ctypes.get_last_error())
try:
    copy_dir(OLD/'registry',REG,{'environments.db','environments.db-wal','environments.db-shm','operation.lock'})
    for folder in ['reports','logs']: copy_dir(OLD/folder, HOME/folder)
    source=sqlite3.connect(OLD/'registry/environments.db')
    before=source.execute('select kind,count(*) from records group by kind').fetchall()
    backup=HOME/'data/relocation-original.db'
    with sqlite3.connect(backup) as saved: source.backup(saved)
    target=sqlite3.connect(REG/'environments.db')
    source.backup(target)
    changed=0
    for kind,ident,text in target.execute('select kind,id,json from records').fetchall():
        obj=json.loads(text); updated=rewrite(obj)
        if updated != obj:
            target.execute('update records set json=? where kind=? and id=?',(json.dumps(updated,ensure_ascii=False),kind,ident));changed+=1
    target.execute("update meta set value=value+1 where key='revision'")
    target.commit()
    assert before==target.execute('select kind,count(*) from records group by kind').fetchall()
    assert target.execute('pragma integrity_check').fetchone()[0]=='ok'
    launchers=[]
    for (text,) in target.execute("select json from records where kind='binding'"):
        project=Path(json.loads(text)['project'])
        path=project/'.dev-env.ps1'
        if path.exists():
            content=path.read_text(encoding='utf-8-sig'); updated=replace(content)
            if content!=updated: path.write_text(updated,encoding='utf-8-sig');launchers.append(str(path))
        path=project/'.dev-env.local.json'
        if path.exists():
            obj=json.loads(path.read_text(encoding='utf-8-sig'));obj['managerHome']=str(HOME);obj['cli']=str(HOME/'app/cli/envctl.exe')
            path.write_text(json.dumps(rewrite(obj),ensure_ascii=False,indent=2),encoding='utf-8')
    # Catalog and recipes are manager-owned; logs remain historical evidence.
    for path in REG.glob('*.json'):
        try:
            obj=json.loads(path.read_text(encoding='utf-8-sig'));updated=rewrite(obj)
            if obj!=updated: path.write_text(json.dumps(updated,ensure_ascii=False,indent=2),encoding='utf-8')
        except ValueError: pass
    target.close();source.close()
    report={'source':str(OLD),'home':str(HOME),'records':dict(before),'updatedRecords':changed,'updatedLaunchers':launchers,'backup':str(backup)}
    (REG/'relocation-complete.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
    print(json.dumps({'records':dict(before),'updatedRecords':changed,'updatedLaunchers':len(launchers)},ensure_ascii=False))
finally: k.CloseHandle(handle)
