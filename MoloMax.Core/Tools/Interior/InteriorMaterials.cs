using System.Numerics;
using MoloMax.Core.Gta.Library;

namespace MoloMax.Core.Tools.Interior;

/// <summary>
/// Picks the floor, wall and ceiling materials of a generated room in the Molo texture library (the game's own interior
/// materials): the finish asked for ("marble", "dark wood"), else the usual one for that kind of room, close to the colour
/// asked for, clean or dirty with the style.
/// </summary>
public static class InteriorMaterials
{
    public const int Floor = 0, Wall = 1, Ceiling = 2;

    public static readonly Dictionary<string, Vector3> Colours = new()
    {
        ["white"] = new(0.92f, 0.92f, 0.9f), ["cream"] = new(0.9f, 0.85f, 0.72f), ["beige"] = new(0.8f, 0.72f, 0.6f), ["grey"] = new(0.5f, 0.5f, 0.5f), ["gray"] = new(0.5f, 0.5f, 0.5f),
        ["black"] = new(0.08f, 0.08f, 0.08f), ["dark"] = new(0.15f, 0.14f, 0.13f), ["green"] = new(0.2f, 0.42f, 0.25f), ["red"] = new(0.6f, 0.12f, 0.1f),
        ["blue"] = new(0.15f, 0.25f, 0.55f), ["yellow"] = new(0.85f, 0.75f, 0.25f), ["gold"] = new(0.75f, 0.6f, 0.25f), ["brown"] = new(0.4f, 0.27f, 0.16f),
        ["pink"] = new(0.85f, 0.55f, 0.6f), ["purple"] = new(0.4f, 0.2f, 0.5f), ["orange"] = new(0.85f, 0.45f, 0.15f), ["teal"] = new(0.15f, 0.45f, 0.45f),
        ["blanc"] = new(0.92f, 0.92f, 0.9f), ["noir"] = new(0.08f, 0.08f, 0.08f), ["vert"] = new(0.2f, 0.42f, 0.25f), ["rouge"] = new(0.6f, 0.12f, 0.1f),
        ["bleu"] = new(0.15f, 0.25f, 0.55f), ["gris"] = new(0.5f, 0.5f, 0.5f), ["marron"] = new(0.4f, 0.27f, 0.16f), ["or"] = new(0.75f, 0.6f, 0.25f),
    };

    /// <summary>Finish word → words found in the game's texture names.</summary>
    public static readonly Dictionary<string, string[]> Finishes = new()
    {
        ["marble"] = new[] { "marble", "marbre" }, ["wood"] = new[] { "wood", "parquet", "timber", "floorboard", "plank", "oak", "bois" },
        ["carpet"] = new[] { "carpet", "rug", "moquette" }, ["tile"] = new[] { "tile", "tiles", "carrel" }, ["concrete"] = new[] { "concrete", "cement", "beton" },
        ["plaster"] = new[] { "plaster", "paint", "plain", "render", "wallwhite", "wall_white", "white_wall", "drywall" }, ["brick"] = new[] { "brick", "brique" }, ["metal"] = new[] { "metal", "steel", "alu", "iron" },
        ["stone"] = new[] { "stone", "granite", "slate", "pierre" }, ["wallpaper"] = new[] { "wallpaper", "paper", "papier" }, ["lino"] = new[] { "lino", "vinyl" },
        ["panel"] = new[] { "panel", "ceiling", "ceil" },
    };

    /// <summary>Finish and colour found in a phrase ("dark green", "marble floors", "dark wood").</summary>
    public static (string Finish, Vector3? Colour) Read(string phrase)
    {
        var p = (phrase ?? "").ToLowerInvariant();
        string finish = Finishes.FirstOrDefault(kv => kv.Value.Any(w => p.Contains(w)) || p.Contains(kv.Key)).Key;
        Vector3? col = null;
        foreach (var w in p.Split(new[] { ' ', ',', '-', '/' }, StringSplitOptions.RemoveEmptyEntries))
            if (Colours.TryGetValue(w, out var c) && w is not ("dark" or "or")) col = c;
        if (col is { } cc && p.Contains("dark")) col = cc * 0.62f;
        else if (col == null && p.Contains("dark")) col = Colours["dark"];
        if (col is { } lc && p.Contains("light")) col = Vector3.Lerp(lc, Vector3.One, 0.4f);
        return (finish, col);
    }

    /// <summary>The usual finish of a slot in a kind of room when the prompt says nothing.</summary>
    public static string DefaultFinish(string roomType, int slot, float luxury, float dirt)
    {
        if (slot == Ceiling) return roomType is RoomTypes.Garage or RoomTypes.Storage ? "concrete" : "plaster";
        if (slot == Wall)
            return roomType switch
            {
                RoomTypes.Bathroom or RoomTypes.Toilet => "tile",
                RoomTypes.Kitchen => luxury > 0.6f ? "tile" : "plaster",
                RoomTypes.Garage or RoomTypes.Storage => dirt > 0.5f ? "brick" : "concrete",
                _ => dirt > 0.6f ? "plaster" : "plaster",
            };
        return roomType switch
        {
            RoomTypes.Bathroom or RoomTypes.Toilet or RoomTypes.Kitchen or RoomTypes.Laundry => "tile",
            RoomTypes.Bedroom or RoomTypes.Closet => dirt > 0.6f ? "carpet" : luxury > 0.6f ? "wood" : "carpet",
            RoomTypes.Garage or RoomTypes.Storage or RoomTypes.Gym => "concrete",
            RoomTypes.Club or RoomTypes.Bar or RoomTypes.Vip => luxury > 0.6f ? "marble" : "tile",
            RoomTypes.Hall => luxury > 0.6f ? "marble" : "wood",
            RoomTypes.Dining or RoomTypes.Reception or RoomTypes.Office => luxury > 0.6f ? "marble" : "wood",
            _ => dirt > 0.6f ? "lino" : luxury > 0.6f ? "wood" : "wood",
        };
    }

    /// <summary>Textures made for one place or one object (a sci-fi base, an arena, a prop, a logo): never a room finish.</summary>
    static readonly string[] Themed = { "prop_", "p_h_", "painting", "picture", "photo", "scifi", "arena", "art", "mech", "sign", "logo", "poster", "graffiti", "xmas", "neon", "ufo", "alien", "sticker", "flag", "map_", "_text", "screen", "bunker", "facility", "iaa", "heist", "casino", "nightclub", "yacht", "sub_", "hangar", "stripe", "number", "arrow", "blood", "sew_", "sewer", "osb", "plywood", "crate", "pallet", "rotten", "derelict", "graff", "rug", "zigzag", "chevron",
        // pictures of things, not finishes: trees and plants, windows and glass, murals, painted views and lights
        "tree", "fiber", "foliage", "plant", "palm", "birch", "hedge", "bush", "leaf", "leaves", "grass", "wasteland", "window", "windw", "glass", "blind", "frame", "skylight", "mural", "outside", "view", "backdrop", "_sky", "sky_", "shadowglow", "glow", "emissive", "vehicle", "fakeleather", "chiller", "planter", "plantpot", "decal", "overlay", "ovly", "dirtmap", "grime_" };

    static readonly string[] DirtyWords = { "dirt", "dirty", "grime", "old", "worn", "damage", "stain", "rust", "broken", "trash", "crack", "peel" };

    /// <summary>
    /// Best library material for a slot. <paramref name="meanColour"/> gives a material's average colour (from its preview)
    /// and is only asked for the best candidates.
    /// </summary>
    public static LibMaterial Pick(IEnumerable<LibMaterial> all, int slot, string finish, Vector3? colour, float dirt, Random rng, Func<LibMaterial, Vector3?> meanColour, ISet<string> avoid = null)
    {
        var words = finish != null && Finishes.TryGetValue(finish, out var w) ? w : Array.Empty<string>();
        var scored = new List<(LibMaterial M, float S)>();
        foreach (var m in all)
        {
            if (m == null || m.IsDecal || string.IsNullOrEmpty(m.Diffuse)) continue;
            if (m.Shader != null && (m.Shader.Contains("emissive") || m.Shader.Contains("glass") || m.Shader.Contains("alpha") || m.Shader.Contains("cloth") || m.Shader.Contains("water") || m.Shader.Contains("trees") || m.Shader.Contains("decal") || m.Shader.Contains("cutout"))) continue;
            float use = slot switch { Floor => m.Floor, Wall => m.Wall, _ => m.Ceiling };
            float total = m.Floor + m.Wall + m.Ceiling + m.Other;
            float share = total > 0 ? use / total : 0;
            if (share < 0.3f) continue;
            var n = (m.Name ?? "").ToLowerInvariant();
            if (Themed.Any(n.Contains)) continue;
            float s = share * 2 + MathF.Log(1 + m.Uses) * 0.15f;
            if (words.Length > 0) { if (words.Any(n.Contains)) s += 3; else if (finish != "plaster") s -= 1.5f; }
            bool dirty = DirtyWords.Any(n.Contains);
            s += dirty ? (dirt > 0.5f ? 1.2f : -2f) : (dirt > 0.7f ? -0.4f : 0);
            if (avoid != null && avoid.Contains(m.Id)) s -= 0.8f;
            scored.Add((m, s + (float)rng.NextDouble() * 0.6f));
        }
        if (scored.Count == 0) return null;
        var top = scored.OrderByDescending(t => t.S).Take(colour.HasValue ? 40 : 6).ToList();
        if (colour is { } want && meanColour != null)
        {
            // the colour asked for decides among the right finishes
            return top.Select(t => (t.M, S: t.S - 6f * (meanColour(t.M) is { } c ? Vector3.Distance(c, want) : 0.6f)))
                      .OrderByDescending(t => t.S).First().M;
        }
        return top[rng.Next(Math.Min(3, top.Count))].M;
    }
}
