using System.Text;
using MoloMax.Core.Gta.Export;

static class TimecycleInstallerTests
{
    public static void Run(Action<string, Func<bool>> check)
    {
        Console.WriteLine("FiveM timecycle installer");
        var sandbox = Directory.CreateTempSubdirectory("pm-setup-");
        try { RunCases(check, sandbox); }
        finally { sandbox.Delete(true); }
    }

    static void RunCases(Action<string, Func<bool>> check, DirectoryInfo sandbox)
    {
        string source = Directory.CreateDirectory(Path.Combine(sandbox.FullName, "bundle")).FullName;
        foreach (var name in new[] { "client.js", "server.js", "fxmanifest.lua" }) File.WriteAllText(Path.Combine(source, name), name);

        (string cfg, string dest) Server(string content, bool bom = false)
        {
            string root = sandbox.CreateSubdirectory(Guid.NewGuid().ToString("N")).FullName;
            string cfg = Path.Combine(root, "server.cfg");
            string dest = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "resources")).FullName, TimecycleInstaller.Name);
            File.WriteAllText(cfg, content, new UTF8Encoding(bom));
            return (cfg, dest);
        }
        check("find the correct server from a nested map resource", () =>
        {
            var (cfg, dest) = Server("");
            var map = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(dest), "[map]", "hotel"));
            return TimecycleInstaller.FindConfig(map.FullName) == cfg && TimecycleInstaller.FindConfig(map.Parent.Parent.FullName) == cfg
                && TimecycleInstaller.FindConfig(source) == null;
        });
        check("install with exact cfg backup, BOM, CRLF and no duplicate on repeat", () =>
        {
            const string text = "# ensure pm_tc_preview\r\nsv_hostname \"Café\"";
            var (cfg, dest) = Server(text, true);
            var original = File.ReadAllBytes(cfg);
            var first = TimecycleInstaller.Install(source, cfg);
            var again = TimecycleInstaller.Install(source, cfg);
            var expected = text + "\r\nadd_ace group.admin command.pmtc allow\r\nensure pm_tc_preview\r\n";
            return first.AddedResource && first.Folder == dest && TimecycleInstaller.Installed(dest)
                && File.ReadAllBytes(first.Backup).SequenceEqual(original) && Path.GetDirectoryName(first.Backup) == Path.GetDirectoryName(cfg)
                && File.ReadAllBytes(cfg).Take(3).SequenceEqual(Encoding.UTF8.GetPreamble()) && File.ReadAllText(cfg) == expected
                && !again.AddedResource && again.Backup == null;
        });
        check("recognize start and preserve a private ACE and custom config path", () =>
        {
            const string text = " START \"pm_tc_preview\" # already enabled\nadd_ace identifier.license:test command.pmtc allow\n";
            var (cfg, dest) = Server(text);
            string alt = Path.Combine(Path.GetDirectoryName(cfg), "server_live.cfg");
            File.Copy(cfg, alt);
            var installed = TimecycleInstaller.Install(source, alt);
            return installed.Backup == null && File.ReadAllText(alt) == text && File.ReadAllText(cfg) == text && Directory.Exists(dest);
        });
        check("reuse a category resource and only add the missing command", () =>
        {
            var (cfg, dest) = Server("ensure pm_tc_preview\n");
            TimecycleInstaller.Install(source, cfg);
            var group = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(dest), "[local]"));
            string grouped = Path.Combine(group.FullName, TimecycleInstaller.Name);
            Directory.Move(dest, grouped);
            File.WriteAllText(cfg, "add_ace identifier.license:test command.pmtc allow\n");
            var result = TimecycleInstaller.Install(source, cfg);
            return result.Folder == grouped && !Directory.Exists(dest) && File.ReadAllText(cfg) == "add_ace identifier.license:test command.pmtc allow\nensure pm_tc_preview\n";
        });
        check("respect permissions and category start in a local included configuration", () =>
        {
            var (cfg, dest) = Server("exec \"my permissions.cfg\"\n");
            var rules = Path.Combine(Path.GetDirectoryName(cfg), "my permissions.cfg");
            File.WriteAllText(rules, "add_ace identifier.license:test command.pmtc allow\nensure [local]\n");
            var group = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(dest), "[local]", TimecycleInstaller.Name));
            foreach (var f in Directory.GetFiles(source)) File.Copy(f, Path.Combine(group.FullName, Path.GetFileName(f)));
            var result = TimecycleInstaller.Install(source, cfg);
            return result.Backup == null && File.ReadAllText(cfg) == "exec \"my permissions.cfg\"\n";
        });
        check("never overwrite a modified resource", () =>
        {
            var (cfg, dest) = Server("");
            TimecycleInstaller.Install(source, cfg);
            string file = Path.Combine(dest, "client.js");
            File.WriteAllText(file, "custom");
            File.WriteAllText(cfg, "original");
            try { TimecycleInstaller.Install(source, cfg); return false; }
            catch (IOException) { return File.ReadAllText(file) == "custom" && File.ReadAllText(cfg) == "original"; }
        });
        check("do not override explicit denied permissions or a stopped resource", () =>
        {
            foreach (var text in new[] { "add_ace group.admin command.pmtc deny", "stop pm_tc_preview", "add_ace builtin.everyone command.pmtc allow" })
            {
                var (cfg, dest) = Server(text);
                try { TimecycleInstaller.Install(source, cfg); return false; }
                catch (InvalidDataException) { if (File.ReadAllText(cfg) != text || Directory.Exists(dest)) return false; }
            }
            return true;
        });
        check("roll back the staged resource if the cfg replacement fails on Windows", () =>
        {
            if (!OperatingSystem.IsWindows()) return true;
            var (cfg, dest) = Server("original");
            using var locked = File.Open(cfg, FileMode.Open, FileAccess.Read, FileShare.Read);
            try { TimecycleInstaller.Install(source, cfg); return false; }
            catch (IOException) { return !Directory.Exists(dest) && File.ReadAllText(cfg) == "original" &&
                Directory.GetFileSystemEntries(Path.GetDirectoryName(cfg)).Length == 2; }
        });
        check("a missing bundle file leaves no resource, cfg edit or partial setup", () =>
        {
            var (cfg, dest) = Server("original");
            File.Delete(Path.Combine(source, "server.js"));
            try { TimecycleInstaller.Install(source, cfg); return false; }
            catch (FileNotFoundException) { return File.ReadAllText(cfg) == "original" && !Directory.Exists(dest)
                && Directory.GetFileSystemEntries(Path.GetDirectoryName(cfg)).Length == 2; }
        });
    }
}
