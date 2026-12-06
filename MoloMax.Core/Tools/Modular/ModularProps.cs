using System.Numerics;
using System.Text.RegularExpressions;

namespace MoloMax.Core.Tools.Modular;

/// <summary>A vanilla interior read from the game: its rooms and every prop placed in it (rooms and entity sets).</summary>
public sealed class VanillaInterior
{
    public string Name = "", Ytyp = "";
    public List<(string Name, Vector3 Min, Vector3 Max)> Rooms = new();
    public List<VanillaEntity> Entities = new();
    public List<string> Sets => Entities.Select(e => e.Set).Where(s => s != "").Distinct().ToList();
}

/// <summary>One prop of a vanilla interior: archetype, exact placement (interior space), box, room and entity set ("" = always there).</summary>
public sealed record VanillaEntity(uint Hash, string Archetype, Vector3 Position, Quaternion Rotation, Vector3 BoxMin, Vector3 BoxMax, string Room, string Set)
{
    public Vector3 Size => BoxMax - BoxMin;
}

/// <summary>A prop of the library: where it was found, its size, its category, whether it has its own collision.</summary>
public sealed class LibraryProp
{
    public string Archetype = "";
    public uint Hash;
    public string Interior = "", Room = "", Set = "";
    public Vector3 BoxMin, BoxMax;
    public Vector3 Size => BoxMax - BoxMin;
    public string Category = PropCategories.Decor;
    /// <summary>null = not read yet, true / false = the model has / has not its own collision (bound).</summary>
    public bool? Collision;
    /// <summary>Melted into its interior's shell (v_57_*, v_54_* without collision, big decor meshes): not to be reused.</summary>
    public bool Reusable = true;
    public int Count = 1;
}

/// <summary>Categories of the library, read from the archetype name (Rockstar's names are descriptive).</summary>
public static class PropCategories
{
    public const string Furniture = "furniture", Kitchen = "kitchen", Bathroom = "bathroom", Electronics = "electronics",
        Gang = "gang / drugs", Lab = "lab", Security = "security / stash", Junk = "junk", Decor = "decor";
    public static readonly string[] All = { Furniture, Kitchen, Bathroom, Electronics, Gang, Lab, Security, Junk, Decor };

    static Regex R(string p) => new(p, RegexOptions.IgnoreCase | RegexOptions.Compiled);
    // first match wins: the most specific first
    static readonly (string Cat, Regex Rx)[] Rules =
    {
        (Lab, R(@"meth|_lab|lab_|chem|beaker|flask|burner|vat|_still|press_|drying|dryer_rack|heat_?lamp|hydro|grow_?light|weed_?(plant|pot|tray|dry)|coke_?(press|table|cut)|cutting|tub_|barrel_chem|gas_?mask|lab_table|scale_lab")),
        (Gang, R(@"weed|coke|cocaine|crack|drug|baggy|bag_?drug|cash|money|stack|gun|rifle|pistol|ammo|weapon|bong|pipe_crack|syringe|needle|joint|scale|brick_|pills|gang|bandana|tag_|graffiti|spray_?can")),
        (Security, R(@"cctv|camera_sec|security|safe_|_safe|vault|lock|alarm|sandbag|barricade|board_?up|boarded|plank|bars|grille|keypad|panic|monitor_sec|stash|hidden|hatch")),
        (Bathroom, R(@"toilet|loo|bath|shower|basin|towel|tap_|sink_b|bidet|toothbrush|shampoo|soap|bathmat|urinal")),
        (Kitchen, R(@"fridge|oven|cooker|hob|micro|kettle|toaster|kitch|_kit_|kit_|counter|worktop|plate|_cup|mug|pan_|pot_k|cereal|food|pizza|takeaway|bottle_?(milk|ketchup)|dishwash|extractor|hood|sink")),
        (Electronics, R(@"tv|_pc|pc_|laptop|monitor|console|radio|speaker|phone|stereo|keyboard|printer|hifi|amp_|dvd|vcr|game_?console|router|fan_|lamp_?desk")),
        (Junk, R(@"rub_|rubbish|trash|bin_|_bin|junk|binbag|bag_|box_|_box|crate|debris|bottle|can_|newspaper|paper_|cardboard|dirty|pile|mess|litter|tyre|clothes_?(pile|heap)|laundry|cig|ashtray|pallet")),
        (Furniture, R(@"sofa|couch|chair|stool|table|bed|desk|shelf|shelv|cabinet|cupboard|wardrobe|dresser|drawer|bench|armchair|ottoman|bookcase|sideboard|nightstand|mattress|futon|recliner")),
        (Decor, R(@"art|frame|plant|vase|lamp|rug|curtain|blind|picture|poster|clock|candle|statue|book|mirror|cushion|ornament|photo|flower|sculpt|tapestry|light")),
    };

    public static string Classify(string name)
    {
        foreach (var (cat, rx) in Rules) if (rx.IsMatch(name ?? "")) return cat;
        return Decor;
    }

    static readonly Regex Melted = R(@"^v_\d+_|_shell|_mesh_|_details?$|_dtl|_decal|_shadow|_ref$|_proxy|_emis|_glow|_reflect|_ceil|_floor|_wall|_skirt|_trim|_win\d|_lod");

    /// <summary>
    /// False for pieces melted into their interior's shell: v_57_* / v_54_* (the old interiors' own meshes) without a
    /// collision, decals, shadow and reflection meshes, walls and floors, and big decor meshes (over 5 m on two sides).
    /// </summary>
    public static bool Reusable(string name, Vector3 size, bool? collision)
    {
        var n = name ?? "";
        if (size.X > 5f && size.Y > 5f) return false;
        if (Regex.IsMatch(n, @"_(decal|shadow|reflect|proxy|lod)", RegexOptions.IgnoreCase)) return false;
        // pieces of the building itself: stairs, ramps, partitions, beams, columns, railings, glazing, ivy on its walls
        if (Regex.IsMatch(n, @"stair|_struct|ramp|partition|_beam|column|pillar|railing|balust|_ivy|ivy_|_glass\d|glazing|_window|_ceiling|_floor\b|skylight", RegexOptions.IgnoreCase)) return false;
        if (Melted.IsMatch(n)) return collision == true && !Regex.IsMatch(n, @"_(shell|wall|floor|ceil|skirt|trim)", RegexOptions.IgnoreCase);
        return true;
    }
}

/// <summary>Entity set theme names shared by every house: the same names in every .ytyp, so one script drives them all.</summary>
public static class SetThemes
{
    public static readonly string[] Themes = { "empty", "furnished", "stash", "lab" };
    public static readonly string[] Layers = { "dirt", "trash", "tags", "boarded_windows", "bullet_holes" };
    public static readonly string[] All = Themes.Concat(Layers).ToArray();
    /// <summary>The French words of the brief → the set names written in the .ytyp.</summary>
    public static readonly Dictionary<string, string> Labels = new()
    {
        ["empty"] = "Empty (vide)", ["furnished"] = "Furnished (meublé)", ["stash"] = "Stash (planque)", ["lab"] = "Lab (labo)",
        ["dirt"] = "Dirt (saleté)", ["trash"] = "Trash (déchets)", ["tags"] = "Tags", ["boarded_windows"] = "Boarded windows (fenêtres barricadées)", ["bullet_holes"] = "Bullet holes (impacts)",
    };
}
