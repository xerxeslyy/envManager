using System.Text;
using System.Text.RegularExpressions;

namespace EnvManager.Core;
public static class Files
{
    public static bool IsLink(string path) { try{return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}catch(FileNotFoundException){return false;}catch(DirectoryNotFoundException){return false;} }
    public static bool Within(string path, string root) => Path.GetFullPath(path).TrimEnd('\\').StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    public static string PhysicalPath(string path)
    {
        var full=Path.GetFullPath(path);var current=Path.GetPathRoot(full)!;
        foreach(var part in full[current.Length..].Split(Path.DirectorySeparatorChar,StringSplitOptions.RemoveEmptyEntries))
        {
            current=Path.Combine(current,part);
            if(IsLink(current)){FileSystemInfo info=Directory.Exists(current)?new DirectoryInfo(current):new FileInfo(current);current=info.ResolveLinkTarget(true)?.FullName??current;}
        }
        return current;
    }
    public static void AtomicWrite(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp,text,new UTF8Encoding(Path.GetExtension(path).Equals(".ps1",StringComparison.OrdinalIgnoreCase)));
        File.Move(temp,path,true);
    }
    public static IEnumerable<string> WalkFiles(string root)
    {
        var stack = new Stack<string>(); stack.Push(root);
        while(stack.Count>0)
        {
            var dir=stack.Pop();
            foreach(var entry in Directory.EnumerateFileSystemEntries(dir))
            {
                if(IsLink(entry)) continue;
                if(Directory.Exists(entry)) stack.Push(entry); else yield return entry;
            }
        }
    }
    public static long Size(string root) => Directory.Exists(root) ? WalkFiles(root).Sum(p=>new FileInfo(p).Length) : 0;
    public static void DeleteTree(string path, string allowedRoot)
    {
        var full = Path.GetFullPath(path);
        if(!Within(full,allowedRoot)) throw new InvalidOperationException("删除路径不在登记的允许目录内。");
        var cur=full;
        while(Within(cur,allowedRoot)) { if(IsLink(cur)) throw new InvalidOperationException("删除路径包含目录链接，拒绝穿越。"); cur=Path.GetDirectoryName(cur)!; }
        DeleteContents(full);
    }
    private static void DeleteContents(string path)
    {
        foreach(var entry in Directory.EnumerateFileSystemEntries(path))
        {
            if(IsLink(entry)) { if((File.GetAttributes(entry)&FileAttributes.Directory)!=0) Directory.Delete(entry); else File.Delete(entry); }
            else if(Directory.Exists(entry)) DeleteContents(entry);
            else { File.SetAttributes(entry,FileAttributes.Normal); File.Delete(entry); }
        }
        Directory.Delete(path);
    }
    public static string Ps(string text) => "'" + text.Replace("'","''") + "'";
    public static string Sh(string text) => "'" + text.Replace("'","'\"'\"'") + "'";
    public static string Redact(string text)
    {
        text = Regex.Replace(text,@"(?i)Bearer\s+[A-Za-z0-9._~+/=-]+","Bearer ***");
        text = Regex.Replace(text,"(?i)(?<![A-Za-z0-9_-])((?:--)?(?:token|access_token|password|passwd|secret|api[_-]?key|authorization)[\"']?\\s*[:=]\\s*[\"']?)([^\\s,;\"'}]+)","$1***");
        text = Regex.Replace(text,@"(?i)(https?://)[^/\s:@]+:[^/\s@]+@","$1***@");
        return text;
    }
}
