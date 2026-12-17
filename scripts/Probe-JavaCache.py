import sys, zipfile
from pathlib import Path
root=Path(sys.argv[1])
assert root.is_dir()
archives=list(root.rglob('*.jar'))
for archive in archives:
    with zipfile.ZipFile(archive) as z:
        assert z.testzip() is None, str(archive)
print(f'Validated {len(archives)} Java archives (ZIP CRC); cache directory: {root}')
