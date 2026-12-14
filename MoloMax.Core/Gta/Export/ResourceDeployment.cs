using System.Security.Cryptography;

namespace MoloMax.Core.Gta.Export;

/// <summary>Stage, verify and switch a resource. The previous directory is retained for rollback.</summary>
public static class ResourceDeployment
{
    public static string Install(string source, string resources, string name)
    {
        if (string.IsNullOrEmpty(name) || name.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '_' && ch != '-'))
            throw new InvalidDataException("Invalid resource name.");
        if (!Directory.Exists(resources)) throw new DirectoryNotFoundException(resources);
        var target = Path.Combine(resources, name);
        var work = Path.Combine(resources, ".polymorph-backups");
        if (Directory.Exists(work)) CheckDirectory(work);
        string id = $"{name}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
        var stage = Path.Combine(work, id + ".partial");
        var backup = Path.Combine(work, id);
        // Keep both renames on the same volume, outside the live resource.
        Directory.CreateDirectory(stage);
        try
        {
            CopyVerified(source, stage);
            var manifest = new FileInfo(Path.Combine(stage, "fxmanifest.lua"));
            if (!manifest.Exists || manifest.Length == 0) throw new InvalidDataException("Missing or empty fxmanifest.lua.");
            if (!Directory.Exists(target)) { Directory.Move(stage, target); return null; }
            CheckDirectory(target);
            if (!File.Exists(Path.Combine(target, "fxmanifest.lua")) && !File.Exists(Path.Combine(target, "__resource.lua")))
                throw new IOException("Destination is not a FiveM resource. Existing files were kept.");
            Directory.Move(target, backup);
            try { Directory.Move(stage, target); }
            catch
            {
                try { Directory.Move(backup, target); }
                catch (Exception ex) { throw new IOException("Could not restore automatically. Previous version: " + backup, ex); }
                throw;
            }
            return backup;
        }
        finally
        {
            try { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            try { Directory.Delete(work, false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static void CheckDirectory(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Cannot deploy through a directory link: " + path);
    }

    static void CopyVerified(string src, string dst)
    {
        CheckDirectory(src);
        Directory.CreateDirectory(dst);
        foreach (var file in Directory.EnumerateFiles(src))
        {
            var copy = Path.Combine(dst, Path.GetFileName(file));
            File.Copy(file, copy);
            using var a = File.OpenRead(file);
            using var b = File.OpenRead(copy);
            if (!SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b)))
                throw new IOException("Copy verification failed: " + file);
        }
        foreach (var child in Directory.EnumerateDirectories(src))
            CopyVerified(child, Path.Combine(dst, Path.GetFileName(child)));
    }
}
