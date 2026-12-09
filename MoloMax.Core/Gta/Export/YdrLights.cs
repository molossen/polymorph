using Cw = CodeWalker.GameFiles;

namespace MoloMax.Core.Gta.Export;

/// <summary>Lights baked in a game .ydr are not loaded into the scene, so re-exporting an edited
/// model would drop them. This copies the original lights into the new file when it has none.</summary>
public static class YdrLights
{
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
