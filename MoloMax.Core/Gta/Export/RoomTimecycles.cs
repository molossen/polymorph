using System.Globalization;
using System.Xml.Linq;

namespace MoloMax.Core.Gta.Export;

public static class RoomTimecycles
{
    const string Marker = "Polymorph room timecycles";
    const string Begin = "-- BEGIN " + Marker, End = "-- END " + Marker;
    static string Relative(string res) => $"stream/mlo/{res}_timecycles.xml";

    // Run before writing the game files. Never overwrite an unrelated XML or a hand-edited block.
    internal static XDocument Prepare(MloLayout layout, string root, string res)
    {
        var doc = new XDocument(new XComment(Marker), new XElement("timecycle_modifier_data", new XAttribute("version", "1.000000")));
        var hashes = new HashSet<uint>();
        foreach (var room in layout.Rooms)
        {
            if (room.Source?.Gta.CustomTimecycle is not { } settings) continue;
            var original = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(room.Timecycle ?? ""));
            doc.Root.Add(new XComment("original=" + original));
            room.Timecycle = $"pm_{MetaXml.Jenkins(res):x8}_{MetaXml.Jenkins(room.Name):x8}";
            if (!hashes.Add(MetaXml.Jenkins(room.Timecycle))) throw new InvalidDataException("Timecycle name conflict. Rename the room.");
            var vars = settings.Variables();
            doc.Root.Add(new XElement("modifier", new XAttribute("name", room.Timecycle),
                new XAttribute("numMods", vars.Count), new XAttribute("userFlags", 0),
                vars.Select(v => new XElement(v.Key, v.Value.ToString("0.000", CultureInfo.InvariantCulture) + " 0.000"))));
        }
        var file = Path.Combine(root, Relative(res));
        var manifest = Path.Combine(root, "fxmanifest.lua");
        string text = File.Exists(manifest) ? File.ReadAllText(manifest) : "";
        if (!doc.Root.HasElements && !text.Contains(Begin)) return null;
        if (File.Exists(file) && !Owned(file)) throw new IOException("Existing timecycle XML belongs to another author: " + file);
        if (text.Contains(Begin) || text.Contains(End))
        {
            if (!text.Replace("\r\n", "\n").Contains(Block(res)) || text.Split(Begin).Length != 2 || text.Split(End).Length != 2)
                throw new IOException("Check the edited Polymorph timecycle block in fxmanifest.lua.");
        }
        else if (text.Contains(Relative(res), StringComparison.OrdinalIgnoreCase))
            throw new IOException("The manifest already references " + Relative(res));
        return doc;
    }

    static string Block(string res) =>
        $"{Begin}\nfiles {{ '{Relative(res)}' }}\ndata_file 'TIMECYCLEMOD_FILE' '{Relative(res)}'\n{End}";

    internal static void Write(XDocument doc, string root, string res, List<string> files)
    {
        if (doc == null) return;
        string manifest = Path.Combine(root, "fxmanifest.lua"), path = Path.Combine(root, Relative(res));
        var text = File.ReadAllText(manifest);
        if (doc.Root.HasElements)
        {
            doc.Save(path);
            files.Add(Path.GetRelativePath(root, path));
            if (!text.Contains(Begin)) File.AppendAllText(manifest, "\n" + Block(res) + "\n");
        }
        else
        {
            int start = text.IndexOf(Begin, StringComparison.Ordinal);
            int after = text.IndexOf(End, start, StringComparison.Ordinal) + End.Length;
            File.WriteAllText(manifest, text.Remove(start, after - start));
            if (File.Exists(path) && Owned(path)) File.Delete(path);
        }
    }

    static bool Owned(string file)
    {
        using var reader = File.OpenText(file);
        return (reader.ReadLine() ?? "").StartsWith("<?xml") && reader.ReadLine() == $"<!--{Marker}-->";
    }

    public sealed record Profile(RoomAmbience Settings, string Original);

    public static Dictionary<uint, Profile> Read(string ytyp)
    {
        var file = Path.ChangeExtension(ytyp, null) + "_timecycles.xml";
        var result = new Dictionary<uint, Profile>();
        if (!File.Exists(file) || !Owned(file)) return result;
        foreach (var mod in XDocument.Load(file).Root.Elements("modifier"))
        {
            float ReadValue(string name) => float.Parse(mod.Element(name)?.Value.Split(' ')[0]
                ?? throw new InvalidDataException("Missing " + name), CultureInfo.InvariantCulture);
            var values = new RoomAmbience(ReadValue("natural_ambient_multiplier"), ReadValue("artificial_int_ambient_multiplier"),
                ReadValue("ssao_inten"), ReadValue("postfx_vignetting_intensity"), ReadValue("postfx_desaturation"));
            values.Variables();
            var original = mod.PreviousNode is XComment note && note.Value.StartsWith("original=")
                ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(note.Value[9..])) : "";
            result.Add(MetaXml.Jenkins((string)mod.Attribute("name") ?? throw new InvalidDataException("Missing name")), new(values, original));
        }
        return result;
    }
}
