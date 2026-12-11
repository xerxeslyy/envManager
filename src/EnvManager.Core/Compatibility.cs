using System.Text.Json;
using System.Text.RegularExpressions;

namespace EnvManager.Core;
public static class Compatibility
{
    private const string PythonProbe = """
import sys,json,pathlib,tomllib,importlib.metadata as m,os
sys.path.append(str(pathlib.Path(os.environ.get('ENVMANAGER_ROOT',r'F:\admin\env'))/'tools'/'python-probe'))
try:
 from pip._vendor.packaging.requirements import Requirement
 from pip._vendor.packaging.specifiers import SpecifierSet
except ImportError:
 from packaging.requirements import Requirement
 from packaging.specifiers import SpecifierSet
root=pathlib.Path(sys.argv[1]); errors=[]; reqs=[]; constraints=[]; seen=set()
def read_requirements(file):
 file=file.resolve()
 if file in seen:return
 seen.add(file)
 for raw in file.read_text(encoding='utf-8-sig').splitlines():
  line=raw.split(' #',1)[0].strip()
  if not line or line.startswith('#'):continue
  if line.startswith('-r ') or line.startswith('--requirement '):read_requirements(file.parent/line.split(maxsplit=1)[1]);continue
  reqs.append(line)
f=root/'pyproject.toml'
if f.exists():
 data=tomllib.loads(f.read_text(encoding='utf-8-sig')); project=data.get('project',{})
 if project.get('dynamic'):errors.append('动态依赖需要项目专用锁定和验证')
 reqs+=project.get('dependencies',[])
 if project.get('requires-python'):constraints.append(project['requires-python'])
for file in [root/'requirements.txt',root/'backend'/'requirements.txt']:
 if file.exists():read_requirements(file);break
f=root/'.python-version'
if f.exists():
 version=f.read_text().strip()
 if not all(x.isdigit() for x in version.split('.')):errors.append('无法自动判断 Python 版本约束 '+version)
 else:constraints.append('=='+version+('.*' if len(version.split('.'))<3 else ''))
for file in [root/'mise.toml',root/'.mise.toml']:
 if file.exists():
  value=tomllib.loads(file.read_text(encoding='utf-8-sig')).get('tools',{}).get('python')
  if value:
   if isinstance(value,str) and all(x.isdigit() for x in value.split('.')):constraints.append('=='+value+('.*' if len(value.split('.'))<3 else ''))
   else:errors.append('mise Python 声明需要专用解析与验证')
f=root/'.tool-versions'
if f.exists():
 for line in f.read_text().splitlines():
  parts=line.split()
  if parts and parts[0]=='python':
   if len(parts)==2 and all(x.isdigit() for x in parts[1].split('.')):constraints.append('=='+parts[1]+('.*' if len(parts[1].split('.'))<3 else ''))
   else:errors.append('无法确定 .tool-versions Python 选择')
for c in constraints:
 if not SpecifierSet(c).contains('.'.join(map(str,sys.version_info[:3]))):errors.append('Python 版本不符合 '+c)
for line in reqs:
 try:
  r=Requirement(line)
  if r.marker and not r.marker.evaluate():continue
  if r.url:errors.append('URL/本地依赖需独立验证 '+line);continue
  version=m.version(r.name)
  if not r.specifier.contains(version,prereleases=True):errors.append(line+'; 已安装 '+version)
 except Exception as e:errors.append(line+': '+str(e))
if (root/'uv.lock').exists():
 lock=tomllib.loads((root/'uv.lock').read_text(encoding='utf-8-sig'))
 for p in lock.get('package',[]):
  if not p.get('source',{}).get('registry'):continue
  try:
   if m.version(p['name'])!=p['version']:errors.append('锁文件版本未满足 '+p['name']+'=='+p['version'])
  except m.PackageNotFoundError:errors.append('锁文件依赖缺少 '+p['name'])
print(json.dumps({'errors':errors,'requirements':len(reqs),'python':sys.version.split()[0]}));sys.exit(bool(errors))
""";
    public static async Task<(bool Ok,string Reason)> Check(Resource r,string project,Runner runner,CancellationToken ct)
    {
        if(r.Kind is "venv" or "conda"||r.Name=="python")
        {
            if(r.Executable.Length==0)return(false,"缺少解释器");
            var result=await runner.Run(new(r.Executable,["-B","-c",PythonProbe,project]),ct,30);
            return(result.ExitCode==0,result.ExitCode==0?"Python 版本及显式依赖匹配；需通过项目行为测试":result.Output+result.Error);
        }
        if(r.Name=="node")
        {
            var range="*";var package=Path.Combine(project,"package.json");
            if(File.Exists(package)) {using var doc=JsonDocument.Parse(File.ReadAllText(package));if(doc.RootElement.TryGetProperty("engines",out var engines)&&engines.TryGetProperty("node",out var n))range=n.GetString()??"*";}
            var versionFile=new[]{".nvmrc",".node-version"}.Select(n=>Path.Combine(project,n)).FirstOrDefault(File.Exists);if(versionFile!=null)range=File.ReadAllText(versionFile).Trim();
            var declared=DeclaredVersion(project,"node");if(declared!=null)range=declared;
            var script="const p=require('path');const semver=require(p.join(p.dirname(process.execPath),'node_modules','npm','node_modules','semver'));process.exit(semver.satisfies(process.version,process.argv[1])?0:1)";
            if(range=="*")return(true,"项目没有声明 Node 版本限制");
            var result=await runner.Run(new(r.Executable,["-e",script,range]),ct,20);return(result.ExitCode==0,result.ExitCode==0?"Node 版本满足 "+range:"Node 版本不匹配或无法解析 "+range);
        }
        if(r.Name=="go")
        {
            var file=Path.Combine(project,"go.mod");if(!File.Exists(file))return(true,"项目没有 go.mod 版本限制");
            var minimum=Regex.Match(File.ReadAllText(file),@"(?m)^go\s+(\d+\.\d+(?:\.\d+)?)").Groups[1].Value;
            var declared=DeclaredVersion(project,"go");if(declared!=null&&!r.Version.TrimStart('v').StartsWith(declared.TrimStart('v')+".")&&r.Version.TrimStart('v')!=declared.TrimStart('v'))return(false,"Go 版本不符合 mise / .tool-versions 声明 "+declared);
            return(System.Version.TryParse(r.Version.TrimStart('v'),out var current)&&System.Version.TryParse(minimum,out var requested)&&current>=requested,"Go 版本需满足 "+minimum);
        }
        return(true,"按显式选择绑定工具");
    }
    private static string? DeclaredVersion(string project,string name)
    {
        foreach(var filename in new[]{"mise.toml",".mise.toml"})
        {
            var file=Path.Combine(project,filename);if(!File.Exists(file))continue;
            var tools=Regex.Match(File.ReadAllText(file),@"(?ms)^\[tools\]\s*\n(.*?)(?=^\[|\z)").Groups[1].Value;
            var value=Regex.Match(tools,"(?m)^"+name+"\\s*=\\s*['\"]([^'\"]+)['\"]");if(value.Success)return value.Groups[1].Value;
            if(Regex.IsMatch(tools,@"(?m)^"+name+@"\s*="))return "unsupported-declaration";
        }
        var legacy=Path.Combine(project,".tool-versions");if(!File.Exists(legacy))return null;
        var names=name=="node"?"node|nodejs":name=="go"?"go|golang":name;
        var match=Regex.Match(File.ReadAllText(legacy),@"(?m)^(?:"+names+@")\s+([^\r\n#]+)");return match.Success?match.Groups[1].Value.Trim():null;
    }
}
