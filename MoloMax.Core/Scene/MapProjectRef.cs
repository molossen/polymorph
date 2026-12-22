namespace MoloMax.Core.Scenes;

/// <summary>
/// What was open on the map when a MAP project was saved. The .ymap files stay the map's own files (written in the resource);
/// the .mmx only remembers which ones, so opening it brings the edited maps back with the models.
/// </summary>
public sealed class MapProjectRef
{
    /// <summary>The stream folder that was open, null when the maps were edited without one.</summary>
    public string StreamFolder;
    /// <summary>The .ymap files opened or saved outside that folder.</summary>
    public List<string> Ymaps = new();
    /// <summary>The generated models of stream/build are all in the .mmx as editable objects: not opened a second time as a map.</summary>
    public bool BuildInScene;
    public string ActiveMap;
    /// <summary>Camera: target x y z, distance, yaw, pitch.</summary>
    public float[] View;
    /// <summary>Folder of the .mmx when it was saved: finds the maps again when the whole project folder was moved.</summary>
    public string SavedIn;

    /// <summary>The file or folder where it was saved, else at the same place next to the moved .mmx, else null.</summary>
    public string Resolve(string path, string mmx)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (File.Exists(path) || Directory.Exists(path)) return path;
        if (string.IsNullOrEmpty(SavedIn)) return null;
        var rel = Path.GetRelativePath(SavedIn, path);
        if (Path.IsPathRooted(rel)) return null; // another drive
        var moved = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(mmx)), rel));
        return File.Exists(moved) || Directory.Exists(moved) ? moved : null;
    }

    public MapProjectRef Clone()
    {
        var c = (MapProjectRef)MemberwiseClone();
        c.Ymaps = Ymaps?.ToList() ?? new(); c.View = (float[])View?.Clone();
        return c;
    }
}
