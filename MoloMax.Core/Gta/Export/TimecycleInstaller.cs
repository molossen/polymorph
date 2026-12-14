using System.Text;

namespace MoloMax.Core.Gta.Export;

/// <summary>Install the optional preview on disk. No server commands or network requests.</summary>
public static class TimecycleInstaller
{
    public const string Name = "pm_tc_preview";
    static readonly string[] Files = ["fxmanifest.lua", "client.js", "server.js"];
    public sealed record Result(string Folder, string Backup, bool AddedResource);

    public static string FindConfig(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (File.Exists(path)) return Path.GetExtension(path).Equals(".cfg", StringComparison.OrdinalIgnoreCase) ? Path.GetFullPath(path) : null;
        if (!Directory.Exists(path)) return null;
        var dir = new DirectoryInfo(path);
        if (!Directory.Exists(Path.Combine(dir.FullName, "resources")))
        {
            while (dir != null && !dir.Name.Equals("resources", StringComparison.OrdinalIgnoreCase)) dir = dir.Parent;
            dir = dir?.Parent;
        }
        if (dir == null) return null;
        string config = Path.Combine(dir.FullName, "server.cfg");
        return File.Exists(config) ? config : null;
    }

    public static bool Installed(string path) => !string.IsNullOrEmpty(path) &&
        Path.GetFileName(path).Equals(Name, StringComparison.OrdinalIgnoreCase) && Files.All(f => File.Exists(Path.Combine(path, f)));

    static void CheckPath(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Cannot install through a link: " + path);
    }

    static IEnumerable<string> Existing(string resources)
    {
        foreach (var dir in Directory.EnumerateDirectories(resources))
        {
            string leaf = Path.GetFileName(dir);
            if (leaf.Equals(Name, StringComparison.OrdinalIgnoreCase)) yield return dir;
            else if (leaf.StartsWith('[') && leaf.EndsWith(']'))
            {
                CheckPath(dir);
                foreach (var match in Existing(dir)) yield return match;
            }
        }
    }

    static string Decode(byte[] data)
    {
        string text = new UTF8Encoding(false, true).GetString(data).TrimStart('\uFEFF');
        if (text.Contains('\0')) throw new InvalidDataException("Expected a UTF-8 server configuration.");
        return text;
    }

    // Follow local exec directives, but never modify an included file.
    static byte[] Updated(byte[] data, string config, string resources, string folder)
    {
        string text = Decode(data);
        var root = Path.GetDirectoryName(config);
        var names = Path.GetRelativePath(resources, folder).Split(Path.DirectorySeparatorChar);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { config };
        bool start = false, permission = false;
        void Inspect(string content)
        {
            foreach (string line in content.Split('\n'))
            {
                string cmd = line.Split('#', 2)[0].Trim();
                var tokens = cmd.Replace("\"", "").ToLowerInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length < 2) continue;
                if (tokens[0] == "exec")
                {
                    var path = cmd[4..].Trim().Trim('"');
                    if (Path.IsPathRooted(path) || !path.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) ||
                        path.StartsWith('@') || path.Contains(':') || path.Split('/', '\\').Contains(".."))
                        throw new InvalidDataException("Cannot verify included config: " + path);
                    string child = root;
                    foreach (var part in path.Split('/', '\\')) { child = Path.Combine(child, part); CheckPath(child); }
                    child = Path.GetFullPath(child);
                    if (visited.Count >= 64) throw new InvalidDataException("Too many included configurations.");
                    if (visited.Add(child)) Inspect(Decode(File.ReadAllBytes(child)));
                }
                if (names.Contains(tokens[1], StringComparer.OrdinalIgnoreCase))
                {
                    if (tokens[0] is "ensure" or "start") start = true;
                    if (tokens[0] == "stop") throw new InvalidDataException("Check stop pm_tc_preview in the configuration.");
                }
                if (tokens.Length >= 4 && tokens[0] is "add_ace" or "remove_ace")
                {
                    if (tokens[1] == "builtin.everyone" && tokens[2] is "command.pmtc" or "command" && tokens[3] == "allow")
                        throw new InvalidDataException("Public command access. Restrict command.pmtc before setup.");
                    if (tokens[2] != "command.pmtc") continue;
                    if (tokens[0] == "remove_ace" || tokens[3] != "allow")
                        throw new InvalidDataException("Check the existing command.pmtc restrictions.");
                    permission = true;
                }
            }
        }
        Inspect(text);
        if (start && permission) return data;
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        string suffix = text.Length > 0 && !text.EndsWith('\n') ? nl : "";
        if (!permission) suffix += "add_ace group.admin command.pmtc allow" + nl;
        if (!start) suffix += "ensure " + Name + nl;
        return [.. data, .. Encoding.UTF8.GetBytes(suffix)];
    }

    public static Result Install(string source, string config)
    {
        if (string.IsNullOrWhiteSpace(config) || !File.Exists(config) || !Path.GetExtension(config).Equals(".cfg", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose the server .cfg file.");
        config = Path.GetFullPath(config);
        var root = Path.GetDirectoryName(config);
        string resources = Path.Combine(root, "resources");
        if (!Directory.Exists(resources)) throw new DirectoryNotFoundException(resources);
        CheckPath(config);
        CheckPath(resources);
        var matches = Existing(resources).Take(2).ToList();
        if (matches.Count > 1) throw new IOException("Multiple pm_tc_preview resources found.");
        string folder = matches.FirstOrDefault() ?? Path.Combine(resources, Name);
        bool create = matches.Count == 0;
        if (!create) CheckPath(folder);
        var original = File.ReadAllBytes(config);
        var updated = Updated(original, config, resources, folder);
        string id = $"{Name}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
        string stage = Path.Combine(root, "." + id);
        string temp = stage + ".tmp";
        string backup = Path.Combine(root, Path.GetFileName(config) + "." + id + ".bak");
        bool moved = false;
        try
        {
            if (create) Directory.CreateDirectory(stage);
            foreach (var file in Files)
            {
                var src = Path.Combine(source, file);
                var dest = Path.Combine(create ? stage : folder, file);
                var bytes = File.ReadAllBytes(src);
                if (bytes.Length == 0) throw new InvalidDataException("Empty preview file: " + file);
                if (create) File.Copy(src, dest);
                CheckPath(dest);
                if (!File.ReadAllBytes(dest).AsSpan().SequenceEqual(bytes))
                    throw new IOException("Preview file differs. Kept the existing file: " + dest);
            }
            if (updated != original)
            {
                File.Copy(config, temp);
                File.WriteAllBytes(temp, updated);
                if (!File.ReadAllBytes(temp).AsSpan().SequenceEqual(updated)) throw new IOException("Could not verify the new configuration.");
            }
            if (create) { Directory.Move(stage, folder); moved = true; }
            if (!File.ReadAllBytes(config).AsSpan().SequenceEqual(original)) throw new IOException("Configuration changed during setup.");
            if (updated != original) File.Replace(temp, config, backup);
            return new(folder, updated == original ? null : backup, create);
        }
        catch
        {
            if (moved) Directory.Move(folder, stage);
            throw;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
            if (Directory.Exists(stage))
            {
                foreach (var f in Files) File.Delete(Path.Combine(stage, f));
                Directory.Delete(stage, false);
            }
        }
    }
}
