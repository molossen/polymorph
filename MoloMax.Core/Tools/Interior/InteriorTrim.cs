using System.Numerics;
using MoloMax.Core.Modifiers;

namespace MoloMax.Core.Tools.Interior;

/// <summary>
/// The trim of a generated interior, varied by the look of the place and the seed: which skirting board and door casing
/// it gets, and which open doorways (the ones without a door leaf) get a curved head: round arch, flat arch, or pointed.
/// </summary>
public static class InteriorTrim
{
    /// <summary>Doorway heads to ask for (0 = auto, from the place).</summary>
    public static readonly string[] HeadNames = { "Auto (from the place)", "Straight (doors)", "Round arches", "Flat arches", "Pointed arches", "Mixed arches" };
    /// <summary>How many doorways become arches (0 = auto).</summary>
    public static readonly string[] AmountNames = { "Auto", "A few", "Half", "Every shared room", "Every doorway (no doors)" };
    /// <summary>Skirting to ask for: 0 auto, 1..7 the finisher's styles, 8 varied per room, 9 none.</summary>
    public static readonly string[] SkirtingNames = { "Auto (from the place)", "Rounded", "Square", "Modern thin", "Chamfered", "Classic ogee", "Stepped", "Tall cove", "Varied per room", "None" };
    /// <summary>Door / window casing to ask for: 0 auto, 1..5 the finisher's styles, 6 varied per opening, 7 none.</summary>
    public static readonly string[] FrameNames = { "Auto (from the place)", "Flat", "Moulded", "Modern thin", "Classic wide", "Rounded", "Varied per opening", "None" };

    /// <summary>Textures of the skirting and casings: the game's own skirting textures, from fresh paint to peeling.</summary>
    public static readonly string[] TextureNames = { "Auto (from the condition)", "Plain colour", "Fresh paint", "Old paint", "Peeling paint", "Derelict", "Dark wood", "Old wood", "Classic wood" };

    /// <summary>The game textures of each kind (diffuse names in the material library), how they sit on the board
    /// (Rotate: the image's long side runs along the board) and whether a colour may tint them (paint, not wood).</summary>
    public static readonly (string Tex, bool Rotate)[][] TextureSets =
    {
        Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>(),
        new[] { ("xj_vdlcex1_skirtingwhite01", false), ("dlc_h3_ak_skirting_01_ab", false) },
        new[] { ("mh_v_skirting_d", false), ("ss_v_skirting2", false), ("gz_v_mo_skirting", false) },
        new[] { ("mh_v_lest_doorframe_d", true), ("ss_v_skirting2", false) },
        new[] { ("jd_dlc_h3_arcade_derelict_office_skirting_d", false), ("mh_v_lest_doorframe_d", true) },
        new[] { ("xj_vdlcex1_skirtingwood_off01", false), ("gz_dlc_sm_skirtingwood", false) },
        new[] { ("mh_v_jan_doorframe_d", false), ("gz_dlc_sm_skirtingwood", false) },
        new[] { ("mh_v_trev_skirting_d", false), ("xj_vdlcex1_skirtingwood_off01", false) },
    };
    public static bool IsWood(int kind) => kind >= 6;

    /// <summary>The texture kind for a place: wood when a wood colour is asked, else paint aged with the condition
    /// (0 very classy .. 0.9 dirty): fresh, old (the usual: a skirting is never new), peeling, derelict.</summary>
    public static int TextureKind(int asked, float dirt, Vector3? colour, int seed)
    {
        if (asked > 0) return asked;
        if (colour is { } c && IsWoodColour(c)) return dirt > 0.6f ? 7 : 6;
        if (dirt < 0.05f) return 2;
        if (dirt < 0.3f) return new Random(seed).NextDouble() < 0.5 ? 2 : 3;
        if (dirt < 0.7f) return 3;
        return new Random(seed).NextDouble() < 0.5 ? 4 : 5;
    }
    static bool IsWoodColour(Vector3 c) => c.X > c.Y + 0.05f && c.Y > c.Z + 0.03f && c.X < 0.7f;

    /// <summary>One texture of a kind (by seed): its diffuse name and whether it runs rotated; null for plain colour.</summary>
    public static (string Tex, bool Rotate)? Texture(int kind, int seed)
    {
        if (kind < 2 || kind >= TextureSets.Length) return null;
        var set = TextureSets[kind];
        return set[(int)((uint)(seed * 2654435761u) % (uint)set.Length)];
    }

    /// <summary>What the prompt asks for, in the same numbering as the lists above (0 = not said).</summary>
    public sealed record Wish(int Head, int Amount, int Skirting, int Frame, Vector3? SkirtingColour = null, Vector3? FrameColour = null, int Texture = 0);

    /// <summary>The usual off-white of skirting boards and casings.</summary>
    public static readonly Vector3 DefaultColour = new(0.85f, 0.83f, 0.8f);

    static readonly (string[] Words, Vector3 C)[] Colours =
    {
        (new[] { "white", "blanc", "blanche", "blanches", "blancs" }, new(0.93f, 0.92f, 0.9f)),
        (new[] { "cream", "ivory", "crème", "ivoire" }, new(0.9f, 0.86f, 0.76f)),
        (new[] { "black", "noir", "noire", "noires", "noirs" }, new(0.07f, 0.07f, 0.07f)),
        (new[] { "grey", "gray", "gris", "grise", "grises" }, new(0.45f, 0.45f, 0.46f)),
        (new[] { "dark grey", "anthracite", "gris foncé" }, new(0.2f, 0.2f, 0.21f)),
        (new[] { "oak", "wood", "wooden", "chêne", "bois" }, new(0.55f, 0.38f, 0.22f)),
        (new[] { "walnut", "dark wood", "noyer", "bois foncé" }, new(0.3f, 0.19f, 0.11f)),
        (new[] { "gold", "golden", "doré", "dorée", "dorées", "dorés" }, new(0.75f, 0.6f, 0.3f)),
        (new[] { "navy", "bleu marine" }, new(0.1f, 0.14f, 0.28f)),
        (new[] { "green", "vert", "verte", "vertes", "verts" }, new(0.2f, 0.33f, 0.24f)),
    };

    /// <summary>A colour said next to one of the nouns ("black skirting", "plinthes noires", "walnut door frames").</summary>
    static Vector3? ColourNear(string t, string[] nouns)
    {
        // longest words first so "dark grey" beats "grey"
        foreach (var (words, c) in Colours.OrderByDescending(x => x.Words.Max(w => w.Length)))
            foreach (var w in words)
                foreach (var n in nouns)
                    if (Has(t, w + " " + n) || Has(t, n + " " + w) || Has(t, n + " en " + w) || Has(t, n + " de couleur " + w)) return c;
        return null;
    }

    static bool Has(string t, string w) => System.Text.RegularExpressions.Regex.IsMatch(t, @"(^|[\s,.;])" + System.Text.RegularExpressions.Regex.Escape(w) + @"([\s,.;]|$)");

    /// <summary>Reads the trim from the prompt (English and French): "arched doorways", "flat arches", "gothic arches",
    /// "no arches", "tall skirting", "plinthes fines", "moulded door frames"...</summary>
    public static Wish ReadPrompt(string text)
    {
        var t = " " + (text ?? "").ToLowerInvariant() + " ";
        bool Any(params string[] ws) => ws.Any(w => Has(t, w));
        int head = 0;
        if (Any("no arches", "no arch", "sans arc", "sans arcs", "pas d'arc", "pas d'arcs", "square doorways")) head = 1;
        else if (Any("pointed arch", "pointed arches", "gothic arch", "gothic arches", "ogive", "ogives", "arc brisé", "arcs brisés", "arc gothique", "arcs gothiques", "en ogive")) head = 4;
        else if (Any("flat arch", "flat arches", "segmental arch", "segmental arches", "arc surbaissé", "arcs surbaissés", "arc plat", "arcs plats")) head = 3;
        else if (Any("mixed arches", "arcs variés", "arcs mélangés")) head = 5;
        else if (Any("arch", "arches", "arched", "arched doorways", "archways", "archway", "round arch", "round arches", "arc", "arcs", "en arc", "arc rond", "arcs ronds", "voûte", "voûtes", "voutes")) head = 2;
        int amount = 0;
        if (Any("every doorway", "all doorways", "everywhere", "toutes les portes", "tous les passages", "partout")) amount = 4;
        else if (Any("a few arches", "quelques arcs")) amount = 1;
        int sk = 0;
        if (Any("no skirting", "no baseboards", "sans plinthe", "sans plinthes")) sk = 9;
        else if (Any("tall skirting", "high skirting", "plinthes hautes", "plinthe haute", "grandes plinthes")) sk = 7;
        else if (Any("moulded skirting", "molded skirting", "classic skirting", "plinthes moulurées", "plinthe moulurée", "plinthes classiques")) sk = 5;
        else if (Any("thin skirting", "modern skirting", "plinthes fines", "plinthe fine", "plinthes modernes")) sk = 3;
        else if (Any("square skirting", "plinthes carrées", "plinthes droites")) sk = 2;
        else if (Any("varied skirting", "plinthes variées")) sk = 8;
        int fr = 0;
        if (Any("no door frames", "no frames", "sans encadrement", "sans encadrements", "sans chambranle", "sans chambranles")) fr = 7;
        else if (Any("classic frames", "classic door frames", "wide frames", "encadrements classiques", "chambranles classiques", "encadrements larges")) fr = 4;
        else if (Any("moulded frames", "molded frames", "moulded door frames", "encadrements moulurés", "chambranles moulurés")) fr = 2;
        else if (Any("thin frames", "modern frames", "modern door frames", "encadrements fins", "encadrements modernes")) fr = 3;
        else if (Any("varied frames", "encadrements variés")) fr = 6;
        var skC = ColourNear(t, new[] { "skirting", "skirting boards", "baseboards", "baseboard", "plinthes", "plinthe" });
        var frC = ColourNear(t, new[] { "door frames", "frames", "door frame", "casings", "trim", "encadrements", "encadrement", "chambranles", "chambranle" });
        int tex = 0;
        if (Any("peeling paint", "peeling skirting", "peinture écaillée", "peinture qui s'écaille", "écaillée", "écaillées")) tex = 4;
        else if (Any("derelict", "abandoned", "abandonné", "abandonnée", "délabré", "délabrée")) tex = 5;
        else if (Any("old skirting", "old skirting boards", "vieilles plinthes", "vieille plinthe", "plinthes anciennes", "plinthes usées", "worn skirting")) tex = 3;
        else if (Any("new skirting", "fresh paint", "plinthes neuves", "peinture neuve")) tex = 2;
        else if (Any("wooden skirting", "wood skirting", "plinthes en bois", "plinthe en bois", "wooden frames", "encadrements en bois")) tex = 6;
        return new Wish(head, amount, sk, fr, skC, frC, tex);
    }

    /// <summary>The finisher's settings for a skirting / frame choice (auto = the place's style): (on, style 0 = varied).</summary>
    public static (bool On, int Style) SkirtingSetting(int choice, int auto) => choice switch { 0 => (true, auto), 8 => (true, 0), 9 => (false, auto), _ => (true, choice) };
    public static (bool On, int Style) FrameSetting(int choice, int auto) => choice switch { 0 => (true, auto), 6 => (true, 0), 7 => (false, auto), _ => (true, choice) };
    /// <summary>Skirting style (1..7, as the room finisher numbers them) and casing style (1..5) for a place.</summary>
    public static (int Skirting, int Frame) Styles(string look, float luxury, int seed)
    {
        var rng = new Random(seed * 7919 + 13);
        int Pick(params int[] xs) => xs[rng.Next(xs.Length)];
        return (look ?? "") switch
        {
            "mansion" or "city hall" => (Pick(5, 6, 7), Pick(4, 2)),
            "hotel" => (Pick(5, 7, 1), Pick(4, 2, 5)),
            "house" => luxury > 0.6f ? (Pick(5, 7, 6), Pick(2, 4, 5)) : (Pick(1, 2, 4, 7), Pick(1, 5, 2, 3)),
            "office" or "bank" or "clinic" or "police station" => (Pick(3, 2, 4), Pick(3, 1)),
            "jewelry store" or "clothing store" => (Pick(3, 2, 5), Pick(3, 2, 1)),
            "convenience store" => (Pick(2, 3), Pick(1, 3)),
            _ => luxury > 0.7f ? (Pick(5, 6, 7), Pick(2, 4)) : luxury < 0.35f ? (Pick(2, 3, 4), Pick(1, 3)) : (Pick(1, 2, 4, 6, 7), Pick(1, 2, 3, 5)),
        };
    }

    /// <summary>
    /// Curved heads on the open inner doorways (shared rooms; bedrooms and bathrooms keep their door): the share and the shapes follow the look (a mansion has many
    /// round arches, an office a few flat ones). The street door, windows and doorways with a leaf stay straight.
    /// Returns how many openings were shaped.
    /// </summary>
    public static int ShapeOpenings(InteriorLayoutResult lay, Func<PlanOpening, bool> hasDoor, string look, float luxury, int seed, int head = 0, int amount = 0)
    {
        var rng = new Random(seed * 104729 + 7);
        float share; OpeningShape[] shapes;
        switch (look ?? "")
        {
            case "mansion": share = 0.8f; shapes = new[] { OpeningShape.Arch, OpeningShape.Arch, OpeningShape.Segmental }; break;
            case "city hall": share = 0.7f; shapes = new[] { OpeningShape.Arch, OpeningShape.Segmental }; break;
            case "hotel": share = 0.6f; shapes = new[] { OpeningShape.Arch, OpeningShape.Segmental }; break;
            case "house": share = 0.5f; shapes = luxury > 0.6f ? new[] { OpeningShape.Arch, OpeningShape.Segmental } : new[] { OpeningShape.Segmental, OpeningShape.Arch, OpeningShape.Rectangle }; break;
            case "office" or "bank" or "clinic" or "police station" or "convenience store": share = 0.2f; shapes = new[] { OpeningShape.Segmental }; break;
            default: share = 0.25f + 0.4f * Math.Clamp(luxury, 0, 1); shapes = new[] { OpeningShape.Arch, OpeningShape.Segmental, OpeningShape.Arch, OpeningShape.Gothic }; break;
        }
        // one shape for the whole place most of the time (a house keeps its style), mixed now and then
        var main = shapes[rng.Next(shapes.Length)];
        bool mixed = rng.NextDouble() < 0.3;
        // what was asked wins over the place's habits
        switch (head)
        {
            case 1: foreach (var o in lay.Plan.Openings) o.Shape = OpeningShape.Rectangle; return 0;
            case 2: main = OpeningShape.Arch; mixed = false; break;
            case 3: main = OpeningShape.Segmental; mixed = false; break;
            case 4: main = OpeningShape.Gothic; mixed = false; break;
            case 5: shapes = new[] { OpeningShape.Arch, OpeningShape.Segmental, OpeningShape.Gothic }; mixed = true; break;
        }
        if (head >= 2 && amount == 0) share = MathF.Max(share, 0.75f);
        share = amount switch { 1 => 0.3f, 2 => 0.5f, 3 or 4 => 1.01f, _ => share };
        bool keepPrivate = amount != 4;
        bool forced = head >= 2 && head <= 4;
        int n = 0;
        foreach (var op in lay.Plan.Openings)
        {
            op.Shape = OpeningShape.Rectangle;
            if (op.Window || hasDoor(op) || !Inner(lay, op)) continue;
            if (op.Width < 0.8f || op.Height < 1.9f) continue;
            var rooms = RoomsAt(lay, op);
            // bedrooms, bathrooms, closets keep a door: arches open the shared rooms
            if (keepPrivate && rooms.Any(r => Private.Contains(r.Type))) continue;
            if (rng.NextDouble() >= share) continue;
            var s = mixed ? shapes[rng.Next(shapes.Length)] : main;
            // a curved head stands a little higher than a door, under the ceiling
            float ceil = rooms.Select(r => r.Plan.Height).DefaultIfEmpty(3f).Min();
            float h = s == OpeningShape.Segmental ? op.Height : MathF.Max(op.Height, MathF.Min(op.Height + 0.3f, ceil - 0.3f - op.Sill));
            // a head springing too low (a narrow doorway under a low ceiling): a flat arch instead
            // (asked for: kept, the head rises as high as the ceiling lets it)
            if (forced && s != OpeningShape.Segmental) h = MathF.Max(h, MathF.Min(ceil - 0.2f - op.Sill, op.Height + 0.6f));
            else if (s == OpeningShape.Arch && h - op.Width * 0.5f < 1.7f) { s = OpeningShape.Segmental; h = op.Height; }
            else if (s == OpeningShape.Gothic && h - op.Width * 0.866f < 1.7f) { s = OpeningShape.Segmental; h = op.Height; }
            op.Shape = s; op.Height = h;
            if (s != OpeningShape.Rectangle) n++;
        }
        return n;
    }

    static readonly HashSet<string> Private = new() { RoomTypes.Bedroom, RoomTypes.Bathroom, RoomTypes.Toilet, RoomTypes.Closet, RoomTypes.Storage, RoomTypes.Laundry, RoomTypes.Fitting, RoomTypes.Vip, RoomTypes.Garage };

    static List<LaidRoom> RoomsAt(InteriorLayoutResult lay, PlanOpening op)
    {
        var p = new Vector2(op.X, op.Y);
        return lay.Rooms.Where(r => r.Doors.Any(d => Vector2.Distance(d.At, p) < 0.3f)).ToList();
    }

    /// <summary>A doorway between two rooms of the plan (not the street door).</summary>
    public static bool Inner(InteriorLayoutResult lay, PlanOpening op)
    {
        var p = new Vector2(op.X, op.Y);
        return lay.Rooms.Count(r => r.Doors.Any(d => Vector2.Distance(d.At, p) < 0.3f)) >= 2;
    }
}
