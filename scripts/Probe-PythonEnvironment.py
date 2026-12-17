import importlib, importlib.util, json, sys
modules = ['pydantic','fastapi','numpy','PIL','cv2','torch','paddle','scipy','fitz','sqlalchemy','httpx','mcp','pandas','PySide6']
checked=[]
for name in modules:
    if importlib.util.find_spec(name) is not None:
        importlib.import_module(name)
        checked.append(name)
assert sys.version_info >= (3, 10)
print(json.dumps({'python': sys.executable, 'version': sys.version, 'imports':checked, 'scope':'installed core library imports; not full project tests'}))
