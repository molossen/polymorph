using System.Numerics;
using System.Text.RegularExpressions;

namespace MoloMax.Core.Tools.Interior;

/// <summary>
/// Game props sorted by what they are for (sofa, coffee table, nightstand, ceiling light...): names and sizes, from the props
/// learnt in the game's rooms and, for what the rooms never show alone (decor, lamps, ceiling lights), from the game's models.
/// </summary>
public sealed class RoleBook
{
    public readonly Dictionary<string, List<PropStat>> ByRole = new();
    /// <summary>A home (house, mansion, apartment): the game's home furniture first, never office, shop, hospital,
    /// casino or yacht pieces.</summary>
    public bool Home;
    static readonly string[] HomePrefix = { "v_res_", "apa_mp_h_", "apa_p_h_", "hei_heist_", "ex_mp_h_", "ex_p_h_", "v_ilev_", "v_49_", "v_57_", "v_54_", "hei_v_", "apa_v_" };
    static readonly Regex NotHome = new(@"^(v_corp_|ch_|prop_venice|v_med_|sf_|ex_prop_offchair|ex_prop_exec_bed|v_ret_|prop_ff_|v_ind_|gr_|bkr_|xm_|ba_|vw_|tr_|prop_bar_|imp_|prop_off|v_club|prop_yacht|h4_|prop_ld_farm|m2\d_|prop_chint|prop_ch_|ex_prop_|v_serv_|prop_cs_|prop_tool|prop_box)|offchair|office|chair_?office|_off_|swivel|steel|industrial|hospital|_med_|casino|yacht", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    sealed record Role(string Name, Regex Rx, Func<Vector3, bool> Size);

    static Regex X(string p) => new(p, RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static float L(Vector3 s) => MathF.Max(s.X, s.Y);
    static float W(Vector3 s) => MathF.Min(s.X, s.Y);

    static readonly Role[] Roles =
    {
        new("bed", X(@"^(?!.*(chest|drawer|table|light|lamp|rug|art|side|cover|pillow|sheet|throw|bunk)).*(bed(_|\d|$)|_bed_|bed_double|double_bed|single_bed|bedframe)"), s => L(s) is > 1.8f and < 3.3f && W(s) > 1.2f && s.Z is > 0.3f and < 1.8f),
        new("nightstand", X(@"bedside|nightstand|night_stand|bed_?table|bedsidetable"), s => L(s) is > 0.3f and < 0.8f && s.Z is > 0.35f and < 0.8f),
        new("wardrobe", X(@"^(?!.*(art|rail|door)).*(wardrobe|armoire)"), s => s.Z > 1.5f && L(s) is > 0.6f and < 2.6f),
        new("dresser", X(@"^(?!.*(art|bed_chest|tool|ice|medic|tea|treasure)).*(dresser|drawer|chest)"), s => s.Z is > 0.5f and < 1.4f && L(s) is > 0.6f and < 2.2f),
        new("sofa", X(@"sofa|couch|settee"), s => L(s) is > 1.5f and < 3.4f && W(s) is > 0.6f and < 1.3f && s.Z is > 0.5f and < 1.2f),
        new("armchair", X(@"armchair|chairarm|easychair|easy_chair|lounge_?chair|club_?chair"), s => L(s) is > 0.55f and < 1.2f && s.Z is > 0.6f and < 1.3f),
        new("coffee", X(@"coffee|ctable|coftable|tab_?coffee|table_?low|lowtable"), s => s.Z is > 0.2f and < 0.6f && L(s) is > 0.5f and < 1.8f),
        new("tvstand", X(@"^(?!.*(cctv|studio|control|desk)).*(media|tv_?stand|tvunit|tv_?cab|tv_?table|console)"), s => s.Z is > 0.3f and < 0.9f && L(s) is > 0.9f and < 2.6f),
        new("tv", X(@"^(?!.*(bracket|studio|scr_|screen|cctv|stand|table|cab)).*(tv_?flat|television|_tv(_|\d|$)|flat_?tv)"), s => L(s) is > 0.7f and < 2.2f && W(s) < 0.45f && s.Z is > 0.4f and < 1.4f),
        new("dtable", X(@"din.*table|dining|table_?din|table(_|\d|$)"), s => s.Z is > 0.65f and < 0.85f && L(s) is > 1.1f and < 2.8f && W(s) > 0.7f),
        new("dchair", X(@"din.*chair|dinechair|dining_?chair|chair(_|\d|$)"), s => s.Z is > 0.75f and < 1.15f && L(s) is > 0.38f and < 0.7f),
        new("desk", X(@"^(?!.*(lamp|chair|draw|tidy|decal|detail|sign)).*desk"), s => s.Z is > 0.65f and < 1.45f && L(s) is > 0.9f and < 3.1f && W(s) < 1.3f),
        new("ochair", X(@"offchair|off_?chair|office.*chair|chair_?off|deskchair|desk_?chair|swivel"), s => L(s) is > 0.45f and < 0.9f && s.Z > 0.75f),
        new("floorlamp", X(@"lampstand|floor_?lamp|lamp_?floor|standlamp|stand_?lamp|lamp_?stand"), s => s.Z > 1.1f && L(s) < 0.9f),
        new("tablelamp", X(@"lamptable|table_?lamp|lamp_?table|lit_lamp|desk_?lamp"), s => s.Z is > 0.2f and < 0.85f && L(s) < 0.6f),
        new("rug", X(@"rug|carpet|mat_"), s => s.Z < 0.06f && L(s) is > 1.2f and < 4.5f),
        new("plant", X(@"plant|palm|planter|tree_?pot|fern|ficus"), s => s.Z is > 0.6f and < 2.4f && L(s) < 1.2f),
        new("sideboard", X(@"sideboard|side_?board|credenza|buffet|cabinet|commode"), s => s.Z is > 0.5f and < 1.2f && L(s) is > 0.8f and < 2.6f && W(s) < 0.65f),
        new("bookshelf", X(@"bookcase|book_?shelf|shelf_?book|shelving|shelves"), s => s.Z > 1.3f && L(s) is > 0.6f and < 2.6f && W(s) < 0.6f),
        new("fridge", X(@"^(?!.*(door|shelf|magnet|_lod)).*(fridge|refrig)"), s => s.Z > 1.4f && L(s) < 1.3f),
        new("oven", X(@"oven|cooker|stove|hob"), s => s.Z is > 0.6f and < 1.1f && L(s) < 1.3f),
        new("counter", X(@"counter|kit_?unit|kitchen_?unit|worktop|kitch_?cab|cupboard|kitchen"), s => s.Z is > 0.75f and < 1.05f && L(s) is > 0.5f and < 3.2f && W(s) < 0.8f),
        new("ksink", X(@"sink"), s => s.Z is > 0.7f and < 1.1f && L(s) is > 0.5f and < 2.2f),
        new("hood", X(@"hood|extractor"), s => L(s) < 1.4f),
        new("toilet", X(@"toilet|_loo|wc_|lavatory"), s => s.Z is > 0.35f and < 1.2f && L(s) < 1f),
        new("basin", X(@"basin|sink|vanity"), s => s.Z is > 0.15f and < 1.1f && L(s) < 1.6f),
        new("shower", X(@"shower"), s => L(s) is > 0.7f and < 2.2f && s.Z > 1.4f),
        new("bath", X(@"bath(?!room)|bathtub|tub(_|\d|$)"), s => L(s) is > 1.3f and < 2.2f && s.Z is > 0.4f and < 1f),
        new("mirror", X(@"mirror"), s => W(s) < 0.15f && L(s) is > 0.3f and < 1.8f),
        new("wallart", X(@"art|painting|picture|frame|canvas|poster"), s => W(s) < 0.12f && L(s) is > 0.4f and < 2.2f && s.Z is > 0.3f and < 1.6f),
        new("decor", X(@"candle|vase|book_?stack|bowl|sculpt|trinket|ornament|statue|fig|flower|dec_"), s => L(s) is > 0.08f and < 0.6f && s.Z is > 0.05f and < 0.7f),
        new("ceiling", X(@"light_?ceiling|ceiling_?light|ceil_?lamp|ceilinglamp|ceiling_?lamp|pendant|chandelier|lightpendant"), s => L(s) is > 0.2f and < 0.9f && s.Z < 0.9f),
        new("stool", X(@"stool"), s => L(s) < 0.6f && s.Z is > 0.4f and < 1.1f),
        new("barcounter", X(@"^(?!.*(fridge|cooler|stool|chair|light|sign|sink|shelf|glass)).*(bar_?counter|barcounter|bar_?top|bar(_|\d|$))"), s => s.Z is > 0.9f and < 1.3f && L(s) > 1.2f),
        new("speaker", X(@"speaker"), s => s.Z is > 0.5f and < 2.2f && L(s) < 1.2f),
        new("booth", X(@"booth|banquette|seat_?bench"), s => L(s) is > 1.2f and < 4f && s.Z is > 0.6f and < 1.5f),
        new("filing", X(@"filing|file_?cab"), s => s.Z is > 0.5f and < 1.6f && L(s) < 1.1f),
        new("curtain", X(@"curtain|drape"), s => W(s) < 0.35f && L(s) is > 0.3f and < 2.6f && s.Z is > 1.4f and < 3.3f),
        new("sidetable", X(@"side_?table|sidetable|tab_?side|end_?table|tablesml|table_?sml|small_?table"), s => s.Z is > 0.35f and < 0.75f && L(s) is > 0.3f and < 0.9f),
        new("washer", X(@"washing|washer|dryer|mlaundry"), s => s.Z is > 0.7f and < 1.1f && L(s) < 0.9f),
        new("recdesk", X(@"^(?!.*(decal|detail|sign|proxy|elevator|light|lamp|chair|plant|shad|edge|mirr|screen|dam)).*(reception_?desk|receptiondesk|frontdesk|front_?desk|pay_counter|bank_?counter|bankcounter|desk_?rec|info_?desk|lobby_?desk)"), s => s.Z is > 0.8f and < 1.35f && L(s) is > 1.2f and < 6.2f),
        new("bench", X(@"^(?!.*(work|press|weight|gym|tool|muscle|park|lights)).*(bench|waiting|seat_?row|row_?seat|airport_?seat|chairs_?row)"), s => L(s) is > 1.2f and < 3.4f && s.Z is > 0.4f and < 1.2f),
        new("rail", X(@"clothes_?rail|clothesrail|clothes_?rack|garment_?rail"), s => L(s) is > 0.7f and < 2.6f && s.Z is > 1.0f and < 2.3f),
        new("gondola", X(@"^(?!.*(proxy|shadow|door|frame|lod)).*(247_?shelves|247_?shelf|gondola|liq_?shelf|snack_?rack|grocery_?shelf|shelves_?ret)"), s => L(s) is > 0.9f and < 3.4f && s.Z is > 0.9f and < 2.4f),
        new("showcase", X(@"^(?!.*(proxy|shadow|door|frame|lod|dam|broken|smash)).*(jewel_?cab|jewel_?case|jewel_?counter|display_?case|display_?unit|displayc|showcase|vitrine|glass_?case|watch_?case)"), s => L(s) is > 0.6f and < 3f && s.Z is > 0.8f and < 2.4f),
        new("till", X(@"^(?!.*(dam|still|truck)).*(till_0|_till$|shop_till|cashreg|cash_?reg)"), s => L(s) < 0.7f && s.Z < 0.6f),
        new("shopcounter", X(@"pay_counter|shop_?counter|new_j_counter|counter_0\d_glass|ff_counter|_counter_0"), s => s.Z is > 0.8f and < 1.3f && L(s) is > 0.9f and < 3.6f),
        new("shopshelf", X(@"^(?!.*(proxy|shadow|door|frame|glass|dining)).*(shelfrk|shelffloor|shelf_?unit|shelving|shelves|metalshelf)"), s => s.Z > 1.3f && L(s) is > 0.8f and < 3f && W(s) < 0.9f),
    };

    public static readonly string[] RoleNames = Roles.Select(r => r.Name).ToArray();
    public static Regex RoleRegex(string role) => Roles.First(r => r.Name == role).Rx;

    /// <summary>The kind of thing a prop is, from its name and size (null = none of the roles).</summary>
    /// <summary>Pieces of a drug lab or a crime scene: never furniture of an ordinary place.</summary>
    static readonly Regex Never = new(@"ret_ml_|_ml_table|meth|cocaine|coke_|weed_|apecrate", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string RoleOf(string name, Vector3 size)
    {
        if (string.IsNullOrEmpty(name) || Never.IsMatch(name)) return null;
        foreach (var r in Roles) if (r.Rx.IsMatch(name) && r.Size(size)) return r.Name;
        return null;
    }

    /// <summary>Learnt props first; <paramref name="gameSearch"/> gives more game models for a role (name regex) when wanted.</summary>
    public static RoleBook Build(PropCatalogue cat, Func<Regex, IEnumerable<PropStat>> gameSearch = null)
    {
        var book = new RoleBook();
        var seen = new HashSet<string>();
        foreach (var s in cat.ByType.Values.SelectMany(l => l).OrderByDescending(s => s.Count))
        {
            if (!seen.Add(s.Name)) continue;
            var role = RoleOf(s.Name, s.Size);
            if (role == null) continue;
            if (!book.ByRole.TryGetValue(role, out var l)) book.ByRole[role] = l = new();
            l.Add(s);
        }
        // pieces seen only inside the learnt sets (a lobby's desk) count too, once
        foreach (var it in cat.Sets.Values.SelectMany(l => l).SelectMany(st => st.Items))
        {
            var s = new PropStat { Name = it.Name, Type = "set", Count = 1, Min = it.Min, Max = it.Max };
            if (seen.Contains(s.Name)) continue;
            var role = RoleOf(s.Name, s.Size);
            if (role == null) continue;
            seen.Add(s.Name);
            if (!book.ByRole.TryGetValue(role, out var l)) book.ByRole[role] = l = new();
            l.Add(s);
        }
        if (gameSearch != null)
            foreach (var r in Roles)
            {
                book.ByRole.TryGetValue(r.Name, out var l);
                if (l != null && l.Count >= 6 && r.Name is not ("ceiling" or "decor" or "tablelamp" or "wallart" or "mirror" or "hood")) continue;
                foreach (var s in gameSearch(r.Rx) ?? Enumerable.Empty<PropStat>())
                {
                    if (!r.Size(s.Size) || !seen.Add(s.Name)) continue;
                    if (l == null) book.ByRole[r.Name] = l = new();
                    l.Add(s);
                    if (l.Count > 40) break;
                }
            }
        return book;
    }

    static readonly string[] LuxPrefix = { "apa_", "ex_", "sf_", "h4_", "sum_", "imp_", "tr_", "hei_", "xm3_", "m24_", "m25_", "vw_" };
    static readonly string[] PoorPrefix = { "v_res_", "prop_", "v_ind", "v_ret_", "v_16_", "v_24_" };

    /// <summary>One prop for a role, suited to the style (luxury flats get the newer DLC furniture), with a little chance.</summary>
    public PropStat Pick(string role, Random rng, float luxury, Func<PropStat, bool> ok = null)
    {
        if (!ByRole.TryGetValue(role, out var l) || l.Count == 0) return null;
        var c = l.Where(s => ok == null || ok(s)).Select(s =>
        {
            float k = MathF.Log(2 + s.Count) + (float)rng.NextDouble() * 1.2f;
            bool lux = LuxPrefix.Any(p => s.Name.StartsWith(p)), poor = PoorPrefix.Any(p => s.Name.StartsWith(p));
            if (luxury > 0.6f) k += lux ? 1.2f : poor ? -0.6f : 0;
            else if (luxury < 0.35f) k += poor ? 1f : lux ? -0.8f : 0;
            if (Home) { if (NotHome.IsMatch(s.Name)) k -= 4f; else if (HomePrefix.Any(p => s.Name.StartsWith(p))) k += 1.6f; }
            return (s, k);
        }).OrderByDescending(t => t.k).FirstOrDefault();
        return c.s;
    }
}

/// <summary>
/// Furnishes a room the way a designer does: zones built from a template (a bed centred on its wall with a nightstand and a
/// lamp on each side and a rug under it; a sofa facing the TV with the coffee table between them; a table with its chairs
/// round it), furniture backed on the walls and squared to them, door ways and walking space kept, decor on the surfaces,
/// pictures centred on the free walls at eye height, ceiling lights in a grid.
/// </summary>
public sealed class RoomComposer
{
    public readonly LaidRoom Room;
    readonly Vector2 mn, mx;
    readonly RoleBook book;
    readonly Random rng;
    readonly float lux;
    public readonly List<(Vector2 Min, Vector2 Max)> Busy;
    public readonly List<PropPlacement> Placed = new();
    public readonly HashSet<string> Families = new();
    /// <summary>Surfaces something small can stand on: footprint centre, top height, the placement.</summary>
    readonly List<(Vector2 Centre, float Top, Vector2 Size, float Yaw)> surfaces = new();
    /// <summary>Wall stretches taken, with the top of what stands there (pictures go above low furniture only).</summary>
    readonly List<(int Wall, float From, float To, float Top)> wallUse = new();
    readonly int doorWall;

    public RoomComposer(LaidRoom room, Vector2 mn, Vector2 mx, RoleBook book, Random rng, float luxury, List<(Vector2, Vector2)> busy)
    {
        Room = room; this.mn = mn; this.mx = mx; this.book = book; this.rng = rng; lux = luxury; Busy = busy;
        doorWall = room.Doors.Count > 0 ? WallOf(room.Doors[0].At) : 0;
        foreach (var (at, inward, w) in room.Doors) { int wi = WallOf(at); float a = Along(wi, at); wallUse.Add((wi, a - w / 2 - 0.35f, a + w / 2 + 0.35f, 9)); }
        foreach (var win in room.Windows) { int wi = WallOf(win.At); float a = Along(wi, win.At); wallUse.Add((wi, a - win.Width / 2 - 0.1f, a + win.Width / 2 + 0.1f, -win.Sill)); }
    }

    // walls: 0 south (y = min, inward +Y), 1 east (x = max, inward -X), 2 north (y = max, inward -Y), 3 west (x = min, inward +X)
    static readonly Vector2[] Inward = { Vector2.UnitY, -Vector2.UnitX, -Vector2.UnitY, Vector2.UnitX };
    float Len(int w) => w % 2 == 0 ? mx.X - mn.X : mx.Y - mn.Y;
    float Depth(int w) => w % 2 == 0 ? mx.Y - mn.Y : mx.X - mn.X;
    int WallOf(Vector2 p)
    {
        var d = new[] { MathF.Abs(p.Y - mn.Y), MathF.Abs(p.X - mx.X), MathF.Abs(p.Y - mx.Y), MathF.Abs(p.X - mn.X) };
        return Array.IndexOf(d, d.Min());
    }
    /// <summary>Distance along a wall from its start (west end of S/N walls, south end of E/W walls).</summary>
    float Along(int w, Vector2 p) => w % 2 == 0 ? p.X - mn.X : p.Y - mn.Y;
    Vector2 WallPoint(int w, float along) => w switch { 0 => new(mn.X + along, mn.Y), 1 => new(mx.X, mn.Y + along), 2 => new(mn.X + along, mx.Y), _ => new(mn.X, mn.Y + along) };
    static int Opposite(int w) => (w + 2) % 4;

    /// <summary>
    /// Heading that turns the prop's front to <paramref name="dir"/>: the learnt quarter (how Rockstar backs it on a wall), kept
    /// to the quarters that put its long side the right way (along the wall for a sofa or a sideboard, across it for a bed).
    /// </summary>
    /// <summary>Profiles with the models' real fronts (when known they decide the heading).</summary>
    public PropProfiles Profiles;
    /// <summary>The kind of place ("convenience store", "jewelry store", "clothing store"...), from the prompt.</summary>
    public string Look = "";

    float YawFacing(PropStat s, Vector2 dir, bool? longAcross = null)
    {
        var prof = Profiles?.Get(s.Name);
        if (prof?.FrontAxis != null && (prof.Validation == "validated" || prof.FrontConfidence >= 0.45f))
        {
            float y = prof.YawToFace(dir);
            // a validated front is the truth; an estimated one must still put the long side the right way
            if (prof.Validation == "validated" || longAcross is not bool want || MathF.Abs(s.Size.X - s.Size.Y) < 0.15f) return y;
            var fr = PropProfile.AxisVector(prof.FrontAxis);
            bool frontAlongLong = (s.Size.X > s.Size.Y) == (MathF.Abs(fr.X) > 0.5f);
            if (frontAlongLong == want) return y;
        }
        return YawFacingLearnt(s, dir, longAcross);
    }

    static float YawFacingLearnt(PropStat s, Vector2 dir, bool? longAcross)
    {
        int q = s.Wall > 0 ? s.YawQuarter : 0;
        if (longAcross is bool across && MathF.Abs(s.Size.X - s.Size.Y) > 0.15f)
        {
            // quarter q turns model +Y to dir: the model's long axis is X when Size.X > Size.Y
            bool longIsX = s.Size.X > s.Size.Y;
            bool ok(int qq) { bool yAlongDir = qq % 2 == 0; bool longAlongDir = longIsX ? !yAlongDir : yAlongDir; return longAlongDir == across; }
            if (!ok(q))
            {
                var cand = new[] { (q + 1) % 4, (q + 3) % 4 };
                q = s.Yaw[cand[0]] >= s.Yaw[cand[1]] ? cand[0] : cand[1];
            }
        }
        return MathF.Atan2(dir.Y, dir.X) + q * MathF.PI / 2 - MathF.PI / 2;
    }

    static (Vector2 Min, Vector2 Max, float Bottom, float Top) Foot(PropStat s, Vector2 pos, float yaw) =>
        PropCatalogue.Footprint(new Vector3(pos, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yaw), s.BoxMin, s.BoxMax);

    bool FreeRect(Vector2 a, Vector2 b, bool flat = false)
    {
        if (a.X < mn.X - 1e-3f || a.Y < mn.Y - 1e-3f || b.X > mx.X + 1e-3f || b.Y > mx.Y + 1e-3f) return false;
        int n = flat ? Room.Doors.Count : Busy.Count;
        for (int i = 0; i < n; i++) { var (c, d) = Busy[i]; if (a.X < d.X - 0.02f && b.X > c.X + 0.02f && a.Y < d.Y - 0.02f && b.Y > c.Y + 0.02f) return false; }
        return true;
    }

    /// <summary>Free space wanted in front of the pieces placed so far (to sit, open, walk up): blocks what comes later.</summary>
    readonly List<(Vector2 Min, Vector2 Max)> keep = new();
    int sealedCount;

    /// <summary>From now on the space in front of the pieces placed so far stays free.</summary>
    public void SealClearances()
    {
        for (; sealedCount < keep.Count; sealedCount++) Busy.Add(keep[sealedCount]);
    }

    void AddClearance(PropStat s, Vector2 pos, float yaw)
    {
        var prof = Profiles?.Get(s.Name);
        if (prof?.FrontAxis == null || prof.ClearanceFront <= 0.05f) return;
        var f = Foot(s, pos, yaw);
        var d = Vector2.Transform(PropProfile.AxisVector(prof.FrontAxis), Matrix3x2.CreateRotation(yaw));
        d = MathF.Abs(d.X) > MathF.Abs(d.Y) ? new Vector2(MathF.Sign(d.X), 0) : new Vector2(0, MathF.Sign(d.Y));
        Vector2 a = f.Min, b = f.Max;
        if (d.X > 0) { a.X = f.Max.X; b.X = f.Max.X + prof.ClearanceFront; }
        else if (d.X < 0) { b.X = f.Min.X; a.X = f.Min.X - prof.ClearanceFront; }
        else if (d.Y > 0) { a.Y = f.Max.Y; b.Y = f.Max.Y + prof.ClearanceFront; }
        else { b.Y = f.Min.Y; a.Y = f.Min.Y - prof.ClearanceFront; }
        keep.Add((Vector2.Max(a, mn), Vector2.Min(b, mx)));
    }

    PropPlacement Commit(PropStat s, Vector2 pos, float yaw, float z = 0, bool hung = false, bool flat = false, bool surface = false)
    {
        var f = Foot(s, pos, yaw);
        if (!flat && !hung && z < 0.05f) AddClearance(s, pos, yaw);
        if (!flat && !hung) Busy.Add((f.Min - new Vector2(0.02f), f.Max + new Vector2(0.02f)));
        var p = new PropPlacement(s.Name, new Vector3(pos, Room.Plan.FloorZ - s.Min[2] + z), yaw, Room.Plan.Name, Hung: hung);
        Placed.Add(p); Families.Add(s.Family);
        if (surface) surfaces.Add(((f.Min + f.Max) / 2, z + s.Size.Z, f.Max - f.Min, yaw));
        return p;
    }

    /// <summary>A prop backed on a wall, its middle at <paramref name="along"/>, its front to the room. Null when it does not fit.</summary>
    public PropPlacement OnWall(PropStat s, int w, float along, float gap = 0.02f, bool surface = false, float z = 0, bool hung = false, bool? longAcross = false)
    {
        if (s == null) return null;
        float yaw = YawFacing(s, Inward[w], longAcross);
        var f = Foot(s, Vector2.Zero, yaw);
        var ext = f.Max - f.Min;
        float half = w % 2 == 0 ? ext.X / 2 : ext.Y / 2, depth = w % 2 == 0 ? ext.Y : ext.X;
        along = Math.Clamp(along, half + 0.02f, Len(w) - half - 0.02f);
        // the prop's box against the wall line, then the origin from the box
        var wp = WallPoint(w, along) + Inward[w] * (gap + depth / 2);
        var pos = wp - (f.Min + f.Max) / 2;
        var g = Foot(s, pos, yaw);
        if (!hung && !FreeRect(g.Min, g.Max)) return null;
        float top = z + s.Size.Z;
        if (!hung && gap < 0.5f && BlocksWindow(w, along - half, along + half, top)) return null; // well off the wall, it does not hide the window
        if (hung && wallUse.Any(u => u.Wall == w && along + half > u.From && along - half < u.To && (u.Top > z || u.Top <= 0))) return null;
        wallUse.Add((w, along - half, along + half, top));
        return Commit(s, pos, yaw, z, hung, surface: surface);
    }

    bool BlocksWindow(int w, float from, float to, float top) =>
        wallUse.Any(u => u.Wall == w && u.Top <= 0 && to > u.From && from < u.To && top > -u.Top + 0.02f);

    /// <summary>A prop standing free at a point, facing <paramref name="dir"/>.</summary>
    public PropPlacement At(PropStat s, Vector2 centre, Vector2 dir, bool flat = false, bool surface = false, float z = 0, bool? longAcross = null)
    {
        if (s == null) return null;
        float yaw = YawFacing(s, dir, longAcross);
        var f = Foot(s, Vector2.Zero, yaw);
        var pos = centre - (f.Min + f.Max) / 2;
        var g = Foot(s, pos, yaw);
        if (!FreeRect(g.Min, g.Max, flat || z > 0.05f)) return null;
        return Commit(s, pos, yaw, z, flat: flat || z > 0.05f, surface: surface);
    }

    /// <summary>Free wall stretches (no door, window, furniture) of at least <paramref name="need"/> metres, longest first.</summary>
    List<(int Wall, float From, float To)> FreeSpans(float need, float maxTop = 0.01f, bool underWindows = false)
    {
        var res = new List<(int, float, float)>();
        for (int w = 0; w < 4; w++)
        {
            // a window is kept clear (its top is minus its sill), unless what goes there stands off the wall below it
            var cuts = wallUse.Where(u => u.Wall == w && (u.Top > maxTop || (u.Top <= 0 && !(underWindows && u.Top < 0)))).OrderBy(u => u.From).ToList();
            float s = 0.05f;
            foreach (var u in cuts) { if (u.From - s >= need) res.Add((w, s, u.From)); s = MathF.Max(s, u.To); }
            if (Len(w) - 0.05f - s >= need) res.Add((w, s, Len(w) - 0.05f));
        }
        return res.OrderByDescending(r => r.Item3 - r.Item2).ToList();
    }

    PropStat P(string role, Func<PropStat, bool> ok = null) => book.Pick(role, rng, lux, s => !Families.Contains(s.Family) && (ok == null || ok(s)));

    // ---------------------------------------------------------------- zones

    /// <summary>Bed centred on the wall facing the door, a nightstand and a lamp each side, a rug under it, TV facing it, wardrobe and dresser on the side walls.</summary>
    public void Bedroom()
    {
        int[] order = { Opposite(doorWall), (doorWall + 1) % 4, (doorWall + 3) % 4 };
        PropPlacement b = null; int bw = 0; float bAlong = 0; PropStat bed = null;
        var tried = new HashSet<string>();
        for (int attempt = 0; attempt < 4 && b == null; attempt++)
        {
        bed = P("bed", s => !tried.Contains(s.Name) && MathF.Max(s.Size.X, s.Size.Y) < MathF.Max(Len(0), Len(1)) - 0.8f && MathF.Max(s.Size.X, s.Size.Y) < MathF.Min(Len(0), Len(1)) + 0.2f - attempt * 0.15f);
        if (bed == null) break;
        tried.Add(bed.Name);
        foreach (var w in order)
        {
            var span = FreeSpans(0.9f).Where(x => x.Wall == w).FirstOrDefault();
            if (span.To - span.From < 1.2f) continue;
            bAlong = (span.From + span.To) / 2;
            b = OnWall(bed, w, bAlong, 0.03f, longAcross: true);
            if (b != null) { bw = w; break; }
        }
        }
        if (b != null)
        {
            var f = Foot(bed, new Vector2(b.Position.X, b.Position.Y), b.Yaw);
            float bedHalf = bw % 2 == 0 ? (f.Max.X - f.Min.X) / 2 : (f.Max.Y - f.Min.Y) / 2;
            float bedLen = bw % 2 == 0 ? f.Max.Y - f.Min.Y : f.Max.X - f.Min.X;
            float centre = Along(bw, (f.Min + f.Max) / 2);
            var ns = P("nightstand");
            if (ns != null)
            {
                float nsHalf = MathF.Max(ns.Size.X, ns.Size.Y) / 2;
                var lamp = P("tablelamp");
                foreach (var side in new[] { -1, 1 })
                {
                    var n = OnWall(ns, bw, centre + side * (bedHalf + nsHalf + 0.06f), 0.03f, surface: true);
                    if (n != null && lamp != null) OnSurface(lamp, ns, n);
                }
            }
            // rug under the foot of the bed
            var rug = P("rug");
            if (rug != null) At(rug, (f.Min + f.Max) / 2 + Inward[bw] * bedLen * 0.25f, Inward[bw], flat: true);
            // the picture above the headboard
            Picture(bw, centre, MathF.Max(1.55f, bed.Size.Z + 0.45f));
            // TV on the wall facing the bed
            var tv = P("tv");
            if (tv != null && !OnTvStand(Opposite(bw), centre)) OnWall(tv, Opposite(bw), centre, 0.02f, z: 1.15f, hung: true);
        }
        SealClearances();
        // wardrobe and dresser on the side walls, away from the door
        foreach (var role in new[] { "wardrobe", "dresser" })
        {
            var s = P(role); if (s == null) continue;
            foreach (var span in FreeSpans(MathF.Max(s.Size.X, s.Size.Y) + 0.1f))
            {
                float a = span.Wall == doorWall ? span.To - MathF.Max(s.Size.X, s.Size.Y) / 2 : (span.From + span.To) / 2;
                if (OnWall(s, span.Wall, a, 0.03f, surface: role == "dresser") != null) break;
            }
        }
        if (Area > 15) DeskCorner();
        Corners("plant", 1);
    }

    float Area => (mx.X - mn.X) * (mx.Y - mn.Y);

    bool OnTvStand(int w, float along)
    {
        var st = P("tvstand"); var tv = P("tv");
        if (st == null) return false;
        var p = OnWall(st, w, along, 0.03f);
        if (p == null) return false;
        if (tv != null) OnSurface(tv, st, p, Inward[w]);
        return true;
    }

    /// <summary>Something small on top of a placed piece (lamp, TV, vase), facing the same way.</summary>
    /// <param name="facing">The way its own front must look (a TV on its stand looks into the room, whatever way the stand's model is turned).</param>
    PropPlacement OnSurface(PropStat s, PropStat underStat, PropPlacement under, Vector2? facing = null)
    {
        if (s == null || under == null || underStat == null) return null;
        var uf = Foot(underStat, new Vector2(under.Position.X, under.Position.Y), under.Yaw);
        var centre = (uf.Min + uf.Max) / 2;
        float yaw = facing is { } fd ? YawFacing(s, fd, false) : under.Yaw;
        var f = Foot(s, Vector2.Zero, yaw);
        var pos = centre - (f.Min + f.Max) / 2;
        var p = new PropPlacement(s.Name, new Vector3(pos, Room.Plan.FloorZ - s.Min[2] + underStat.Size.Z), yaw, Room.Plan.Name, Hung: true);
        Placed.Add(p); Families.Add(s.Family);
        return p;
    }

    void Picture(int w, float along, float centreZ)
    {
        var art = P("wallart");
        if (art == null) return;
        OnWall(art, w, along, 0.01f, z: centreZ - art.Size.Z / 2, hung: true);
    }

    void DeskCorner()
    {
        var desk = P("desk"); if (desk == null) return;
        foreach (var span in FreeSpans(MathF.Max(desk.Size.X, desk.Size.Y) + 0.2f))
        {
            float l = MathF.Max(desk.Size.X, desk.Size.Y);
            var d = OnWall(desk, span.Wall, span.From + l / 2 + 0.05f, 0.03f, surface: true);
            if (d == null) continue;
            var ch = P("ochair") ?? P("dchair");
            var dc = (Foot(desk, new Vector2(d.Position.X, d.Position.Y), d.Yaw).Min + Foot(desk, new Vector2(d.Position.X, d.Position.Y), d.Yaw).Max) / 2;
            if (ch != null) At(ch, dc + Inward[span.Wall] * (MathF.Min(desk.Size.X, desk.Size.Y) / 2 + 0.35f), -Inward[span.Wall]);
            OnSurface(P("tablelamp"), desk, d);
            break;
        }
    }

    /// <summary>Plants (or another role) in free corners.</summary>
    void Corners(string role, int n)
    {
        SealClearances();
        var corners = new[] { (mn, 0, 3), (new Vector2(mx.X, mn.Y), 0, 1), (mx, 2, 1), (new Vector2(mn.X, mx.Y), 2, 3) }.OrderBy(_ => rng.Next());
        foreach (var (c, w1, w2) in corners)
        {
            if (n <= 0) break;
            var s = P(role); if (s == null) return;
            float r = MathF.Max(s.Size.X, s.Size.Y) / 2 + 0.05f;
            var at = c + (Inward[w1] + Inward[w2]) * r;
            if (At(s, at, Inward[w1]) != null) n--;
        }
    }

    /// <summary>Sofa facing the TV with a coffee table between them, a rug under, an armchair at the side and a floor lamp; in the given part of the room.</summary>
    public void Lounge(Vector2 zMin, Vector2 zMax)
    {
        // TV wall: the longest wall stretch of this zone without a door
        int tvWall = -1; float best = 0;
        for (int w = 0; w < 4; w++)
        {
            if (w == doorWall) continue;
            float len = w % 2 == 0 ? zMax.X - zMin.X : zMax.Y - zMin.Y;
            bool onZone = w switch { 0 => zMin.Y <= mn.Y + 0.01f, 1 => zMax.X >= mx.X - 0.01f, 2 => zMax.Y >= mx.Y - 0.01f, _ => zMin.X <= mn.X + 0.01f };
            if (onZone && len > best) { best = len; tvWall = w; }
        }
        if (tvWall < 0) return;
        var zc = (zMin + zMax) / 2;
        float along = Along(tvWall, zc);
        bool stand = OnTvStand(tvWall, along);
        if (!stand) { var tv = P("tv"); if (tv != null) OnWall(tv, tvWall, along, 0.02f, z: 1.1f, hung: true); }
        // sofa: opposite wall when the room is shallow, else free 3 m from the TV
        var sofa = P("sofa");
        if (sofa == null) return;
        float depth = tvWall % 2 == 0 ? zMax.Y - zMin.Y : zMax.X - zMin.X;
        PropPlacement sp;
        Vector2 toTv = -Inward[tvWall];
        if (depth < 5.2f) sp = OnWall(sofa, Opposite(tvWall), along, 0.05f);
        else
        {
            var tvLine = WallPoint(tvWall, along);
            var centre = tvLine + Inward[tvWall] * MathF.Min(3.2f, depth - 1.2f);
            sp = At(sofa, centre, toTv, longAcross: false);
        }
        if (sp == null) return;
        var sf = Foot(sofa, new Vector2(sp.Position.X, sp.Position.Y), sp.Yaw);
        var sc = (sf.Min + sf.Max) / 2;
        float sDepth = MathF.Min(sofa.Size.X, sofa.Size.Y), sLen = MathF.Max(sofa.Size.X, sofa.Size.Y);
        var ct = P("coffee");
        Vector2 ctc = sc + toTv * (sDepth / 2 + 0.62f + (ct != null ? MathF.Min(ct.Size.X, ct.Size.Y) / 2 : 0.3f));
        var c = ct != null ? At(ct, ctc, toTv, surface: true, longAcross: false) : null;
        var rug = P("rug");
        if (rug != null) At(rug, (sc + ctc) / 2 + toTv * 0.2f, toTv, flat: true);
        var side = new Vector2(-toTv.Y, toTv.X);
        var arm = P("armchair");
        if (arm != null) At(arm, ctc + side * (sLen / 2 + 0.25f) - toTv * 0.1f, -side);
        var fl = P("floorlamp");
        if (fl != null) At(fl, sc - side * (sLen / 2 + 0.3f), toTv);
        if (c != null) Decor(1);
    }

    /// <summary>A table with its chairs round it (one every 0.6 m on the long sides, facing the table) and the pendant above.</summary>
    public void Dining(Vector2 zMin, Vector2 zMax)
    {
        var zc = (zMin + zMax) / 2;
        float zw = zMax.X - zMin.X, zd = zMax.Y - zMin.Y;
        // first a table that leaves a chair and a way behind it on both long sides (pulled back to sit)
        var table = P("dtable", s => MathF.Max(s.Size.X, s.Size.Y) < MathF.Max(zw, zd) - 1.6f && MathF.Min(s.Size.X, s.Size.Y) < MathF.Min(zw, zd) + 0.4f - 2 * 1.15f)
                    ?? P("dtable", s => MathF.Max(s.Size.X, s.Size.Y) < MathF.Max(zw, zd) - 1.6f && MathF.Min(s.Size.X, s.Size.Y) < MathF.Min(zw, zd) - 1.4f)
                    ?? P("dtable", s => MathF.Max(s.Size.X, s.Size.Y) < MathF.Max(zw, zd) - 1.2f && MathF.Min(s.Size.X, s.Size.Y) < MathF.Min(zw, zd) - 1.2f);
        if (table == null) return;
        var along = zw >= zd ? Vector2.UnitX : Vector2.UnitY;
        // a door on a long side: the table slides along the room so the chairs on that side are not in its way
        {
            float tl = MathF.Max(table.Size.X, table.Size.Y), span = (along == Vector2.UnitX ? zw : zd);
            float room = MathF.Max(0, (span - tl - 1.3f) / 2);
            foreach (var dr in Room.Doors)
            {
                float u = Vector2.Dot(dr.At - zc, along), need = tl / 2 + 0.3f + dr.Width / 2;
                if (MathF.Abs(Vector2.Dot(dr.Inward, along)) > 0.5f || MathF.Abs(u) >= need) continue;
                float shift = MathF.Min(room, need - MathF.Abs(u));
                zc -= along * MathF.Sign(u == 0 ? 1 : u) * shift;
            }
        }
        // the table's long side along the zone's long side
        var t = At(table, zc, new Vector2(-along.Y, along.X), surface: true, longAcross: false);
        if (t == null) return;
        var tf = Foot(table, new Vector2(t.Position.X, t.Position.Y), t.Yaw);
        float tLen = along == Vector2.UnitX ? tf.Max.X - tf.Min.X : tf.Max.Y - tf.Min.Y, tW = along == Vector2.UnitX ? tf.Max.Y - tf.Min.Y : tf.Max.X - tf.Min.X;
        var chair = P("dchair");
        if (chair != null)
        {
            float step = MathF.Max(0.6f, MathF.Max(chair.Size.X, chair.Size.Y) + 0.1f);
            int n = Math.Max(1, (int)((tLen - 0.2f) / step));
            var across = new Vector2(-along.Y, along.X);
            foreach (var sd in new[] { -1, 1 })
                for (int i = 0; i < n; i++)
                {
                    float o = (i - (n - 1) / 2f) * step;
                    // the seat just clear of the table's edge (its box is the chair's whole depth)
                    float cd = MathF.Min(chair.Size.X, chair.Size.Y);
                    var at = zc + along * o + across * sd * (tW / 2 + MathF.Max(0.28f, cd / 2 + 0.05f));
                    At(chair, at, -across * sd);
                }
            // a chair at each end of a long table (the head of a meeting table)
            if (tLen > 1.6f)
                foreach (var sd in new[] { -1, 1 })
                {
                    float cd = MathF.Min(chair.Size.X, chair.Size.Y);
                    At(chair, zc + along * sd * (tLen / 2 + MathF.Max(0.28f, cd / 2 + 0.05f)), -along * sd);
                }
        }
        var pend = P("ceiling", s => s.Name.Contains("pendant") || s.Name.Contains("chandelier"));
        if (pend != null) Ceiling(pend, zc);
        Decor(1);
    }

    /// <summary>Fridge, counters, sink and oven in a run along the longest free wall, the hood over the oven.</summary>
    public void Kitchen()
    {
        // the fridge (tall) where no window is; the low units along the longest free walls, under the windows too,
        // what does not fit on one wall going on the next (an L in a small kitchen)
        var fridge = P("fridge");
        if (fridge != null)
        {
            float fl = MathF.Max(fridge.Size.X, fridge.Size.Y);
            foreach (var sp in FreeSpans(fl + 0.05f))
                if (OnWall(fridge, sp.Wall, sp.From + fl / 2, 0.02f, longAcross: null) != null) { Families.Remove(fridge.Family); break; }
        }
        var roles = new Queue<string>(new[] { "counter", "ksink", "counter", "oven", "counter", "counter" });
        foreach (var span in FreeSpans(0.6f, 0.01f, underWindows: true).Take(3))
        {
            float a = span.From;
            while (roles.Count > 0)
            {
                var role = roles.Peek();
                var s = P(role) ?? (role == "counter" ? book.Pick("counter", rng, lux) : null);
                if (s == null) { roles.Dequeue(); continue; }
                float l = MathF.Max(s.Size.X, s.Size.Y);
                if (a + l > span.To) break; // the rest on the next wall
                roles.Dequeue();
                var p = OnWall(s, span.Wall, a + l / 2, 0.02f, surface: role == "counter", longAcross: role is "counter" or "ksink" ? false : null);
                if (p == null) continue;
                a += l + 0.01f;
                if (role == "oven") { var hood = P("hood"); if (hood != null) OnWall(hood, span.Wall, a - l / 2, 0.02f, z: 1.55f, hung: true); }
                Families.Remove(s.Family); // several counters
            }
            if (roles.Count == 0) break;
        }
        // a small table with chairs when there is room
        if (Area > 14) Dining(mn + new Vector2(0.9f), mx - new Vector2(0.9f));
    }

    /// <summary>Toilet, basin with its mirror, shower or bath in the far corner.</summary>
    public void Bathroom(bool full)
    {
        var far = Opposite(doorWall);
        if (full)
        {
            var bath = P("bath") ?? P("shower");
            if (bath != null) { var sp = FreeSpans(MathF.Max(bath.Size.X, bath.Size.Y)).FirstOrDefault(x => x.Wall == far); if (sp.To > sp.From) OnWall(bath, far, sp.From + MathF.Max(bath.Size.X, bath.Size.Y) / 2, 0.02f); }
        }
        var wc = P("toilet");
        if (wc != null) foreach (var sp in FreeSpans(0.9f)) if (OnWall(wc, sp.Wall, sp.To - 0.45f, 0.03f, longAcross: null) != null) break;
        var basin = P("basin");
        if (basin != null)
            foreach (var sp in FreeSpans(MathF.Max(basin.Size.X, basin.Size.Y) + 0.1f))
            {
                float a = (sp.From + sp.To) / 2;
                var b = OnWall(basin, sp.Wall, a, 0.02f);
                if (b == null) continue;
                var mirror = P("mirror");
                if (mirror != null) OnWall(mirror, sp.Wall, a, 0.01f, z: 1.25f, hung: true);
                break;
            }
    }

    public void Office()
    {
        DeskCorner();
        var fil = P("filing") ?? P("bookshelf");
        if (fil != null) foreach (var sp in FreeSpans(1f)) if (OnWall(fil, sp.Wall, (sp.From + sp.To) / 2, 0.02f) != null) break;
        Corners("plant", 1);
    }

    /// <summary>
    /// A shop: the counter with its till facing the entrance (staff side against the wall), shelves along the free walls,
    /// clothes rails standing in rows in the middle with aisles a person and a trolley go through (1.2 m).
    /// </summary>
    public void Shop()
    {
        var door = Room.Doors.Count > 0 ? Room.Doors[0] : default;
        // the counter with its till facing the way in; without a shop counter a desk or a low sideboard serves
        var counter = P("shopcounter") ?? P("barcounter") ?? P("counter") ?? P("recdesk", q => MathF.Max(q.Size.X, q.Size.Y) < 3.6f) ?? P("desk") ?? P("sideboard", q => q.Size.Z is > 0.75f and < 1.1f);
        if (CounterFacingDoor(counter, "till") == null && counter != null)
        {
            Families.Remove(counter.Family);
            // a shorter one: the longest that fits the free walls
            float room = FreeSpans(1f, underWindows: true).Select(sp => sp.To - sp.From).DefaultIfEmpty(0).Max() - 0.4f;
            var c2 = P("desk", q => MathF.Max(q.Size.X, q.Size.Y) < room) ?? P("sideboard", q => q.Size.Z is > 0.75f and < 1.1f && q.Name != counter.Name && MathF.Max(q.Size.X, q.Size.Y) < room);
            if (c2 != null) CounterFacingDoor(c2, "till");
        }
        // shelves along the walls
        var shelf = P("shopshelf") ?? P("bookshelf");
        if (shelf != null)
        {
            float l = MathF.Max(shelf.Size.X, shelf.Size.Y);
            foreach (var sp in FreeSpans(l + 0.1f).Take(3))
                for (float a = sp.From + l / 2 + 0.05f; a + l / 2 < sp.To; a += l + 0.05f)
                    OnWall(shelf, sp.Wall, a, 0.02f);
        }
        // what stands free in the middle, in rows with aisles between: rails of clothes, the shelves of a grocery, a
        // jeweller's glass cases
        bool grocery = Look is "convenience store", jeweller = Look is "jewelry store";
        var mid = (grocery ? P("gondola") ?? P("shopshelf") : null) ?? (jeweller ? P("showcase") : null) ?? (grocery || jeweller ? null : P("rail")) ?? P("rail");
        if (mid != null) MiddleRows(mid, door, grocery ? 1.2f : 1.1f, jeweller ? 6 : 10);
        if (jeweller) { var sc = P("showcase"); if (sc != null) { float l = MathF.Max(sc.Size.X, sc.Size.Y); foreach (var sp in FreeSpans(l + 0.2f).Take(2)) for (float a = sp.From + l / 2 + 0.1f; a + l / 2 < sp.To; a += l + 0.3f) OnWall(sc, sp.Wall, a, 0.05f); } }
    }

    /// <summary>An open-plan office: desks in rows facing the same way, each with its chair, filing along a wall.</summary>
    public void OpenSpace()
    {
        var desk = P("desk");
        if (desk == null) { Office(); return; }
        var door = Room.Doors.Count > 0 ? Room.Doors[0] : default;
        var ch = P("ochair") ?? P("dchair");
        float dd = MathF.Min(desk.Size.X, desk.Size.Y);
        foreach (var (c, dir) in MiddleRows(desk, door, 1.5f, 12))
            if (ch != null) At(ch, c - dir * (dd / 2 + 0.4f), dir);
        var fil = P("filing") ?? P("bookshelf");
        if (fil != null) foreach (var sp in FreeSpans(1f).Take(2)) OnWall(fil, sp.Wall, (sp.From + sp.To) / 2, 0.02f);
    }

    /// <summary>Pieces standing free in rows, the free spots nearest the middle first, an aisle of <paramref name="aisle"/> between rows.</summary>
    List<(Vector2 At, Vector2 Dir)> MiddleRows(PropStat item, (Vector2 At, Vector2 Inward, float Width) door, float aisle, int max)
    {
        var res = new List<(Vector2, Vector2)>();
        float l = MathF.Max(item.Size.X, item.Size.Y), d = MathF.Min(item.Size.X, item.Size.Y);
        var size = mx - mn; bool rowsX = size.X >= size.Y;
        // rows run along the room's long side; as many as fit across it with an aisle between, centred
        float across0 = rowsX ? mn.Y : mn.X, acrossLen = rowsX ? size.Y : size.X, along0 = rowsX ? mn.X : mn.Y, alongLen = rowsX ? size.X : size.Y;
        float margin = 0.75f;
        int rows = Math.Max(1, (int)((acrossLen - 2 * margin + aisle) / (d + aisle)));
        float used = rows * d + (rows - 1) * aisle, first = across0 + (acrossLen - used) / 2 + d / 2;
        var dir = rowsX ? Vector2.UnitY : Vector2.UnitX;
        var spots = new List<Vector2>();
        for (int r = 0; r < rows; r++)
        {
            float ac = first + r * (d + aisle);
            int per = Math.Max(1, (int)((alongLen - 2 * margin + 0.6f) / (l + 0.6f)));
            float u = per * l + (per - 1) * 0.6f, a0 = along0 + (alongLen - u) / 2 + l / 2;
            for (int k = 0; k < per; k++) { float al = a0 + k * (l + 0.6f); spots.Add(rowsX ? new Vector2(al, ac) : new Vector2(ac, al)); }
        }
        var mid = (mn + mx) / 2;
        foreach (var c0 in spots.OrderBy(p => Vector2.Distance(p, mid)))
        {
            var c = c0; // the way in stays clear
            // slid along its row when a door's way or a piece is in the way
            var alongV = rowsX ? Vector2.UnitX : Vector2.UnitY;
            Vector2? got = null;
            foreach (float o in new[] { 0f, 0.4f, -0.4f, 0.8f, -0.8f, 1.2f, -1.2f })
            {
                var cc = c + alongV * o;
                if (res.Any(r => Vector2.Dot(r.Item1 - cc, alongV) is var du && MathF.Abs(du) < l + 0.5f && MathF.Abs(Vector2.Dot(r.Item1 - cc, dir)) < d + 0.1f)) continue;
                if (door.Width > 0 && Vector2.Distance(cc, door.At) < 1.8f) continue;
                if (At(item, cc, dir, longAcross: false) != null) { got = cc; break; }
            }
            if (got is not Vector2 g) continue;
            c = g;
            res.Add((c, dir));
            if (res.Count >= max) break;
        }
        return res;
    }

    /// <summary>A counter on the wall the entrance looks at (else the longest free one), 0.9 m off it for the staff, its till on it.</summary>
    PropPlacement CounterFacingDoor(PropStat counter, string onTop)
    {
        if (counter == null) return null;
        var door = Room.Doors.Count > 0 ? Room.Doors[0] : default;
        float l = MathF.Max(counter.Size.X, counter.Size.Y);
        int facing = door.Width > 0 ? Array.FindIndex(Inward, v => Vector2.Dot(v, door.Inward) < -0.9f) : -1;
        foreach (var sp in FreeSpans(l + 0.4f, underWindows: true).OrderBy(sp => sp.Wall == facing ? 0 : 1))
        {
            var c = OnWall(counter, sp.Wall, (sp.From + sp.To) / 2, 0.9f, surface: true);
            if (c == null) continue;
            Families.Remove(counter.Family);
            var top = onTop != null ? P(onTop) : null;
            if (top != null) OnSurface(top, counter, c);
            return c;
        }
        return null;
    }

    /// <summary>
    /// A public lobby (city hall, bank, hotel, police station): the reception desk facing the entrance, waiting benches or
    /// sofas along the side walls with low tables, plants in the corners, pictures on the walls, the middle kept free.
    /// </summary>
    public void Lobby()
    {
        // the desk stands free in the room, two thirds of the way in from the street door and facing it, staff behind
        float across = Room.Doors.Count > 0 ? MathF.Abs(Vector2.Dot(mx - mn, new Vector2(-Room.Doors[0].Inward.Y, Room.Doors[0].Inward.X))) : 0;
        Func<PropStat, bool> fits = s => MathF.Max(s.Size.X, s.Size.Y) < across - 2.4f;
        var desk = P("recdesk", fits) ?? P("shopcounter", fits) ?? P("barcounter", fits) ?? P("desk");
        PropPlacement dp = null;
        if (desk != null && Room.Doors.Count > 0)
        {
            var door = Room.Doors[0];
            float depth = MathF.Abs(Vector2.Dot(mx - mn, door.Inward)), dl = MathF.Min(desk.Size.X, desk.Size.Y);
            if (depth > 5.5f)
                foreach (float f in new[] { 0.62f, 0.55f, 0.7f })
                {
                    var at = door.At + door.Inward * (depth * f);
                    dp = At(desk, at, -door.Inward, surface: true, longAcross: false); // its long side across the room
                    if (dp == null) continue;
                    Families.Remove(desk.Family);
                    var ch = P("ochair") ?? P("dchair");
                    if (ch != null) At(ch, at + door.Inward * (dl / 2 + 0.45f), -door.Inward);
                    break;
                }
        }
        if (dp == null) CounterFacingDoor(desk, null);
        var seat = P("bench") ?? P("sofa");
        if (seat != null)
        {
            float l = MathF.Max(seat.Size.X, seat.Size.Y);
            int n = 0;
            foreach (var sp in FreeSpans(l + 0.6f).Take(3))
                for (float a = sp.From + l / 2 + 0.3f; a + l / 2 < sp.To - 0.3f && n < 6; a += l + 0.6f)
                    if (OnWall(seat, sp.Wall, a, 0.05f) != null) n++;
        }
        Corners("plant", 4);
        Walls(3);
    }

    /// <summary>Bar counter along a wall with stools in front, booths or sofas with tables along the others, speakers in corners.</summary>
    public void Bar(bool club)
    {
        var counter = P("barcounter") ?? P("counter");
        var span = FreeSpans(2.5f).FirstOrDefault();
        if (counter != null && span.To - span.From > 2.5f)
        {
            float l = MathF.Max(counter.Size.X, counter.Size.Y);
            float a = span.From + 0.4f;
            int k = 0;
            while (a + l < span.To - 0.3f && k++ < 3)
            {
                var c = OnWall(counter, span.Wall, a + l / 2, 0.6f, surface: true);
                if (c == null) break;
                Families.Remove(counter.Family);
                a += l;
            }
            var stool = P("stool");
            if (stool != null)
                for (float s = span.From + 0.7f; s < a - 0.3f; s += 0.65f)
                    At(stool, WallPoint(span.Wall, s) + Inward[span.Wall] * (0.6f + MathF.Min(counter.Size.X, counter.Size.Y) + 0.35f), -Inward[span.Wall]);
        }
        foreach (var sp in FreeSpans(2f).Take(club ? 3 : 2))
        {
            var seat = P("booth") ?? P("sofa");
            if (seat == null) break;
            var p = OnWall(seat, sp.Wall, (sp.From + sp.To) / 2, 0.05f);
            if (p == null) continue;
            Families.Remove(seat.Family);
            var t = P("coffee");
            var f = Foot(seat, new Vector2(p.Position.X, p.Position.Y), p.Yaw);
            if (t != null) { At(t, (f.Min + f.Max) / 2 + Inward[sp.Wall] * (MathF.Min(seat.Size.X, seat.Size.Y) / 2 + 0.5f), Inward[sp.Wall]); Families.Remove(t.Family); }
        }
        if (club) Corners("speaker", 2);
        Corners("plant", 1);
    }

    /// <summary>Small things on the surfaces placed so far (a vase on the coffee table, books on the sideboard).</summary>
    public void Decor(int max)
    {
        foreach (var s in surfaces.ToList())
        {
            if (max-- <= 0) break;
            var d = book.Pick("decor", rng, lux);
            if (d == null) return;
            var f = Foot(d, Vector2.Zero, s.Yaw);
            var pos = s.Centre - (f.Min + f.Max) / 2 + new Vector2(((float)rng.NextDouble() - 0.5f) * s.Size.X * 0.4f, ((float)rng.NextDouble() - 0.5f) * s.Size.Y * 0.4f);
            Placed.Add(new PropPlacement(d.Name, new Vector3(pos, Room.Plan.FloorZ - d.Min[2] + s.Top), s.Yaw, Room.Plan.Name, Hung: true));
        }
        surfaces.Clear();
    }

    /// <summary>A sideboard or bookshelf on the longest free wall and pictures centred on the free walls at eye height.</summary>
    public void Walls(int pictures)
    {
        SealClearances();
        var sb = P(rng.Next(2) == 0 ? "sideboard" : "bookshelf") ?? P("sideboard");
        if (sb != null) { var sp = FreeSpans(MathF.Max(sb.Size.X, sb.Size.Y) + 0.4f).FirstOrDefault(); if (sp.To > sp.From) { var p = OnWall(sb, sp.Wall, (sp.From + sp.To) / 2, 0.02f, surface: sb.Size.Z < 1.2f); if (p != null && sb.Size.Z < 1.2f) Decor(2); } }
        foreach (var sp in FreeSpans(1.2f, 1.15f).Take(pictures)) Picture(sp.Wall, (sp.From + sp.To) / 2, 1.55f);
    }

    /// <summary>A ceiling light at a point (hung under the ceiling).</summary>
    public PropPlacement Ceiling(PropStat s, Vector2 at)
    {
        float z = Room.Plan.Height - s.Size.Z - 0.01f;
        var f = Foot(s, Vector2.Zero, 0);
        var pos = at - (f.Min + f.Max) / 2;
        var p = new PropPlacement(s.Name, new Vector3(pos, Room.Plan.FloorZ - s.Min[2] + z), 0, Room.Plan.Name, Hung: true);
        Placed.Add(p);
        return p;
    }

    /// <summary>Ceiling lights in a grid of about <paramref name="step"/> metres.</summary>
    public void CeilingGrid(float step)
    {
        var s = book.Pick("ceiling", rng, lux, x => !x.Name.Contains("pendant") && !x.Name.Contains("chandelier")) ?? book.Pick("ceiling", rng, lux);
        if (s == null) return;
        var size = mx - mn;
        int nx = Math.Max(1, (int)MathF.Round(size.X / step)), ny = Math.Max(1, (int)MathF.Round(size.Y / step));
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < ny; j++)
            {
                var at = mn + new Vector2(size.X * (i + 0.5f) / nx, size.Y * (j + 0.5f) / ny);
                if (Placed.Any(p => p.Hung && p.Archetype.Contains("pendant") && Vector2.Distance(new Vector2(p.Position.X, p.Position.Y), at) < 1.2f)) continue;
                Ceiling(s, at);
            }
    }

    /// <summary>Two armchairs turned to each other in a free corner, a small table between them, a floor lamp behind.</summary>
    public void ReadingCorner()
    {
        var arm = P("armchair"); if (arm == null) return;
        var corners = new[] { (mn, 0, 3), (new Vector2(mx.X, mn.Y), 0, 1), (mx, 2, 1), (new Vector2(mn.X, mx.Y), 2, 3) }
            .OrderByDescending(c => Room.Doors.Count == 0 ? 0 : Vector2.Distance(c.Item1, Room.Doors[0].At));
        foreach (var (c, w1, w2) in corners)
        {
            var dIn = Inward[w1] + Inward[w2];
            var tableAt = c + dIn * 0.75f;
            var t = P("sidetable") ?? P("coffee", x => MathF.Max(x.Size.X, x.Size.Y) < 0.8f);
            var a1 = At(arm, tableAt + Inward[w1] * 0f + Inward[w2] * 0.85f - Inward[w1] * 0.05f, -Inward[w2]);
            if (a1 == null) continue;
            Families.Remove(arm.Family);
            At(arm, tableAt + Inward[w1] * 0.85f, -Inward[w1]);
            if (t != null) At(t, tableAt, Inward[w1], surface: true);
            var fl = P("floorlamp"); if (fl != null) At(fl, c + dIn * 0.3f, Inward[w1]); // square to the wall, never at 45°
            Decor(1);
            return;
        }
    }

    /// <summary>
    /// A curtain each side of every window: hung from just above the window's head, long enough to cover the glass,
    /// never in front of furniture, never on a high slot window, never two on the same spot.
    /// </summary>
    public void Curtains()
    {
        var done = new List<Vector2>();
        foreach (var win in Room.Windows)
        {
            if (win.Sill > 1.15f || win.Top - win.Sill < 0.7f) continue; // a slot under the ceiling takes no curtain
            float winH = win.Top - win.Sill; float top = win.Top + 0.12f;
            if (top > Room.Plan.Height - 0.03f) top = Room.Plan.Height - 0.03f;
            // long enough to cover the glass, short enough to clear the floor
            var cur = book.Pick("curtain", rng, lux, x => x.Size.Z >= winH + 0.1f && x.Size.Z <= top - 0.01f);
            if (cur == null) continue;
            int w = WallOf(win.At); float a = Along(w, win.At);
            float cl = MathF.Max(cur.Size.X, cur.Size.Y);
            if (Len(w) < cl * 2 + 0.1f) continue; // a wall too short for two curtains
            float yaw = YawFacing(cur, Inward[w], false);
            var f = Foot(cur, Vector2.Zero, yaw);
            float depth = w % 2 == 0 ? f.Max.Y - f.Min.Y : f.Max.X - f.Min.X;
            var pair = new List<PropPlacement>();
            foreach (var side in new[] { -1, 1 })
            {
                float along = Math.Clamp(a + side * (win.Width / 2 + cl * 0.3f), cl / 2, Len(w) - cl / 2);
                var centre = WallPoint(w, along) + Inward[w] * (0.05f + depth / 2);
                if (done.Any(d => Vector2.Distance(d, centre) < cl * 0.8f)) continue;
                var half = (f.Max - f.Min) / 2;
                // furniture standing there (a TV, a wardrobe): the curtain would hang through it
                var ca = centre - half; var cb = centre + half;
                if (Busy.Any(z => ca.X < z.Item2.X - 0.02f && cb.X > z.Item1.X + 0.02f && ca.Y < z.Item2.Y - 0.02f && cb.Y > z.Item1.Y + 0.02f)) continue;
                done.Add(centre);
                var pos = centre - (f.Min + f.Max) / 2;
                pair.Add(new PropPlacement(cur.Name, new Vector3(pos, Room.Plan.FloorZ + top - cur.Max[2]), yaw, Room.Plan.Name, Hung: true));
            }
            if (pair.Count == 2) Placed.AddRange(pair); // one curtain alone looks forgotten
            else foreach (var _ in pair) done.RemoveAt(done.Count - 1);
        }
    }

    /// <summary>An object asked for by name, in the middle of its zone, turned to fit, else anywhere free in the room.</summary>
    void Wanted(PropStat w, Vector2 zMin, Vector2 zMax)
    {
        var c = (zMin + zMax) / 2;
        foreach (var dir in new[] { Vector2.UnitY, Vector2.UnitX })
            foreach (var off in new[] { Vector2.Zero, new Vector2(0.4f, 0), new Vector2(-0.4f, 0), new Vector2(0, 0.4f), new Vector2(0, -0.4f) })
                if (At(w, c + off, dir) != null) return;
        for (int i = 0; i < 30; i++)
        {
            var p = new Vector2(mn.X + (float)rng.NextDouble() * (mx.X - mn.X), mn.Y + (float)rng.NextDouble() * (mx.Y - mn.Y));
            if (At(w, p, i % 2 == 0 ? Vector2.UnitY : Vector2.UnitX) != null) return;
        }
    }

    /// <summary>The room's zones by kind; returns false when there is no template for that kind.</summary>
    public bool Compose(IList<PropStat> wantedHere)
    {
        var type = Room.Type;
        switch (type)
        {
            case RoomTypes.Bedroom: Bedroom(); Walls(1); Curtains(); break;
            case RoomTypes.Living or RoomTypes.Lounge or RoomTypes.Generic:
                {
                    // a long room gets two zones: the lounge near the door, the rest (asked-for objects, dining) beyond
                    var size = mx - mn;
                    bool longX = size.X >= size.Y;
                    float L = longX ? size.X : size.Y, Wd = longX ? size.Y : size.X;
                    if (L > Wd * 1.45f && L > 6.5f)
                    {
                        var midA = longX ? new Vector2(mn.X + L / 2, mx.Y) : new Vector2(mx.X, mn.Y + L / 2);
                        var midB = longX ? new Vector2(mn.X + L / 2, mn.Y) : new Vector2(mn.X, mn.Y + L / 2);
                        var door = Room.Doors.Count > 0 ? Room.Doors[0].At : mn;
                        bool doorLow = longX ? door.X < mn.X + L / 2 : door.Y < mn.Y + L / 2;
                        (Vector2, Vector2) low = (mn, midA), high = (midB, mx);
                        var (lz, other) = doorLow ? (low, high) : (high, low);
                        Lounge(lz.Item1, lz.Item2);
                        if (wantedHere.Count > 0) foreach (var w in wantedHere) Wanted(w, other.Item1, other.Item2);
                        else Dining(other.Item1 + new Vector2(0.4f), other.Item2 - new Vector2(0.4f));
                    }
                    else
                    {
                        foreach (var w in wantedHere) Wanted(w, mn, mx);
                        Lounge(mn, mx);
                    }
                    ReadingCorner(); Walls(3); Corners("plant", 2); Curtains();
                    break;
                }
            case RoomTypes.Dining: Dining(mn + new Vector2(0.4f), mx - new Vector2(0.4f)); Walls(2); Corners("plant", 1); Curtains(); break;
            case RoomTypes.Kitchen: Kitchen(); break;
            case RoomTypes.Bathroom: Bathroom(true); break;
            case RoomTypes.Toilet: Bathroom(false); break;
            case RoomTypes.Reception when (mx - mn).X * (mx - mn).Y > 28: Lobby(); break;
            case RoomTypes.Office when (mx - mn).X * (mx - mn).Y > 24: OpenSpace(); Walls(2); Corners("plant", 2); Curtains(); break;
            case RoomTypes.Office or RoomTypes.Reception: Office(); Walls(2); Curtains(); break;
            case RoomTypes.Meeting: Dining(mn + new Vector2(0.2f), mx - new Vector2(0.2f)); Walls(2); Corners("plant", 1); Curtains(); break;
            case RoomTypes.Bar: Bar(false); Walls(2); break;
            case RoomTypes.Club or RoomTypes.Vip: Bar(type == RoomTypes.Club); break;
            case RoomTypes.Shop: Shop(); Corners("plant", 1); break;
            default: return false;
        }
        SealClearances();
        return true;
    }
}
