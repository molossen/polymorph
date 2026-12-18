using Cw = CodeWalker.GameFiles;

namespace MoloMax.Core.Gta.Export;

/// <summary>Lights baked in a game .ydr are not loaded into the scene, so re-exporting an edited
/// model would drop them. This copies the original lights into the new file when it has none.</summary>
public static class YdrLights
{
    // MAP imports only the visible geometry. Keep the original local collision and lights
    // on a static YDR override, and validate the resulting resource before installing it.
    public static void PreserveReplacementData(string local, Game.GameAsset asset, string path)
    {
        Cw.YdrFile original;
        if (local != null) { original = new Cw.YdrFile(); original.Load(File.ReadAllBytes(local)); }
        else if (asset?.Ext == ".ydr" && asset.Entry != null) original = Cw.RpfFile.GetFile<Cw.YdrFile>(asset.Entry);
        else throw new InvalidOperationException("Load the original YDR before saving the replacement.");
        var src = original?.Drawable ?? throw new InvalidDataException("Cannot read the original drawable.");
        if (src.Skeleton?.Bones?.Items?.Length > 1)
            throw new InvalidOperationException("A rigged drawable cannot be replaced with a static map mesh.");
        var dst = new Cw.YdrFile(); dst.Load(File.ReadAllBytes(path));
        if (src.LightAttributes?.data_items?.Length > 0) dst.Drawable.LightAttributes = src.LightAttributes;
        if (src.Bound != null) dst.Drawable.Bound = src.Bound;
        if (src.Bound == null && !(src.LightAttributes?.data_items?.Length > 0)) return;
        var bytes = dst.Save();
        var check = new Cw.YdrFile(); check.Load(bytes);
        if (check.Drawable == null || (src.Bound != null && check.Drawable.Bound == null) ||
            (check.Drawable.LightAttributes?.data_items?.Length ?? 0) != (src.LightAttributes?.data_items?.Length ?? 0))
            throw new InvalidDataException("Replacement lost collision or lights.");
        File.WriteAllBytes(path, bytes);
    }

    /// <returns>Number of lights carried over (0 if nothing was done).</returns>
    public static int KeepOriginal(string originalYdr, string newYdr)
    {
        if (!File.Exists(originalYdr) || !File.Exists(newYdr)) return 0;
        var old = new Cw.YdrFile(); old.Load(File.ReadAllBytes(originalYdr));
        var ol = old.Drawable?.LightAttributes;
        if (ol?.data_items == null || ol.data_items.Length == 0) return 0;
        var nw = new Cw.YdrFile(); nw.Load(File.ReadAllBytes(newYdr));
        if (nw.Drawable == null) return 0;
        if (nw.Drawable.LightAttributes?.data_items?.Length > 0) return 0; // the scene brought its own lights
        nw.Drawable.LightAttributes = ol;
        File.WriteAllBytes(newYdr, nw.Save());
        return ol.data_items.Length;
    }
}
