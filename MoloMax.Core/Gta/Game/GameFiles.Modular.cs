using System.Numerics;
using CodeWalker.GameFiles;
using MoloMax.Core.Tools.Modular;

namespace MoloMax.Core.Gta.Game;

/// <summary>Vanilla interiors for the modular interior tools: their rooms, props and entity sets, and which props carry their own collision.</summary>
public sealed partial class GameFiles
{
    /// <summary>Known names of vanilla interiors (CodeWalker's name index does not hold them): matched by hash.</summary>
    static readonly string[] KnownInteriors =
    {
        "v_franklins", "v_franklinshouse", "v_lesters", "v_lesterhouse", "v_trevors", "v_michael", "v_janitor", "v_trailer", "v_trailerb", "v_motel_mp", "v_studio_lo",
        "v_studio_hi", "v_apart_midspaz", "v_mid", "v_low", "v_hi", "v_methlab", "v_lab", "v_recycle", "v_garagel", "v_garagem", "v_garages", "v_cinema", "v_strip3",
        "v_gun", "v_gun2", "v_tattoo", "v_carshowroom", "v_bahama", "v_comedy", "v_coroner", "v_chopshop", "v_lab_meth", "v_31_tun", "v_fib01", "v_fib02", "v_fib03",
        "v_fib04", "v_farmhouse", "v_ranch", "v_hanger", "v_foundry", "v_abattoir", "v_sweat", "v_rockclub", "v_barbers", "v_clotheslo", "v_clothesmid", "v_clotheshi",
        "v_shop_247", "v_gasstation", "v_bank", "v_bank_fleeca", "v_jewel2", "v_psycheoffice", "v_torture", "v_dt_office", "v_lift", "v_police", "v_policehub",
        "v_hospital", "v_church", "v_cashdepot", "v_epsilonism", "v_stadium", "v_trailer_park", "v_lesters_factory", "v_franklins_house",
        "bkr_biker_dlc_int_ware01", "bkr_biker_dlc_int_ware02", "bkr_biker_dlc_int_ware03", "bkr_biker_dlc_int_ware04", "bkr_biker_dlc_int_ware05",
        "bkr_biker_dlc_int_01", "bkr_biker_dlc_int_02", "ex_exec_warehouse_placement_interior_0_int_warehouse_s_dlc_milo", "imp_impexp_interior_placement_interior_0_impexp_int_01_milo_",
        "gr_grdlc_int_01", "gr_grdlc_int_02", "xm_x17dlc_int_01", "ba_dlc_int_01_ba", "ch_dlc_casino_heist", "h4_dlc_int_01_h4", "sf_dlc_studio_sec", "sum_mp_apa_yacht",
        "apa_v_mp_h_01", "apa_v_mp_h_02", "apa_v_mp_h_03", "apa_v_mp_h_04", "apa_v_mp_h_05", "apa_v_mp_h_06", "apa_v_mp_h_07", "apa_v_mp_h_08",
        "hei_dlc_apart_high_new", "hei_hw1_blimp_interior_v_apart_midspaz_milo_", "hei_dlc_garage_high_new", "v_garagem_sp", "v_carmod", "v_carmod3", "v_lockup",
    };

    /// <summary>Every interior (MLO archetype) of the game: its hash, its name when known, the .ytyp holding it.</summary>
    public List<(uint Hash, string Name, string Ytyp)> InteriorEntries()
    {
        BuildTypeIndex();
        var known = KnownInteriors.ToDictionary(n => JenkHash.GenHash(n), n => n);
        return ytypOfMlo.Select(kv =>
        {
            var n = known.TryGetValue(kv.Key, out var k) ? k : JenkIndex.TryGetString(kv.Key);
            return (kv.Key, string.IsNullOrEmpty(n) ? null : n, System.IO.Path.GetFileNameWithoutExtension(kv.Value.NameLower ?? kv.Value.Name));
        }).ToList();
    }

    /// <summary>A label for every interior, sorted: its name, else its .ytyp and hash ("v_int_57 · 0x1A2B3C4D").</summary>
    public List<string> InteriorNames() => InteriorEntries().Select(e => e.Name ?? $"{e.Ytyp} · 0x{e.Hash:X8}").Distinct().OrderBy(n => n.StartsWith("v_") || n.Contains('_') && !n.Contains(" · ") ? 0 : 1).ThenBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// One interior as the game lays it out: its rooms (name and box) and every prop with its exact placement (interior
    /// space), its room (attached objects, or the room holding it for entity sets) and its entity set ("" when always there).
    /// Null when the game has no interior of that name.
    /// </summary>
    public VanillaInterior ReadInterior(string name)
    {
        BuildTypeIndex();
        // a name, or the label of an unnamed one ("v_int_57 · 0x1A2B3C4D")
        var hx = System.Text.RegularExpressions.Regex.Match(name ?? "", @"0x([0-9A-Fa-f]{8})");
        uint h = hx.Success ? Convert.ToUInt32(hx.Groups[1].Value, 16) : JenkHash.GenHash((name ?? "").ToLowerInvariant());
        if (!ytypOfMlo.TryGetValue(h, out var fe)) return null;
        var y = RpfFile.GetFile<YtypFile>(fe);
        var mlo = y?.AllArchetypes?.OfType<MloArchetype>().FirstOrDefault(a => a.Hash.Hash == h || a._BaseArchetypeDef.name.Hash == h);
        if (mlo == null) return null;
        var res = new VanillaInterior { Name = name, Ytyp = System.IO.Path.GetFileNameWithoutExtension(fe.NameLower ?? fe.Name) };
        var ents = mlo.entities ?? Array.Empty<MCEntityDef>();
        var roomOf = new string[ents.Length];
        foreach (var r in mlo.rooms ?? Array.Empty<MCMloRoomDef>())
        {
            var rn = r.RoomName ?? "";
            res.Rooms.Add((rn, new Vector3(r.BBMin.X, r.BBMin.Y, r.BBMin.Z), new Vector3(r.BBMax.X, r.BBMax.Y, r.BBMax.Z)));
            foreach (var idx in r.AttachedObjects ?? Array.Empty<uint>()) if (idx < roomOf.Length) roomOf[idx] = rn;
        }
        string RoomHolding(Vector3 p)
        {
            foreach (var r in res.Rooms.Skip(1))
                if (p.X >= r.Min.X && p.X <= r.Max.X && p.Y >= r.Min.Y && p.Y <= r.Max.Y && p.Z >= r.Min.Z && p.Z <= r.Max.Z) return r.Name;
            return res.Rooms.Count > 0 ? res.Rooms[0].Name : "";
        }
        void Add(MCEntityDef e, string room, string set)
        {
            var d = e._Data;
            uint ah = d.archetypeName.Hash;
            var q = new Quaternion(d.rotation.X, d.rotation.Y, d.rotation.Z, d.rotation.W);
            q = q.IsIdentity || q.LengthSquared() < 1e-8f ? Quaternion.Identity : Quaternion.Conjugate(Quaternion.Normalize(q)); // stored conjugate
            var pos = new Vector3(d.position.X, d.position.Y, d.position.Z);
            var box = boxOfArchetype.TryGetValue(ah, out var b) ? b : (new Vector3(-0.25f), new Vector3(0.25f));
            res.Entities.Add(new VanillaEntity(ah, NameOf(ah) ?? $"0x{ah:X8}", pos, q, box.Item1, box.Item2, room ?? RoomHolding(pos), set));
        }
        for (int i = 0; i < ents.Length; i++) Add(ents[i], roomOf[i], "");
        // the room boxes of the .ytyp are not in the interior's space for every interior: each room's box is made again
        // from what stands in it (its shell pieces and props)
        for (int ri = 1; ri < res.Rooms.Count; ri++)
        {
            var name0 = res.Rooms[ri].Name;
            var mine = res.Entities.Where(e => e.Room == name0).ToList();
            if (mine.Count == 0) continue;
            var pts = mine.SelectMany(e => Enumerable.Range(0, 8).Select(k => e.Position + Vector3.Transform(new Vector3((k & 1) == 0 ? e.BoxMin.X : e.BoxMax.X, (k & 2) == 0 ? e.BoxMin.Y : e.BoxMax.Y, (k & 4) == 0 ? e.BoxMin.Z : e.BoxMax.Z), e.Rotation))).ToList();
            res.Rooms[ri] = (name0, pts.Aggregate(Vector3.Min), pts.Aggregate(Vector3.Max));
        }
        foreach (var s in mlo.entitySets ?? Array.Empty<MCMloEntitySet>())
        {
            var sn = s.Name ?? s.Data.name.ToString();
            foreach (var e in s.Entities ?? Array.Empty<MCEntityDef>()) Add(e, null, sn);
        }
        return res;
    }

    readonly System.Collections.Concurrent.ConcurrentDictionary<uint, bool?> collisionOf = new();

    /// <summary>
    /// Whether a prop carries its own collision: a fragment (.yft) always does; a prop whose archetype names a physics
    /// dictionary does; otherwise the bound of its .ydr, or of its drawable in its .ydd, decides. Null when its model is
    /// not in the archives.
    /// </summary>
    public bool? HasOwnCollision(uint archetypeHash)
    {
        if (collisionOf.TryGetValue(archetypeHash, out var known)) return known;
        BuildTypeIndex();
        bool? res = null;
        try
        {
            if (physOfArchetype.ContainsKey(archetypeHash)) res = true;
            else
            {
                var a = FindModel(archetypeHash);
                if (a != null)
                {
                    if (a.Ext == ".yft") res = true;
                    else if (a.Ext == ".ydr") res = RpfFile.GetFile<YdrFile>(a.Entry)?.Drawable?.Bound != null;
                }
                else if (yddOfArchetype.TryGetValue(archetypeHash, out var dh) && yddByHash.TryGetValue(dh, out var dd))
                {
                    var ydd = RpfFile.GetFile<YddFile>(dd.Entry);
                    uint asset = AssetOf(archetypeHash);
                    var dr = ydd?.Dict != null && (ydd.Dict.TryGetValue(asset, out var x) || ydd.Dict.TryGetValue(archetypeHash, out x)) ? x : null;
                    res = dr == null ? null : dr.Bound != null;
                }
            }
        }
        catch { res = null; }
        collisionOf[archetypeHash] = res;
        return res;
    }
}
