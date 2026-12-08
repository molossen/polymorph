using System.Numerics;
using ImGuiNET;
using MoloMax.UI;
#if MAP_ENGINE
using Polymorph.MapEngine;
#endif

namespace MoloMax.Editor;

/// <summary>
/// Characters: the game's peds and animals, one at a time in a large view turning around it, with their outfits and
/// any animation (clip) of the game's animation dictionaries (.ycd) played in a loop. Uses the game opened by MAP mode.
/// </summary>
public sealed partial class EditorApp
{
    bool charOpen;
    public void OpenCharacters() { charOpen = true; }
    string charSearch = "", animSearch = "", charAnimFile;
    int charFilter; // 0 all, 1 humans, 2 animals
    bool charDragging;
    internal string CharacterShown, CharacterClip;
    internal bool CharacterImageShown;

#if MAP_ENGINE
    CharacterViewer charViewer;

    void DrawCharacters()
    {
        if (!charOpen) return;
        ImGui.SetNextWindowSize(new Vector2(1180, 700), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(new Vector2(gpu.Width / 2f - 590, menuH + toolbarH + 40), ImGuiCond.FirstUseEver);
        if (!ImGui.Begin("Characters (peds and animals)###characters", ref charOpen, ImGuiWindowFlags.NoSavedSettings)) { ImGui.End(); return; }
        if (!charOpen) { ImGui.End(); return; }
        if (mapEngine is not { HasMap: true })
        {
            Ui.TextWrapped("The characters come from the game: open MAP mode once so the game is read, then come back here.");
            if (!MapMode && ImGui.Button(MoloMax.L.TL("Go to MAP mode"), new Vector2(220, 28))) SetMapMode(true);
            else if (MapMode) Ui.TextDisabled(MapEngineStatus);
            ImGui.End(); return;
        }
        charViewer ??= mapEngine.CreateCharacterViewer();
        var v = charViewer;
        float listW = 300;
        // ---- left: the peds
        ImGui.BeginChild("##peds", new Vector2(listW, 0), ImGuiChildFlags.Borders);
        ImGui.SetNextItemWidth(-1); ImGui.InputTextWithHint(MoloMax.L.TL("##pedsearch"), "Search a ped (e.g. cop, a_m_y, a_c_)...", ref charSearch, 64);
        ImGui.RadioButton(MoloMax.L.TL("All"), ref charFilter, 0); ImGui.SameLine(); ImGui.RadioButton(MoloMax.L.TL("Humans"), ref charFilter, 1); ImGui.SameLine(); ImGui.RadioButton(MoloMax.L.TL("Animals"), ref charFilter, 2);
        var names = v.PedNames();
        if (names == null) Ui.TextDisabled("listing the game's peds...");
        else
        {
            var rows = names.Where(n => (charFilter == 0 || (charFilter == 2) == n.StartsWith("a_c_", StringComparison.OrdinalIgnoreCase))
                                        && (charSearch.Length == 0 || n.Contains(charSearch, StringComparison.OrdinalIgnoreCase))).ToList();
            Ui.TextDisabled($"{rows.Count:N0} of {names.Count:N0}");
            ImGui.BeginChild("##pedlist");
            foreach (var r in rows)
                if (ImGui.Selectable(r, v.Shown == r)) { v.Show(r); CharacterShown = r; }
            ImGui.EndChild();
        }
        ImGui.EndChild();
        ImGui.SameLine();
        // ---- middle: the view
        float animW = 320;
        var avail = ImGui.GetContentRegionAvail();
        var viewSize = new Vector2(MathF.Max(64, avail.X - animW - 8), MathF.Max(64, avail.Y - 64));
        ImGui.BeginGroup();
        int w = (int)viewSize.X, h = (int)viewSize.Y;
        IntPtr srv = IntPtr.Zero;
        try { srv = v.Shown != null ? v.Render(w, h) : IntPtr.Zero; } catch (Exception e) { Ui.TextColored(new Vector4(1, 0.4f, 0.3f, 1), e.Message); }
        gpu.BindBackBuffer();
        var p0 = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##charview", viewSize, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        var dl = ImGui.GetWindowDrawList();
        if (srv != IntPtr.Zero)
        {
            dl.AddImage(imgui.IdOf(SrvOf(srv)), p0, p0 + viewSize);
            CharacterImageShown = true;
        }
        else dl.AddRectFilled(p0, p0 + viewSize, ImGui.GetColorU32(new Vector4(0.12f, 0.13f, 0.15f, 1)));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            var d = ImGui.GetIO().MouseDelta;
            v.Yaw -= d.X * 0.008f; v.Pitch = Math.Clamp(v.Pitch - d.Y * 0.006f, -1.4f, 1.4f);
        }
        if (ImGui.IsItemHovered() && ImGui.GetIO().MouseWheel != 0) v.Distance *= MathF.Pow(0.88f, ImGui.GetIO().MouseWheel);
        var tp = p0 + new Vector2(12, 10);
        if (v.Shown == null) dl.AddText(tp, 0xFFC8C8C8, "Pick a ped or an animal in the list.");
        else
        {
            dl.AddText(tp, 0xFFFFFFFF, v.Shown + (v.Outfit > 0 ? $"   outfit {v.Outfit}" : ""));
            dl.AddText(tp + new Vector2(0, 18), 0xFFB0B0B0, v.IsLoading ? "reading..." : v.Error ?? $"{v.Size.Z:0.00} m tall  ·  {v.TriangleCount:N0} triangles");
            if (v.PlayingClip != null) dl.AddText(tp + new Vector2(0, 36), 0xFF80D0FF, $"{v.PlayingFile} / {v.PlayingClip}   {v.ClipTime:0.00} / {v.ClipDuration:0.00} s");
        }
        dl.AddText(p0 + new Vector2(12, viewSize.Y - 22), 0xFF909090, "drag: turn around  ·  wheel: closer / further");
        // under the view: outfits and view options
        if (v.Shown != null)
        {
            if (ImGui.Button(MoloMax.L.TL("Other outfit"))) v.Show(v.Shown, v.Outfit + 1);
            Theme.Tip("Another mix of the ped's clothes and heads (peds with several).");
            ImGui.SameLine(); if (ImGui.Button(MoloMax.L.TL("First outfit"))) v.Show(v.Shown, 0);
            ImGui.SameLine(); if (ImGui.Button(MoloMax.L.TL("Front view"))) v.ResetView();
            ImGui.SameLine(); bool rot = v.AutoRotate; if (ImGui.Checkbox(MoloMax.L.TL("Turn"), ref rot)) v.AutoRotate = rot;
            ImGui.SameLine(); int bg = v.Background; ImGui.SetNextItemWidth(130);
            if (ImGui.Combo(MoloMax.L.TL("Background"), ref bg, new[] { "Dark", "Grey", "Light", "Black", "Green (keying)" }, 5)) v.Background = bg;
            ImGui.SameLine(); if (ImGui.Button(MoloMax.L.TL("Copy name"))) ImGui.SetClipboardText(v.Shown);
        }
        ImGui.EndGroup();
        ImGui.SameLine();
        // ---- right: the animations
        ImGui.BeginChild("##anims", new Vector2(0, 0), ImGuiChildFlags.Borders);
        Ui.Label("Animation", Theme.TextDim);
        if (v.PlayingClip != null)
        {
            if (ImGui.Button(MoloMax.L.TL("Base pose (stop)"), new Vector2(-1, 0))) { v.Stop(); CharacterClip = null; }
            if (ImGui.Button(MoloMax.L.TL("Copy for a script"), new Vector2(-1, 0))) ImGui.SetClipboardText($"TaskPlayAnim(ped, \"{v.PlayingFile}\", \"{v.PlayingClip}\", 8.0, -8.0, -1, 1, 0, false, false, false)");
            Theme.Tip("Copies the FiveM / GTA native call that plays this animation on a ped (dictionary + clip names).");
        }
        ImGui.SetNextItemWidth(-1); ImGui.InputTextWithHint(MoloMax.L.TL("##animsearch"), "Search a dictionary (e.g. amb@world_human_smoking)...", ref animSearch, 96);
        var files = v.AnimationFiles();
        if (files == null) Ui.TextDisabled("listing the game's animations...");
        else
        {
            var frows = animSearch.Length < 2 ? files.Take(0).ToList() : files.Where(f => f.Contains(animSearch, StringComparison.OrdinalIgnoreCase)).Take(300).ToList();
            if (animSearch.Length < 2) Ui.TextDisabled($"{files.Count:N0} dictionaries: type 2 letters or more.");
            ImGui.BeginChild("##animfiles", new Vector2(-1, 220), ImGuiChildFlags.Borders);
            foreach (var f in frows) if (ImGui.Selectable(f, charAnimFile == f)) charAnimFile = f;
            ImGui.EndChild();
            if (charAnimFile != null)
            {
                Ui.Label(charAnimFile, Theme.TextDim);
                var clips = v.Clips(charAnimFile);
                if (clips == null) Ui.TextDisabled("reading its clips...");
                else
                {
                    if (clips.Count == 0) Ui.TextDisabled("no clip in it.");
                    ImGui.BeginChild("##clips");
                    foreach (var c in clips)
                        if (ImGui.Selectable(c, v.PlayingFile == charAnimFile && v.PlayingClip == c)) { v.Play(charAnimFile, c); CharacterClip = c; }
                    ImGui.EndChild();
                }
            }
        }
        ImGui.EndChild();
        ImGui.End();
    }

    readonly Dictionary<IntPtr, SharpDX.Direct3D11.ShaderResourceView> charSrvs = new();
    /// <summary>The engine's image view as a SharpDX view (no reference taken: the engine owns it).</summary>
    SharpDX.Direct3D11.ShaderResourceView SrvOf(IntPtr p)
    {
        if (!charSrvs.TryGetValue(p, out var s)) charSrvs[p] = s = new SharpDX.Direct3D11.ShaderResourceView(p);
        return s;
    }

    // ---- self test hooks
    internal bool CharacterShow(string name) { if (mapEngine is not { HasMap: true }) return false; charViewer ??= mapEngine.CreateCharacterViewer(); charViewer.Show(name); CharacterShown = name; return true; }
    internal IReadOnlyList<string> CharacterNames() => charViewer?.PedNames();
    internal IReadOnlyList<string> CharacterAnimFiles() => charViewer?.AnimationFiles();
    internal IReadOnlyList<string> CharacterClips(string file) => charViewer?.Clips(file);
    internal bool CharacterPlay(string file, string clip) { charAnimFile = file; animSearch = file; var ok = charViewer?.Play(file, clip) ?? false; if (ok) CharacterClip = clip; return ok; }
    internal bool CharacterLoading => charViewer?.IsLoading ?? true;
    internal string CharacterError => charViewer?.Error;
#else
    void DrawCharacters() { if (charOpen) { ImGui.Begin("Characters###characters", ref charOpen); Ui.TextDisabled("Not in this build."); ImGui.End(); } }
    internal bool CharacterShow(string name) => false;
    internal IReadOnlyList<string> CharacterNames() => null;
    internal IReadOnlyList<string> CharacterAnimFiles() => null;
    internal IReadOnlyList<string> CharacterClips(string file) => null;
    internal bool CharacterPlay(string file, string clip) => false;
    internal bool CharacterLoading => true;
    internal string CharacterError => null;
#endif
}
