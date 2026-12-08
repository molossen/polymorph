using System.Text.Json;

namespace MoloMax;

/// <summary>
/// Interface language. The texts are written in English in the code; a language file (Assets/lang/&lt;code&gt;.json,
/// English text -> translated text) replaces them on screen. What a file does not have stays in English.
/// Widget labels keep their English ID (label###English), so a translation never changes or mixes up the widgets.
/// </summary>
public static class L
{
    public static readonly (string Code, string Name)[] Languages =
    {
        ("en", "English"), ("fr", "Français"), ("es", "Español"), ("de", "Deutsch"), ("it", "Italiano"),
        ("pt", "Português"), ("pt-BR", "Português (Brasil)"), ("pl", "Polski"), ("ja", "日本語"), ("zh", "中文"),
    };

    static Dictionary<string, string> map;
    public static string Code { get; private set; } = "en";
    /// <summary>The language needs Chinese / Japanese glyphs in the font atlas.</summary>
    public static bool Cjk => Code is "ja" or "zh";

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Assets", "lang");

    public static void Load(string code)
    {
        Code = string.IsNullOrEmpty(code) ? "en" : code;
        map = null;
        if (Code == "en") return;
        try
        {
            var f = Path.Combine(Folder, Code + ".json");
            if (File.Exists(f)) map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f));
        }
        catch { map = null; }
    }

    /// <summary>A text shown as it is (Text, tooltips, status).</summary>
    public static string T(string s)
    {
        if (map == null || string.IsNullOrEmpty(s)) return s;
        return map.TryGetValue(s, out var t) && !string.IsNullOrEmpty(t) ? t : s;
    }

    /// <summary>A widget label: the visible part is translated, the ImGui ID stays the English one.</summary>
    public static string TL(string s)
    {
        if (map == null || string.IsNullOrEmpty(s)) return s;
        int h = s.IndexOf("##", StringComparison.Ordinal);
        string vis = h < 0 ? s : s[..h];
        if (vis.Length == 0 || !map.TryGetValue(vis, out var t) || string.IsNullOrEmpty(t)) return s;
        if (h < 0) return t + "###" + s;                 // ID = the English label
        if (s.AsSpan(h).StartsWith("###")) return t + s[h..]; // ID already given
        return t + "###" + s;                            // label##id: ID = the whole English string
    }
}
