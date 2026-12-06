using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MoloMax.Core.Tools.Interior;

/// <summary>Kinds of room the generator knows how to lay out and furnish (matched with the room names of the game's interiors).</summary>
public static class RoomTypes
{
    public const string Living = "living", Bedroom = "bedroom", Bathroom = "bathroom", Kitchen = "kitchen", Dining = "dining",
        Office = "office", Hall = "hall", Closet = "closet", Bar = "bar", Club = "club", Vip = "vip", Storage = "storage",
        Laundry = "laundry", Garage = "garage", Gym = "gym", Reception = "reception", Toilet = "toilet", Lounge = "lounge", Shop = "shop", Fitting = "fitting", Generic = "room";

    public static readonly string[] All = { Living, Bedroom, Bathroom, Kitchen, Dining, Office, Hall, Closet, Bar, Club, Vip, Storage, Laundry, Garage, Gym, Reception, Toilet, Lounge, Shop, Fitting, Generic };

    /// <summary>Usual floor area in square metres (GTA scale, roomy enough for a ped and the camera).</summary>
    public static float DefaultArea(string type) => type switch
    {
        Living => 32, Shop => 40, Fitting => 4, Bedroom => 18, Bathroom => 8, Toilet => 4, Kitchen => 14, Dining => 36, Office => 14, Hall => 10,
        Closet => 6, Bar => 30, Club => 80, Vip => 20, Storage => 8, Laundry => 6, Garage => 36, Gym => 30, Reception => 20, Lounge => 30,
        _ => 14,
    };

    /// <summary>The type a room name stands for (game room names like "Bedroom2", "LivingRm", "V_Kitch", "toilet_01"...).</summary>
    public static string Classify(string name)
    {
        var n = (name ?? "").ToLowerInvariant();
        if (n.Length == 0 || n == "limbo") return null;
        bool H(params string[] w) => w.Any(n.Contains);
        if (H("vip")) return Vip;
        if (H("dance", "club", "nightclub", "disco")) return Club;
        if (H("bedroom", "bedrm", "bed_", "bedrom", "master", "chambre") || Regex.IsMatch(n, @"(^|_)bed")) return Bedroom;
        if (H("bathroom", "bathrm", "bath", "shower", "salle_de_bain", "ensuite")) return Bathroom;
        if (H("toilet", "wc", "restroom", "loo", "lavatory")) return Toilet;
        if (H("kitchen", "kitch", "cuisine")) return Kitchen;
        if (H("dining", "diner", "salle_a_manger")) return Dining;
        if (H("living", "lvng", "livrm", "lounge", "salon", "sitting", "family")) return Living;
        if (H("office", "study", "bureau", "desk")) return Office;
        if (H("closet", "wardrobe", "dressing", "walkin", "walk_in")) return Closet;
        if (H("bar", "pub", "counter")) return Bar;
        if (H("garage", "carpark", "parking")) return Garage;
        if (H("gym", "fitness")) return Gym;
        if (H("reception", "lobby", "foyer", "entrance", "entry")) return Reception;
        if (H("laundry", "utility")) return Laundry;
        if (H("storage", "store", "stock", "cellar", "basement")) return Storage;
        if (H("hall", "corridor", "hallway", "landing", "stair", "couloir", "passage")) return Hall;
        return null;
    }
}

public sealed class RoomRequest
{
    public string Name { get; set; } = "room";
    public string Type { get; set; } = RoomTypes.Generic;
    /// <summary>Floor area in m², 0 = the usual size for the type.</summary>
    public float Area { get; set; }
    /// <summary>Named in the prompt (not one of the kind's usual rooms added to fill in).</summary>
    public bool Asked { get; set; }
    [JsonIgnore] public float EffectiveArea => Area > 1 ? Area : RoomTypes.DefaultArea(Type);
}

/// <summary>The look asked for: words matched against the GTA material library and the light colour.</summary>
public sealed class InteriorStyle
{
    /// <summary>Wall finish words and colour (e.g. "plaster", "dark green").</summary>
    public string Walls { get; set; } = "";
    public string Floor { get; set; } = "";
    public string Ceiling { get; set; } = "";
    /// <summary>Light colour in Kelvin (2700 warm, 4000 neutral, 6000 cold) or a colour name for coloured light.</summary>
    public float LightKelvin { get; set; } = 3500;
    public string LightColour { get; set; } = "";
    /// <summary>0 clean .. 1 squat: dirt and wear decals.</summary>
    public float Dirt { get; set; } = 0.2f;
    /// <summary>Luxury (higher ceilings, more props) 0..1.</summary>
    public float Luxury { get; set; } = 0.5f;
    public float CeilingHeight { get; set; } = 3f;
    /// <summary>Windows on the outer walls: 0 none, 1 usual windows, 2 floor-to-ceiling.</summary>
    public int Windows { get; set; } = 1;
}

/// <summary>What the person asked for, as rooms and a style. Comes from the prompt (offline parser) or from Claude (JSON).</summary>
public sealed class InteriorBrief
{
    public string Prompt { get; set; } = "";
    public string Kind { get; set; } = "apartment";
    public List<RoomRequest> Rooms { get; set; } = new();
    public InteriorStyle Style { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    /// <summary>Objects the prompt names ("a pool table", "a grand piano"): words to find in the game's model names, placed first in the main room.</summary>
    public List<string[]> Wanted { get; set; } = new();

    public float TotalArea => Rooms.Sum(r => r.EffectiveArea);

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
    public static InteriorBrief FromJson(string json)
    {
        var b = JsonSerializer.Deserialize<InteriorBrief>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true, NumberHandling = JsonNumberHandling.AllowReadingFromString }) ?? new InteriorBrief();
        b.Rooms ??= new(); b.Style ??= new(); b.Notes ??= new();
        foreach (var r in b.Rooms)
        {
            r.Type = RoomTypes.All.Contains(r.Type?.ToLowerInvariant()) ? r.Type.ToLowerInvariant() : RoomTypes.Classify(r.Type ?? r.Name) ?? RoomTypes.Classify(r.Name) ?? RoomTypes.Generic;
            if (string.IsNullOrWhiteSpace(r.Name)) r.Name = r.Type;
        }
        return b;
    }
}

/// <summary>
/// Reads a plain prompt ("luxury apartment, dark green walls, marble floors, three bedrooms, warm gold lighting") into a brief
/// without any online service: counted rooms, the kind of place, wall / floor words and the light. English and French.
/// </summary>
public static class PromptParser
{
    static readonly Dictionary<string, int> Numbers = new()
    {
        ["one"] = 1, ["a"] = 1, ["an"] = 1, ["single"] = 1, ["two"] = 2, ["double"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6,
        ["un"] = 1, ["une"] = 1, ["deux"] = 2, ["trois"] = 3, ["quatre"] = 4, ["cinq"] = 5, ["six"] = 6,
    };

    // words that ask for a room of a type (singular / plural, EN / FR)
    static readonly (string Type, string[] Words)[] RoomWords =
    {
        (RoomTypes.Bedroom, new[] { "bedroom", "bedrooms", "chambre", "chambres", "master suite" }),
        (RoomTypes.Bathroom, new[] { "bathroom", "bathrooms", "salle de bain", "salles de bain", "shower room", "en-suite", "ensuite" }),
        (RoomTypes.Toilet, new[] { "toilet", "toilets", "toilettes", "restroom", "restrooms", "wc" }),
        (RoomTypes.Kitchen, new[] { "kitchen", "kitchens", "cuisine" }),
        (RoomTypes.Dining, new[] { "dining room", "dining", "salle à manger", "salle a manger" }),
        (RoomTypes.Living, new[] { "living room", "living", "lounge area", "salon", "séjour", "sejour" }),
        (RoomTypes.Office, new[] { "office", "offices", "study", "bureau", "bureaux" }),
        (RoomTypes.Fitting, new[] { "fitting room", "fitting rooms", "changing room", "changing rooms", "cabine d'essayage", "cabines d'essayage", "cabine", "cabines" }),
        (RoomTypes.Shop, new[] { "sales floor", "shop floor", "showroom", "surface de vente" }),
        (RoomTypes.Closet, new[] { "walk-in closet", "walk in closet", "closet", "dressing", "wardrobe" }),
        (RoomTypes.Bar, new[] { "bar counter", "home bar", "bar" }),
        (RoomTypes.Club, new[] { "dance floor", "dancefloor", "piste de danse" }),
        (RoomTypes.Vip, new[] { "vip room", "vip area", "vip", "carré vip", "carre vip" }),
        (RoomTypes.Storage, new[] { "storage", "storeroom", "stock room", "réserve", "reserve", "cellar", "cave" }),
        (RoomTypes.Laundry, new[] { "laundry", "buanderie" }),
        (RoomTypes.Garage, new[] { "garage" }),
        (RoomTypes.Gym, new[] { "gym", "fitness", "salle de sport" }),
        (RoomTypes.Reception, new[] { "reception", "lobby", "accueil" }),
    };

    // the kind of place and the rooms it has when the prompt names none
    static readonly (string Kind, string[] Words, string[] Rooms)[] Kinds =
    {
        ("nightclub", new[] { "nightclub", "night club", "club", "discothèque", "discotheque", "boîte de nuit", "boite de nuit" }, new[] { RoomTypes.Club, RoomTypes.Bar, RoomTypes.Vip, RoomTypes.Toilet, RoomTypes.Toilet, RoomTypes.Storage }),
        ("restaurant", new[] { "restaurant", "diner", "café", "cafe", "bistro" }, new[] { RoomTypes.Dining, RoomTypes.Kitchen, RoomTypes.Bar, RoomTypes.Toilet, RoomTypes.Storage }),
        ("trap house", new[] { "trap house", "trap", "squat", "crack house", "drug" }, new[] { RoomTypes.Living, RoomTypes.Kitchen, RoomTypes.Bedroom, RoomTypes.Bathroom, RoomTypes.Storage }),
        ("penthouse", new[] { "penthouse" }, new[] { RoomTypes.Living, RoomTypes.Kitchen, RoomTypes.Dining, RoomTypes.Bedroom, RoomTypes.Bedroom, RoomTypes.Bathroom, RoomTypes.Bathroom, RoomTypes.Closet }),
        ("office", new[] { "office building", "offices", "agency", "agence", "company", "entreprise" }, new[] { RoomTypes.Reception, RoomTypes.Office, RoomTypes.Office, RoomTypes.Office, RoomTypes.Toilet, RoomTypes.Storage }),
        ("house", new[] { "house", "maison", "villa", "mansion", "manoir" }, new[] { RoomTypes.Living, RoomTypes.Kitchen, RoomTypes.Dining, RoomTypes.Bedroom, RoomTypes.Bedroom, RoomTypes.Bathroom, RoomTypes.Toilet }),
        ("apartment", new[] { "apartment", "apartement", "appartement", "flat", "studio", "loft", "condo" }, new[] { RoomTypes.Living, RoomTypes.Kitchen, RoomTypes.Bedroom, RoomTypes.Bathroom }),
        ("shop", new[] { "clothing store", "clothes store", "clothing shop", "clothes shop", "boutique", "shop", "store", "magasin", "supermarket", "superette", "convenience", "épicerie", "epicerie", "liquor", "pharmacy", "pharmacie" }, new[] { RoomTypes.Shop, RoomTypes.Storage, RoomTypes.Office, RoomTypes.Toilet }),
        ("gym", new[] { "gym", "salle de sport", "fitness club" }, new[] { RoomTypes.Gym, RoomTypes.Reception, RoomTypes.Toilet, RoomTypes.Toilet, RoomTypes.Storage }),
        ("garage", new[] { "workshop", "garage", "atelier", "mechanic" }, new[] { RoomTypes.Garage, RoomTypes.Office, RoomTypes.Toilet, RoomTypes.Storage }),
    };

    static readonly string[] Colours = { "black", "white", "grey", "gray", "beige", "cream", "brown", "red", "dark red", "burgundy", "blue", "navy", "dark blue", "green", "dark green", "emerald", "olive", "yellow", "gold", "orange", "pink", "purple", "violet", "teal",
        "noir", "blanc", "gris", "beige", "marron", "rouge", "bleu", "vert", "vert foncé", "jaune", "doré", "rose", "violet" };
    static readonly string[] FloorWords = { "marble", "wood", "wooden", "parquet", "tile", "tiles", "tiled", "carpet", "concrete", "linoleum", "vinyl", "stone", "laminate", "marbre", "bois", "carrelage", "moquette", "béton", "beton" };
    static readonly string[] WallWords = { "plaster", "wallpaper", "brick", "concrete", "wood", "panel", "panelling", "paneling", "marble", "tile", "stone", "papier peint", "brique", "béton", "beton", "lambris" };

    /// <summary>Things people ask for by name, and the words the game's model names use for them.</summary>
    static readonly (string[] Words, string[] Names)[] WantedWords =
    {
        (new[] { "pool table", "billiard", "billard", "snooker" }, new[] { "pooltable", "pool_table", "snooker" }),
        (new[] { "piano" }, new[] { "piano" }),
        (new[] { "jacuzzi", "hot tub", "spa bath" }, new[] { "jacuzzi", "hottub", "hot_tub" }),
        (new[] { "aquarium", "fish tank" }, new[] { "aquarium", "fishtank", "fish_tank" }),
        (new[] { "dj booth", "dj desk", "dj" }, new[] { "dj_deck", "djdeck", "dj_booth", "_dj_" }),
        (new[] { "arcade", "arcade machine", "borne" }, new[] { "arcade" }),
        (new[] { "fireplace", "cheminée", "cheminee" }, new[] { "fireplace" }),
        (new[] { "safe", "coffre-fort", "coffre fort" }, new[] { "safe_" }),
        (new[] { "punching bag", "sac de frappe" }, new[] { "punchbag", "punching" }),
        (new[] { "bunk bed", "lits superposés" }, new[] { "bunkbed", "bunk_bed" }),
    };

    public static InteriorBrief Parse(string prompt)
    {
        var b = new InteriorBrief { Prompt = prompt ?? "" };
        var t = " " + Regex.Replace((prompt ?? "").ToLowerInvariant(), @"[,;.\n!?]+", " , ") + " ";
        t = Regex.Replace(t, @"\s+", " ");

        // the kind of place
        (string Kind, string[] Words, string[] Rooms) kind = Kinds.FirstOrDefault(k => k.Words.Any(w => Has(t, w)));
        b.Kind = kind.Kind ?? "apartment";

        // counted rooms: "three bedrooms", "2 bathrooms", "a kitchen"
        var counts = new Dictionary<string, int>();
        var taken = new List<(int, int)>();
        foreach (var (type, words) in RoomWords)
            foreach (var w in words.OrderByDescending(w => w.Length))
                foreach (Match m in Regex.Matches(t, @"(?:\b(\d+|" + string.Join("|", Numbers.Keys) + @")\s+(?:[a-zé\-]+\s+){0,2})?\b" + Regex.Escape(w) + @"\b"))
                {
                    int s = m.Index + m.Value.LastIndexOf(w, StringComparison.Ordinal);
                    if (taken.Any(r => s < r.Item2 && s + w.Length > r.Item1)) continue; // "dining" inside "dining room" counted once
                    taken.Add((s, s + w.Length));
                    int n = 1;
                    if (m.Groups[1].Success) n = int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : Numbers[m.Groups[1].Value];
                    counts[type] = Math.Max(counts.TryGetValue(type, out var c) ? c : 0, Math.Clamp(n, 1, 12));
                }
        // the bar of a nightclub / restaurant is a room, a "bar" in an apartment is part of the living room
        if (b.Kind == "apartment" && counts.ContainsKey(RoomTypes.Bar) && Has(t, "home bar")) counts.Remove(RoomTypes.Bar);

        var list = new List<string>();
        foreach (var (type, n) in counts) for (int i = 0; i < n; i++) list.Add(type);
        // the kind's usual rooms fill in what was not named
        foreach (var r in kind.Rooms ?? Kinds.First(k => k.Kind == "apartment").Rooms)
            if (list.Count(x => x == r) < (kind.Rooms ?? Array.Empty<string>()).Count(x => x == r) && !counts.ContainsKey(r)) list.Add(r);
        if (list.Count == 0) list.AddRange(new[] { RoomTypes.Living, RoomTypes.Kitchen, RoomTypes.Bedroom, RoomTypes.Bathroom });
        // bedrooms get a bathroom when none was asked for in a home
        if (!counts.ContainsKey(RoomTypes.Bathroom) && list.Contains(RoomTypes.Bedroom) && !list.Contains(RoomTypes.Bathroom)) list.Add(RoomTypes.Bathroom);

        foreach (var g in list.GroupBy(x => x))
        {
            int i = 0, n = g.Count();
            foreach (var type in g) b.Rooms.Add(new RoomRequest { Type = type, Name = n > 1 ? $"{type}_{++i}" : type, Asked = counts.ContainsKey(type) });
        }
        // the main room first (it gets the entrance)
        string main = b.Kind switch { "shop" => RoomTypes.Shop, "nightclub" => RoomTypes.Club, "restaurant" => RoomTypes.Dining, "office" => RoomTypes.Reception, "gym" => RoomTypes.Gym, "garage" => RoomTypes.Garage, _ => RoomTypes.Living };
        b.Rooms = b.Rooms.OrderBy(r => r.Type == main ? 0 : 1)
            .ThenBy(r => r.Type is RoomTypes.Toilet or RoomTypes.Bathroom or RoomTypes.Storage or RoomTypes.Closet or RoomTypes.Laundry ? 1 : 0)
            .ThenByDescending(r => r.EffectiveArea).ToList();

        // objects named in the prompt
        foreach (var (words, names) in WantedWords)
            if (words.Any(w => Has(t, w))) b.Wanted.Add(names);

        // style
        var st = b.Style;
        st.Walls = Phrase(t, WallWords, new[] { "wall", "walls", "mur", "murs" });
        st.Floor = Phrase(t, FloorWords, new[] { "floor", "floors", "flooring", "sol", "sols" });
        st.Ceiling = Phrase(t, Array.Empty<string>(), new[] { "ceiling", "ceilings", "plafond" });
        bool lux = Has(t, "luxury") || Has(t, "luxurious") || Has(t, "luxe") || Has(t, "penthouse") || Has(t, "mansion") || Has(t, "high-end") || Has(t, "haut de gamme");
        bool poor = Has(t, "dirty") || Has(t, "trap") || Has(t, "squat") || Has(t, "abandoned") || Has(t, "sale") || Has(t, "abandonné") || Has(t, "old") || Has(t, "run-down");
        st.Luxury = lux ? 0.9f : poor ? 0.1f : 0.5f;
        st.Dirt = poor ? 0.9f : lux ? 0.05f : 0.25f;
        st.CeilingHeight = lux ? 3.4f : b.Kind == "nightclub" ? 4.5f : b.Kind is "garage" or "gym" ? 4f : 3f;
        if (Has(t, "warm") || Has(t, "gold") || Has(t, "chaud") || Has(t, "doré") || Has(t, "cosy") || Has(t, "cozy")) st.LightKelvin = 2700;
        else if (Has(t, "cold") || Has(t, "neon") || Has(t, "froid") || Has(t, "hospital") || Has(t, "clinical")) st.LightKelvin = 6000;
        else if (poor) st.LightKelvin = 4500;
        st.Windows = Has(t, "floor-to-ceiling") || Has(t, "floor to ceiling") || Has(t, "baie vitrée") || Has(t, "baies vitrées") || Has(t, "panoramic") || Has(t, "large windows") || Has(t, "big windows") ? 2
            : Has(t, "no window") || Has(t, "no windows") || Has(t, "windowless") || Has(t, "sans fenêtre") || Has(t, "sans fenetre") || b.Kind is "nightclub" or "garage" ? 0 : 1;
        if (b.Kind == "nightclub") st.LightColour = Has(t, "red") || Has(t, "rouge") ? "red" : "purple";
        foreach (var c in new[] { "red", "blue", "purple", "pink", "green", "violet", "rouge", "bleu", "rose" })
            if (Regex.IsMatch(t, $@"\b{c}\s+(light|lights|lighting|neon|lumière|lumieres|lumières)\b")) st.LightColour = c;

        // floor-area hints: "big", "small", "huge"
        float scale = Has(t, "huge") || Has(t, "immense") || Has(t, "grand ") ? 1.4f : Has(t, "big") || Has(t, "large") || Has(t, "spacious") || Has(t, "spacieux") ? 1.2f : Has(t, "small") || Has(t, "tiny") || Has(t, "petit") ? 0.75f : 1f;
        if (lux) scale *= 1.15f;
        foreach (var r in b.Rooms) r.Area = RoomTypes.DefaultArea(r.Type) * scale;
        foreach (Match m in Regex.Matches(t, @"(\d{2,4})\s*(m2|m²|sqm|square met)")) { float total = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); float k = total / b.TotalArea; foreach (var r in b.Rooms) r.Area *= k; }
        return b;
    }

    static bool Has(string t, string w) => Regex.IsMatch(t, @"(^|[\s,])" + Regex.Escape(w) + @"([\s,]|$)");

    /// <summary>The words describing one surface: "dark green walls" → "dark green"; "marble floors" → "marble".</summary>
    static string Phrase(string t, string[] materials, string[] nouns)
    {
        foreach (var noun in nouns)
        {
            // "<adjectives> walls" (English) or "murs <adjectives>" (French)
            var m = Regex.Match(t, @"((?:[a-zéèêàç\-]+\s+){1,3})" + Regex.Escape(noun) + @"\b");
            var fr = Regex.Match(t, @"\b" + Regex.Escape(noun) + @"\s+((?:en\s+|de\s+)?(?:[a-zéèêàç\-]+\s*){1,3})");
            foreach (var g in new[] { m.Success ? m.Groups[1].Value : null, fr.Success ? fr.Groups[1].Value : null })
            {
                if (g == null) continue;
                var words = g.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w != "," && !Stop.Contains(w)).ToList();
                var keep = words.Where(w => materials.Contains(w) || Colours.Contains(w) || w is "dark" or "light" or "pale" or "foncé" or "clair" or "polished" or "glossy" or "old" or "dirty" or "worn").ToList();
                if (keep.Count > 0) return string.Join(" ", keep);
            }
        }
        // a material word anywhere ("marble" with no noun)
        return materials.FirstOrDefault(w => Has(t, w)) ?? "";
    }

    static readonly HashSet<string> Stop = new() { "and", "with", "the", "a", "an", "et", "avec", "le", "la", "les", "des", "du", "de" };
}
