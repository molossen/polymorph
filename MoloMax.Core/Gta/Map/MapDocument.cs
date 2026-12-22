using System.Numerics;
using Cw = CodeWalker.GameFiles;
using SDX = SharpDX;

namespace MoloMax.Core.Gta.Map;

/// <summary>One placed archetype of a .ymap (CEntityDef), in world space with its real rotation.</summary>
public sealed class MapEntity
{
    public uint ArchetypeHash;
    /// <summary>Archetype name when known (game index, JenkIndex or set by the editor).</summary>
    public string Archetype;
    public Vector3 Position;
    public Quaternion Rotation = Quaternion.Identity;
    public Vector3 Scale = Vector3.One;
    public float LodDist = 200;
    public uint Flags = 32;
    public int LodLevel = 5; // LODTYPES_DEPTH_ORPHANHD
    /// <summary>Interior placement (CMloInstanceDef): shown, moved as a whole, its rooms are not edited here.</summary>
    public bool IsMlo;
    public uint Guid;
    /// <summary>LOD tree (read from the file): place in the map's entity list, parent's place in the parent map (-1 none),
    /// distance under which the children replace this entity, number of children.</summary>
    public int Index = -1, ParentIndex = -1, NumChildren;
    public float ChildLodDist;
    internal Cw.YmapEntityDef Def;

    /// <summary>HD (or orphan HD) entity: the one the player sees up close. LOD / SLOD entities are the far versions.</summary>
    public bool IsHd => LodLevel is 0 or 5;
    public string DisplayName => Archetype ?? $"0x{ArchetypeHash:X8}";
}

/// <summary>A parking spot of a map (CCarGen): where the game may park a car. The spot is <see cref="Length"/> long along
/// its <see cref="Yaw"/> (towards the front of the car) and <see cref="Width"/> wide.</summary>
public sealed class MapCarGen
{
    public Vector3 Position;
    /// <summary>Direction of the front of the car, radians around Z (0 = +X).</summary>
    public float Yaw;
    public float Length = 5, Width = 2.5f;
    /// <summary>Car model (name or 8-digit hex hash), empty: any car of <see cref="PopGroup"/> or of the area.</summary>
    public string Model = "";
    public uint Flags;
    public int Color1 = -1, Color2 = -1, Color3 = -1, Color4 = -1;
    /// <summary>Population group (name or hex hash), empty: none.</summary>
    public string PopGroup = "";
    public int Livery = -1;
    internal Cw.YmapCarGen Def;
}

/// <summary>A box occluder of a map: the game does not draw what is hidden behind it. Turned around Z only; stored in
/// quarters of a metre.</summary>
public sealed class MapOccluderBox
{
    public Vector3 Center, Size = new(4);
    /// <summary>Direction of the box's X axis, radians around Z.</summary>
    public float Angle;
    internal Cw.YmapBoxOccluder Def;
}

/// <summary>An occluder model of a map: triangles in world coordinates (at most 256 corners per model in the file).</summary>
public sealed class MapOccludeModel
{
    public Vector3[] Vertices = Array.Empty<Vector3>();
    /// <summary>Corner numbers, three per triangle.</summary>
    public int[] Triangles = Array.Empty<int>();
    public uint Flags;
    internal Cw.YmapOccludeModel Def;
}

/// <summary>
/// A .ymap opened for editing: a game map, a file from disk or a new one. Everything CodeWalker reads is kept
/// (LOD links, car generators, occluders, lights...), only the entities are edited, so saving a game map gives back
/// the same map with your changes; FiveM streams it in place of the original when it has the same name.
/// </summary>
public sealed class MapDocument
{
    public string Name;
    public Cw.YmapFile Ymap;
    public readonly List<MapEntity> Entities = new();
    /// <summary>Parking spots (car generators) of the map; edited and saved with it.</summary>
    public readonly List<MapCarGen> CarGens = new();
    /// <summary>Occluders of the map (the game keeps most of them in maps of their own, *_occl*).</summary>
    public readonly List<MapOccluderBox> OccluderBoxes = new();
    public readonly List<MapOccludeModel> OccludeModels = new();
    public bool Modified;
    /// <summary>Came from the game archives (else from disk or new).</summary>
    public bool FromGame;
    public string FilePath;
    public Vector3 EntitiesMin, EntitiesMax, StreamingMin, StreamingMax;
    public uint Flags, ContentFlags;
    public string Parent;
    /// <summary>Name hashes of this map and of its parent map (LOD tree links between maps).</summary>
    public uint NameHash, ParentHash;

    static Vector3 V(SDX.Vector3 v) => new(v.X, v.Y, v.Z);
    static SDX.Vector3 S(Vector3 v) => new(v.X, v.Y, v.Z);
    static Quaternion Q(SDX.Quaternion q) => new(q.X, q.Y, q.Z, q.W);

    public static MapDocument New(string name)
    {
        name = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
        var y = new Cw.YmapFile();
        y.RpfFileEntry = new Cw.RpfResourceFileEntry { Name = name + ".ymap" };
        y.Name = name + ".ymap";
        Cw.JenkIndex.Ensure(name);
        y._CMapData.name = Cw.JenkHash.GenHash(name);
        y._CMapData.parent = new Cw.MetaHash(0);
        y._CMapData.contentFlags = 1;
        y.AllEntities = Array.Empty<Cw.YmapEntityDef>();
        y.RootEntities = Array.Empty<Cw.YmapEntityDef>();
        y.Loaded = true;
        return new MapDocument { Name = name, Ymap = y, Modified = true };
    }

    /// <summary>A .ymap from disk, binary or CodeWalker / Sollumz XML (.ymap.xml).</summary>
    public static MapDocument LoadFile(string path, Func<uint, string> names = null)
    {
        if (path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            var doc = new System.Xml.XmlDocument(); doc.Load(path);
            var data = Cw.XmlMeta.GetData(doc, Cw.MetaFormat.RSC, Path.GetDirectoryName(path)) ?? throw new InvalidDataException("CodeWalker could not read this XML.");
            var d = Load(data, Path.GetFileName(path).Replace(".xml", "", StringComparison.OrdinalIgnoreCase), names);
            d.FilePath = path; return d;
        }
        var b = Load(File.ReadAllBytes(path), Path.GetFileName(path), names);
        b.FilePath = path; return b;
    }

    public static MapDocument Load(byte[] data, string name, Func<uint, string> names = null)
    {
        var y = new Cw.YmapFile();
        y.RpfFileEntry = new Cw.RpfResourceFileEntry { Name = Path.GetFileName(name) };
        y.Load(data);
        return FromYmap(y, name, names);
    }

    public static MapDocument FromYmap(Cw.YmapFile y, string name, Func<uint, string> names = null)
    {
        var d = new MapDocument { Name = Path.GetFileNameWithoutExtension(name).ToLowerInvariant(), Ymap = y };
        var md = y._CMapData;
        d.EntitiesMin = V(md.entitiesExtentsMin); d.EntitiesMax = V(md.entitiesExtentsMax);
        d.StreamingMin = V(md.streamingExtentsMin); d.StreamingMax = V(md.streamingExtentsMax);
        d.Flags = md.flags; d.ContentFlags = md.contentFlags;
        d.NameHash = md.name.Hash; d.ParentHash = md.parent.Hash;
        d.Parent = md.parent.Hash != 0 ? (names?.Invoke(md.parent.Hash) ?? Cw.JenkIndex.TryGetString(md.parent.Hash)) : null;
        if (y.AllEntities != null)
            for (int ei = 0; ei < y.AllEntities.Length; ei++)
            {
                var e = y.AllEntities[ei];
                if (e == null || e.MloParent != null) continue;
                var c = e._CEntityDef;
                uint h = c.archetypeName.Hash;
                string n = names?.Invoke(h);
                if (string.IsNullOrEmpty(n)) { var s = Cw.JenkIndex.TryGetString(h); n = string.IsNullOrEmpty(s) ? null : s; }
                d.Entities.Add(new MapEntity
                {
                    ArchetypeHash = h, Archetype = n,
                    Position = V(e.Position), Rotation = Quaternion.Normalize(Q(e.Orientation)), Scale = V(e.Scale),
                    LodDist = c.lodDist, Flags = c.flags, LodLevel = (int)c.lodLevel, IsMlo = e.IsMlo, Guid = c.guid, Def = e,
                    Index = ei, ParentIndex = c.parentIndex, NumChildren = (int)c.numChildren, ChildLodDist = c.childLodDist,
                });
            }
        if (y.CarGenerators != null)
            foreach (var g in y.CarGenerators)
            {
                if (g == null) continue;
                var c = g._CCarGen;
                d.CarGens.Add(new MapCarGen
                {
                    Position = V(c.position), Yaw = MathF.Atan2(c.orientY, c.orientX),
                    Length = MathF.Max(0.5f, MathF.Sqrt(c.orientX * c.orientX + c.orientY * c.orientY)), Width = c.perpendicularLength,
                    Model = HashName(c.carModel.Hash, names), Flags = c.flags,
                    Color1 = c.bodyColorRemap1, Color2 = c.bodyColorRemap2, Color3 = c.bodyColorRemap3, Color4 = c.bodyColorRemap4,
                    PopGroup = HashName(c.popGroup.Hash, names), Livery = c.livery, Def = g,
                });
            }
        if (y.BoxOccluders != null)
            foreach (var b in y.BoxOccluders)
            {
                if (b == null) continue;
                var bx = b._Box;
                // X axis of the box: (cos a, sin a); the file keeps sin a in iCosZ and cos a in iSinZ (CodeWalker's names)
                d.OccluderBoxes.Add(new MapOccluderBox
                {
                    Center = new Vector3(bx.iCenterX, bx.iCenterY, bx.iCenterZ) / 4f, Size = new Vector3(bx.iLength, bx.iWidth, bx.iHeight) / 4f,
                    Angle = MathF.Atan2(bx.iCosZ, bx.iSinZ), Def = b,
                });
            }
        if (y.OccludeModels != null)
            foreach (var m in y.OccludeModels)
            {
                if (m?.Vertices == null || m.Indices == null) continue;
                d.OccludeModels.Add(new MapOccludeModel
                {
                    Vertices = m.Vertices.Select(V).ToArray(), Triangles = m.Indices.Select(i => (int)i).ToArray(), Flags = m._OccludeModel.flags, Def = m,
                });
            }
        return d;
    }

    public void RemoveOccluderBox(MapOccluderBox b)
    {
        if (!OccluderBoxes.Remove(b)) return;
        if (b.Def != null) Ymap.RemoveBoxOccluder(b.Def);
        Modified = true;
    }

    public void RemoveOccludeModel(MapOccludeModel m)
    {
        if (!OccludeModels.Remove(m)) return;
        if (m.Def != null) Ymap.RemoveOccludeModel(m.Def);
        Modified = true;
    }

    static string HashName(uint h, Func<uint, string> names)
    {
        if (h == 0) return "";
        var n = names?.Invoke(h);
        if (string.IsNullOrEmpty(n)) n = Cw.JenkIndex.TryGetString(h);
        return string.IsNullOrEmpty(n) ? h.ToString("X8") : n;
    }

    /// <summary>A model / group name typed by the user (or an 8-digit hex hash) as a hash; empty: 0.</summary>
    public static uint NameOrHash(string s)
    {
        s = (s ?? "").Trim();
        if (s.Length == 0) return 0;
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        if (s.Length == 8 && uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var hx)) return hx;
        return Hash(s);
    }

    /// <summary>Adds a parking spot.</summary>
    public MapCarGen AddCarGen(Vector3 position, float yaw)
    {
        var g = new MapCarGen { Position = position, Yaw = yaw };
        CarGens.Add(g); Modified = true;
        return g;
    }

    public void RemoveCarGen(MapCarGen g)
    {
        if (!CarGens.Remove(g)) return;
        if (g.Def != null) Ymap.RemoveCarGen(g.Def);
        Modified = true;
    }

    /// <summary>Adds a new entity (an archetype of the game or of the project).</summary>
    public MapEntity Add(string archetype, Vector3 position, Quaternion rotation, Vector3 scale, float lodDist = 200)
    {
        archetype = archetype.ToLowerInvariant();
        Cw.JenkIndex.Ensure(archetype);
        var e = new MapEntity
        {
            Archetype = archetype, ArchetypeHash = Cw.JenkHash.GenHash(archetype), Position = position, Rotation = Quaternion.Normalize(rotation),
            Scale = scale, LodDist = lodDist, Guid = NewGuid(archetype, position),
        };
        Entities.Add(e);
        Modified = true;
        return e;
    }

    public void Remove(MapEntity e)
    {
        if (!Entities.Remove(e)) return;
        if (e.Def != null && Ymap.AllEntities != null && Ymap.AllEntities.Contains(e.Def)) Ymap.RemoveEntity(e.Def);
        Modified = true;
    }

    /// <summary>Archetype name hash (GTA joaat), remembered so the name shows when read back.</summary>
    public static uint Hash(string name)
    {
        name = (name ?? "").ToLowerInvariant();
        Cw.JenkIndex.Ensure(name);
        return Cw.JenkHash.GenHash(name);
    }

    /// <summary>Is this text (a name, or the 8 hex digits shown while the name was unknown) that archetype?</summary>
    public static bool SameArchetype(string text, string name, uint hash) =>
        string.Equals(text, name, StringComparison.OrdinalIgnoreCase) || string.Equals(text, hash.ToString("X8"), StringComparison.OrdinalIgnoreCase);

    static uint NewGuid(string name, Vector3 p) => Cw.JenkHash.GenHash($"{name}_{p.X:0.00}_{p.Y:0.00}_{p.Z:0.00}_{Environment.TickCount64}");

    /// <summary>
    /// Writes the entities back into the CodeWalker map and returns the .ymap bytes.
    /// <paramref name="archetypeBounds"/> gives the local box of an archetype (for the extents); unknown ones use a 1 m box.
    /// </summary>
    public byte[] Save(Func<uint, (Vector3 Min, Vector3 Max)?> archetypeBounds = null)
    {
        foreach (var e in Entities)
        {
            if (e.Def == null)
            {
                var c = new Cw.CEntityDef
                {
                    archetypeName = new Cw.MetaHash(e.ArchetypeHash), flags = e.Flags, guid = e.Guid, parentIndex = -1,
                    lodDist = e.LodDist, childLodDist = 0, lodLevel = (Cw.rage__eLodType)e.LodLevel, numChildren = 0,
                    priorityLevel = Cw.rage__ePriorityLevel.PRI_REQUIRED, ambientOcclusionMultiplier = 255, artificialAmbientOcclusion = 255,
                    scaleXY = 1, scaleZ = 1, rotation = new SDX.Vector4(0, 0, 0, 1), position = S(e.Position),
                };
                e.Def = new Cw.YmapEntityDef(Ymap, 0, ref c);
                Ymap.AddEntity(e.Def);
            }
            var d = e.Def;
            var c2 = d._CEntityDef;
            c2.position = S(e.Position);
            var q = Quaternion.Normalize(e.Rotation);
            // CMloInstanceDef rotations are stored as is, CEntityDef ones inverted
            var stored = e.IsMlo ? q : Quaternion.Conjugate(q);
            c2.rotation = new SDX.Vector4(stored.X, stored.Y, stored.Z, stored.W);
            c2.scaleXY = e.Scale.X; c2.scaleZ = e.Scale.Z;
            c2.lodDist = e.LodDist; c2.flags = e.Flags;
            d._CEntityDef = c2;
            d.Position = S(e.Position);
            d.Orientation = new SDX.Quaternion(q.X, q.Y, q.Z, q.W);
            d.Scale = new SDX.Vector3(e.Scale.X, e.Scale.X, e.Scale.Z);
        }
        foreach (var g in CarGens)
        {
            var c = g.Def?._CCarGen ?? new Cw.CCarGen();
            c.position = S(g.Position);
            c.orientX = MathF.Cos(g.Yaw) * g.Length; c.orientY = MathF.Sin(g.Yaw) * g.Length;
            c.perpendicularLength = g.Width;
            c.carModel = new Cw.MetaHash(NameOrHash(g.Model)); c.flags = g.Flags;
            c.bodyColorRemap1 = g.Color1; c.bodyColorRemap2 = g.Color2; c.bodyColorRemap3 = g.Color3; c.bodyColorRemap4 = g.Color4;
            c.popGroup = new Cw.MetaHash(NameOrHash(g.PopGroup)); c.livery = (sbyte)Math.Clamp(g.Livery, -1, 127);
            if (g.Def == null) { g.Def = new Cw.YmapCarGen(Ymap, c); Ymap.AddCarGen(g.Def); }
            else { g.Def._CCarGen = c; g.Def.Position = c.position; g.Def.CalcOrientation(); }
        }
        foreach (var b in OccluderBoxes)
        {
            if (b.Def == null) { b.Def = new Cw.YmapBoxOccluder(Ymap, new Cw.BoxOccluder()); Ymap.AddBoxOccluder(b.Def); }
            b.Def.Position = S(b.Center);
            b.Def.SetSize(S(Vector3.Max(b.Size, new Vector3(0.25f))));
            b.Def.Orientation = SDX.Quaternion.RotationAxis(SDX.Vector3.UnitZ, b.Angle);
        }
        if (OccluderBoxes.Count == 0) { Ymap.BoxOccluders = null; Ymap.CBoxOccluders = null; }
        // occluder models: at most 256 corners each in the file, bigger ones are cut into several
        foreach (var m in OccludeModels.ToList())
        {
            var parts = SplitOccludeModel(m);
            if (parts.Count == 0) { RemoveOccludeModel(m); continue; }
            for (int k = 0; k < parts.Count; k++)
            {
                var part = parts[k];
                if (k > 0) { OccludeModels.Add(part); }
                if (part.Def == null)
                {
                    part.Def = new Cw.YmapOccludeModel(Ymap, new Cw.OccludeModel { flags = part.Flags });
                    Ymap.AddOccludeModel(part.Def);
                }
                var tris = new List<Cw.YmapOccludeModelTriangle>();
                for (int t = 0; t + 2 < part.Triangles.Length; t += 3)
                    tris.Add(new Cw.YmapOccludeModelTriangle(part.Def, S(part.Vertices[part.Triangles[t]]), S(part.Vertices[part.Triangles[t + 1]]), S(part.Vertices[part.Triangles[t + 2]]), tris.Count));
                part.Def.Triangles = tris.ToArray();
                var oc = part.Def._OccludeModel; oc.flags = part.Flags; part.Def._OccludeModel = oc;
            }
            if (parts.Count > 0 && parts[0] != m) { m.Vertices = parts[0].Vertices; m.Triangles = parts[0].Triangles; }
        }
        if (OccludeModels.Count == 0) { Ymap.OccludeModels = null; Ymap.COccludeModels = null; }
        // extents: entity boxes and their streaming distance
        var emn = new Vector3(float.MaxValue); var emx = new Vector3(float.MinValue);
        var smn = new Vector3(float.MaxValue); var smx = new Vector3(float.MinValue);
        foreach (var e in Entities)
        {
            var b = archetypeBounds?.Invoke(e.ArchetypeHash) ?? (new Vector3(-0.5f), new Vector3(0.5f));
            var (bmn, bmx) = WorldBox(b.Min * new Vector3(e.Scale.X, e.Scale.X, e.Scale.Z), b.Max * new Vector3(e.Scale.X, e.Scale.X, e.Scale.Z), e.Position, e.Rotation);
            emn = Vector3.Min(emn, bmn); emx = Vector3.Max(emx, bmx);
            smn = Vector3.Min(smn, bmn - new Vector3(e.LodDist)); smx = Vector3.Max(smx, bmx + new Vector3(e.LodDist));
        }
        foreach (var g in CarGens)
        {
            var r = new Vector3(MathF.Max(g.Length, g.Width) * 0.5f + 1);
            emn = Vector3.Min(emn, g.Position - r); emx = Vector3.Max(emx, g.Position + r);
            smn = Vector3.Min(smn, g.Position - r - new Vector3(100)); smx = Vector3.Max(smx, g.Position + r + new Vector3(100));
        }
        foreach (var b in OccluderBoxes)
        {
            var r = new Vector3(b.Size.Length() * 0.5f);
            emn = Vector3.Min(emn, b.Center - r); emx = Vector3.Max(emx, b.Center + r);
            smn = Vector3.Min(smn, b.Center - r - new Vector3(300)); smx = Vector3.Max(smx, b.Center + r + new Vector3(300));
        }
        foreach (var m in OccludeModels)
            foreach (var v in m.Vertices)
            {
                emn = Vector3.Min(emn, v); emx = Vector3.Max(emx, v);
                smn = Vector3.Min(smn, v - new Vector3(300)); smx = Vector3.Max(smx, v + new Vector3(300));
            }
        if (Entities.Count == 0 && CarGens.Count == 0 && OccluderBoxes.Count == 0 && OccludeModels.Count == 0) { emn = emx = smn = smx = Vector3.Zero; }
        var md = Ymap._CMapData;
        md.entitiesExtentsMin = S(emn); md.entitiesExtentsMax = S(emx);
        md.streamingExtentsMin = S(smn); md.streamingExtentsMax = S(smx);
        if (md.contentFlags == 0) md.contentFlags = 1;
        Ymap._CMapData = md;
        EntitiesMin = emn; EntitiesMax = emx; StreamingMin = smn; StreamingMax = smx;
        var data = Ymap.Save();
        Modified = false;
        return data;
    }

    /// <summary>An occluder model cut into models of at most 255 corners (the file numbers them on one byte). The first
    /// part reuses the model itself.</summary>
    static List<MapOccludeModel> SplitOccludeModel(MapOccludeModel m)
    {
        var parts = new List<MapOccludeModel>();
        var srcV = m.Vertices; var srcT = m.Triangles; // the first part replaces the model's own arrays
        var verts = new List<Vector3>(); var tris = new List<int>(); var map = new Dictionary<int, int>();
        void Flush()
        {
            if (tris.Count == 0) return;
            var part = parts.Count == 0 ? m : new MapOccludeModel { Flags = m.Flags };
            part.Vertices = verts.ToArray(); part.Triangles = tris.ToArray();
            parts.Add(part);
            verts = new(); tris = new(); map = new();
        }
        for (int t = 0; t + 2 < srcT.Length; t += 3)
        {
            int need = 0;
            for (int k = 0; k < 3; k++) if (!map.ContainsKey(srcT[t + k])) need++;
            if (verts.Count + need > 255) Flush();
            for (int k = 0; k < 3; k++)
            {
                int src = srcT[t + k];
                if (!map.TryGetValue(src, out var dst)) { dst = verts.Count; verts.Add(srcV[src]); map[src] = dst; }
                tris.Add(dst);
            }
        }
        Flush();
        return parts;
    }

    public static (Vector3 Min, Vector3 Max) WorldBox(Vector3 mn, Vector3 mx, Vector3 pos, Quaternion rot)
    {
        var a = new Vector3(float.MaxValue); var b = new Vector3(float.MinValue);
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) != 0 ? mx.X : mn.X, (i & 2) != 0 ? mx.Y : mn.Y, (i & 4) != 0 ? mx.Z : mn.Z);
            var w = Vector3.Transform(c, rot) + pos;
            a = Vector3.Min(a, w); b = Vector3.Max(b, w);
        }
        return (a, b);
    }
}
