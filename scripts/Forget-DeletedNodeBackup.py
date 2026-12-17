"""Remove only the registry record for the already deleted, verified pnpm backup."""
import datetime, json, sqlite3, uuid
from pathlib import Path
home=Path(__file__).resolve().parent.parent
evidence=json.loads((home/'reports/removed-node-backup.json').read_text(encoding='utf-8-sig'))
assert evidence['state']=='deleted'
assert evidence['resourceId']=='0ce0ef598a26f217'
assert evidence['path']==r'E:\WorkZZEdu\CADAI\Show\admin-frontend\node_modules.pnpm-backup'
assert not Path(evidence['path']).exists()
with sqlite3.connect(home/'data/registry/environments.db') as db:
    db.execute('begin immediate')
    row=db.execute("select json from records where kind='resource' and id=?",(evidence['resourceId'],)).fetchone()
    if row:
        assert json.loads(row[0])['path']==evidence['path']
        for (text,) in db.execute("select json from records where kind='binding'"):
            assert evidence['resourceId'] not in json.loads(text)['resources'].values()
        db.execute("delete from records where kind='resource' and id=?",(evidence['resourceId'],))
        stamp=datetime.datetime.now(datetime.timezone.utc).isoformat()
        ident=uuid.uuid4().hex
        operation={'id':ident,'action':'cleanup.verified-node-backup','state':'completed','started':stamp,'finished':stamp,'detail':str(home/'reports/removed-node-backup.json')}
        db.execute('insert into records values(?,?,?)',('operation',ident,json.dumps(operation,ensure_ascii=False)))
        db.execute("update meta set value=value+1 where key='revision'")
print('Deleted backup registry record reconciled')
