using System.Numerics;
using CodeWalker.GameFiles;
using MoloMax.Core.Tools.Modular;

namespace MoloMax.Core.Gta.Game;

/// <summary>Vanilla interiors for the modular interior tools: their rooms, props and entity sets, and which props carry their own collision.</summary>
public sealed partial class GameFiles
{
    /// <summary>Names of every interior (MLO archetype) of the game, sorted.</summary>
    public List<string> InteriorNames()
    {
        BuildTypeIndex();
        return ytypOfMlo.Keys.Select(h => NameOf(h) ?? $"0x{h:X8}").Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// One interior as the game lays it out: its rooms (name and box) and every prop with its exact placement (interior
    /// space), its room (attached objects, or the room holding it for entity sets) and its entity set ("" when always there).
    /// Null when the game has no interior of that name.
    /// </summary>
    public VanillaInterior ReadInterior(string name)
    {
        BuildTypeIndex();
        uint h = JenkHash.GenHash((name ?? "").ToLowerInvariant());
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
