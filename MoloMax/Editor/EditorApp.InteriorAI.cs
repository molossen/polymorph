using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta;
using MoloMax.Core.Gta.Game;
using MoloMax.Core.Gta.Library;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.Core.Tools;
using MoloMax.Core.Tools.Interior;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// Interior AI: a sentence in, a furnished MLO out. The prompt becomes a brief (rooms, style), the brief a floor plan built
/// with the Room Builder (closed rooms, gaps, passages, finishing), the rooms get materials of the game picked by the style,
/// props of the game placed the way Rockstar places them in that kind of room (learnt from the person's own GTA V), doors in
/// the openings and lights. Everything stays editable; the game props export as entities of the game's own models.
/// </summary>
public sealed partial class EditorApp
{
    const string InteriorFolder = "Interior AI";
    bool interiorAiOpen;
    string iaPrompt = "luxury apartment, dark green walls, marble floors, living room with a pool table, three bedrooms, walk-in closet, warm gold lighting";
    int iaSeed = 1;
    /// <summary>How kept the place is: 0 from the prompt, 1 very classy, 2 clean, 3 slightly dirty, 4 dirty.</summary>
    int iaCondition;
    /// <summary>Trim asked for (0 = auto / from the prompt): doorway heads, how many arches, skirting, casings.</summary>
    int iaHead, iaArchAmount, iaSkirting, iaFrame;
    bool iaSkirtingOn = true, iaFramesOn = true;
    /// <summary>Colours of the skirting and the casings: chosen here (custom on), else from the prompt, else off-white.</summary>
    bool iaSkirtingCustom, iaFrameCustom;
    int iaTrimTexture;
    public int InteriorAiTrimTexture { get => iaTrimTexture; set => iaTrimTexture = Math.Clamp(value, 0, InteriorTrim.TextureNames.Length - 1); }
    Vector3 iaSkirtingColour = InteriorTrim.DefaultColour, iaFrameColour = InteriorTrim.DefaultColour;
    public Vector3? InteriorAiSkirtingColour { get => iaSkirtingCustom ? iaSkirtingColour : null; set { iaSkirtingCustom = value != null; if (value is { } v) iaSkirtingColour = v; } }
    public Vector3? InteriorAiFrameColour { get => iaFrameCustom ? iaFrameColour : null; set { iaFrameCustom = value != null; if (value is { } v) iaFrameColour = v; } }
    public int InteriorAiHead { get => iaHead; set => iaHead = Math.Clamp(value, 0, InteriorTrim.HeadNames.Length - 1); }
    public int InteriorAiArchAmount { get => iaArchAmount; set => iaArchAmount = Math.Clamp(value, 0, InteriorTrim.AmountNames.Length - 1); }
    public int InteriorAiSkirting { get => iaSkirting; set => iaSkirting = Math.Clamp(value, 0, InteriorTrim.SkirtingNames.Length - 1); }
    public int InteriorAiFrame { get => iaFrame; set => iaFrame = Math.Clamp(value, 0, InteriorTrim.FrameNames.Length - 1); }
    InteriorCondition iaCond = InteriorCondition.Clean;
    public int InteriorAiCondition { get => iaCondition; set => iaCondition = Math.Clamp(value, 0, InteriorCondition.Names.Length - 1); }
    bool iaProps = true, iaDoors = true, iaLights = true;
    string iaStatus = "";
    InteriorBrief iaBrief;
    InteriorLayoutResult iaLayout;
    PropCatalogue iaCatalogue;
    System.Threading.Tasks.Task iaLearnTask;
    System.Threading.Tasks.Task<Dictionary<string, ArchLoad>> iaLoadTask;
    List<PropPlacement> iaPending;
    Vector3 iaOrigin;
    float iaHeading;
    /// <summary>A point of the plan in the scene: the plan's origin, turned with the building.</summary>
    Vector3 IaW(Vector3 local) => iaOrigin + Vector3.Transform(local, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, iaHeading));
    readonly Dictionary<string, Vector3?> iaMeanColour = new();
    readonly Dictionary<string, string> iaRoomMaterials = new();

    public bool InteriorAiShowFronts { get => iaShowFronts; set => iaShowFronts = value; }
    public bool InteriorAiBusy => iaLearnTask is { IsCompleted: false } || iaLoadTask != null || iaPending != null;
    public string InteriorAiStatus => iaStatus;
    public string InteriorAiReport { get; private set; } = "";

    static string CataloguePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Polymorph", "interior_props.json");

    public void OpenInteriorAi() { interiorAiOpen = true; EnsureLibrary(); }

    bool iaShowFronts;

    /// <summary>Diagnostics in the views: each Interior AI prop's box and an arrow on its front (green validated, yellow estimated, red unknown).</summary>
    void DrawInteriorAiDiagnostics()
    {
        if (!iaShowFronts || iaProfiles == null) return;
        var dl = ImGui.GetBackgroundDrawList();
        for (int vi = 0; vi < Viewports.Length; vi++)
        {
            if (Maximized && vi != ActiveViewport) continue;
            var vp = Viewports[vi];
            var vpm = vp.Camera.ViewProj(vp.Aspect);
            Vector2? P(Vector3 w)
            {
                var c = Vector4.Transform(new Vector4(w, 1), vpm);
                if (c.W <= 1e-4f) return null;
                return new Vector2(vp.X + (c.X / c.W * 0.5f + 0.5f) * vp.W, vp.Y + (0.5f - c.Y / c.W * 0.5f) * vp.H);
            }
            foreach (var o in Scene.Objects)
            {
                if (o.Hidden || o.Gta.GameArchetype == null || o.Folder != InteriorFolder) continue;
                var prof = iaProfiles.Get(o.Gta.GameArchetype);
                var box = game?.ArchetypeBox(MapDocument.Hash(o.Gta.GameArchetype));
                if (box is not { } b) continue;
                uint col = prof?.Validation == "validated" ? 0xFF40E040 : prof?.FrontAxis != null && prof.FrontConfidence >= 0.45f ? 0xFF30D0F0 : 0xFF4040F0;
                var corners = new Vector3[8];
                for (int i = 0; i < 8; i++) corners[i] = o.Position + Vector3.Transform(new Vector3((i & 1) == 0 ? b.Min.X : b.Max.X, (i & 2) == 0 ? b.Min.Y : b.Max.Y, (i & 4) == 0 ? b.Min.Z : b.Max.Z), o.Rotation);
                int[,] edges = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
                for (int e = 0; e < 12; e++) if (P(corners[edges[e, 0]]) is { } a && P(corners[edges[e, 1]]) is { } c2) dl.AddLine(a, c2, col & 0x90FFFFFF, 1f);
                if (prof?.FrontAxis == null) continue;
                var centre = o.Position + Vector3.Transform((b.Min + b.Max) / 2, o.Rotation);
                var dir = Vector3.Transform(new Vector3(PropProfile.AxisVector(prof.FrontAxis), 0), o.Rotation);
                var tip = centre + dir * (MathF.Max(b.Max.X - b.Min.X, b.Max.Y - b.Min.Y) / 2 + 0.4f);
                if (P(centre) is { } s0 && P(tip) is { } s1) { dl.AddLine(s0, s1, col, 2.5f); dl.AddCircleFilled(s1, 4, col); }
            }
        }
    }

    void DrawInteriorAiWindow()
    {
        PumpInteriorAi();
        DrawInteriorAiDiagnostics();
        DrawBuildingOverlay();
        if (!interiorAiOpen) return;
        ImGui.SetNextWindowSize(new Vector2(560, 470), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(new Vector2(explorerW + 80, menuH + toolbarH + 40), ImGuiCond.FirstUseEver);
        if (!ImGui.Begin("Interior AI (prompt → furnished MLO)###interiorai", ref interiorAiOpen, ImGuiWindowFlags.NoSavedSettings)) { ImGui.End(); return; }
        Ui.TextWrapped("Describe the place: kind, rooms, walls, floors, light. English or French.");
        ImGui.InputTextMultiline(MoloMax.L.TL("##prompt"), ref iaPrompt, 2000, new Vector2(-1, 80));
        DrawUnderstoodBrief();
        if (ImGui.BeginCombo(MoloMax.L.TL("Examples"), "pick one")) {
            foreach (var p in ExamplePrompts) if (ImGui.Selectable(p)) iaPrompt = p;
            ImGui.EndCombo();
        }
        ImGui.SetNextItemWidth(120); ImGui.InputInt(MoloMax.L.TL("Variation"), ref iaSeed); ImGui.SameLine();
        if (ImGui.SmallButton(MoloMax.L.TL("New"))) iaSeed = Environment.TickCount & 0xFFFF;
        Theme.Tip("Another number gives another layout, other props and other materials for the same prompt.");
        ImGui.SetNextItemWidth(200); ImGui.Combo(MoloMax.L.TL("Condition"), ref iaCondition, InteriorCondition.Names, InteriorCondition.Names.Length);
        Theme.Tip("How kept the place is: very classy, clean, slightly dirty or dirty. It sets the dirt along the floor and under the ceiling, the worn corners, the soft dark corners (ambient occlusion), the shadows under the furniture, worn or clean materials, junk and the light. 'From the prompt' reads it from the words (\"dirty\", \"lived-in\", \"spotless\"...).");
        ImGui.SetNextItemWidth(200); ImGui.Combo(MoloMax.L.TL("Doorways"), ref iaHead, InteriorTrim.HeadNames, InteriorTrim.HeadNames.Length);
        Theme.Tip("Shape of the doorways between the shared rooms: straight with doors, round, flat or pointed arches. Auto picks from the place (many arches in a mansion, a few flat ones in an office) or from the prompt (\"arched doorways\", \"arcs surbaissés\", \"no arches\"...). Bedrooms and bathrooms keep their door unless 'Every doorway' is chosen.");
        if (iaHead != 1) { ImGui.SetNextItemWidth(200); ImGui.Combo(MoloMax.L.TL("Arches"), ref iaArchAmount, InteriorTrim.AmountNames, InteriorTrim.AmountNames.Length); Theme.Tip("How many doorways become arches."); }
        ImGui.SetNextItemWidth(200); ImGui.Combo(MoloMax.L.TL("Skirting"), ref iaSkirting, InteriorTrim.SkirtingNames, InteriorTrim.SkirtingNames.Length);
        Theme.Tip("Skirting boards: one profile for the whole place, a different one in each room, or none. Auto picks from the place or the prompt (\"tall skirting\", \"plinthes fines\"...).");
        TrimColour("Skirting colour", ref iaSkirtingCustom, ref iaSkirtingColour);
        ImGui.SetNextItemWidth(200); ImGui.Combo(MoloMax.L.TL("Door frames"), ref iaFrame, InteriorTrim.FrameNames, InteriorTrim.FrameNames.Length);
        Theme.Tip("Casing round the doors, arches and windows: one profile, a different one at each opening, or none. Auto picks from the place or the prompt (\"moulded door frames\", \"encadrements fins\"...).");
        TrimColour("Frame colour", ref iaFrameCustom, ref iaFrameColour);
        ImGui.SetNextItemWidth(200); ImGui.Combo(MoloMax.L.TL("Trim texture"), ref iaTrimTexture, InteriorTrim.TextureNames, InteriorTrim.TextureNames.Length);
        Theme.Tip("Texture of the skirting and frames: the game's own skirting textures. Auto follows the condition: fresh paint in a very classy place, old paint (scuffs, grime at the floor) most of the time, peeling or derelict in a dirty one, wood when a wood colour is asked. Prompt: \"old skirting\", \"peeling paint\", \"plinthes en bois\"...");
        ImGui.Checkbox(MoloMax.L.TL("Game props"), ref iaProps); ImGui.SameLine(); ImGui.Checkbox(MoloMax.L.TL("Doors"), ref iaDoors); ImGui.SameLine(); ImGui.Checkbox(MoloMax.L.TL("Lights"), ref iaLights);
        DrawBuildingSection();
        if (iaBld?.An == null) Ui.TextDisabled(MapMode ? "Without a building the interior is built at the 3D cursor." : "Built at the scene origin (the export puts it at the GTA origin of the scene).");
        if (ImGui.Button(MoloMax.L.TL("Show 4 layouts"))) BuildVariants();
        // the plans follow the prompt: written again (or a new brief from Claude), they are drawn again
        else if (iaVariants != null && iaVariantsFor != IaBriefKey) BuildVariants();
        Theme.Tip("Four floor plans for this prompt side by side: click the one you want, it is built with its furniture.");
        if (iaVariants != null) DrawInteriorVariants();
        ImGui.Separator();
        bool busy = InteriorAiBusy;
        if (busy) ImGui.BeginDisabled();
        if (ImGui.Button(MoloMax.L.TL("Generate"), new Vector2(160, 32))) InteriorAiGenerate(iaPrompt, iaSeed);
        if (busy) ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button(MoloMax.L.TL("Clear"), new Vector2(80, 32))) Do("Clear interior", () => Scene.RemoveObjects(o => o.Folder == InteriorFolder || o.Folder == PlanFolder));
        ImGui.SameLine();
        if (ImGui.Button(MoloMax.L.TL("Relearn props"), new Vector2(120, 32)) && !busy) { iaCatalogue = null; try { File.Delete(CataloguePath); } catch { } EnsureCatalogue(); }
        Theme.Tip("Reads every interior of your GTA V again (rooms and what stands in them).");
        ImGui.Checkbox(MoloMax.L.TL("Show fronts and boxes"), ref iaShowFronts);
        Theme.Tip("Each game prop's box and an arrow on its front: green = checked by you, yellow = estimated (game placements or shape), red = not known.");
        if (Current is { } cur && cur.Gta.GameArchetype != null)
        {
            Ui.Text($"Selected prop: {cur.Gta.GameArchetype}");
            Ui.TextDisabled("Its real front faces (in the view's top directions):");
            foreach (var (label, d) in new[] { ("+X", Vector2.UnitX), ("-X", -Vector2.UnitX), ("+Y", Vector2.UnitY), ("-Y", -Vector2.UnitY) })
            {
                if (ImGui.SmallButton(MoloMax.L.TL("Front ") + label)) SetStatus(InteriorAiSetFront(cur, d));
                ImGui.SameLine();
            }
            ImGui.NewLine();
            Theme.Tip("Correct a prop that was turned the wrong way: the correction is saved and every next interior uses it.");
        }
        if (iaCatalogue != null) Ui.TextDisabled($"Props learnt from {iaCatalogue.Interiors} game interiors, {iaCatalogue.RoomsRead} rooms ({iaCatalogue.ByType.Sum(k => k.Value.Count)} props, {iaCatalogue.Doors.Count} doors).");
        if (!string.IsNullOrEmpty(iaStatus)) Ui.TextWrapped(iaStatus);
        if (iaBrief != null && ImGui.CollapsingHeader(MoloMax.L.TL("Brief")))
        {
            Ui.TextWrapped($"{iaBrief.Kind}: " + string.Join(", ", iaBrief.Rooms.Select(r => $"{r.Name} {r.EffectiveArea:0} m²")));
            Ui.TextWrapped($"Walls '{iaBrief.Style.Walls}', floor '{iaBrief.Style.Floor}', light {iaBrief.Style.LightKelvin:0} K {iaBrief.Style.LightColour}, ceiling {iaBrief.Style.CeilingHeight:0.0} m");
            foreach (var kv in iaRoomMaterials) Ui.TextDisabled($"{kv.Key}: {kv.Value}");
        }
        ImGui.End();
    }

    List<(int Seed, InteriorLayoutResult Layout)> iaVariants;
    string iaVariantsFor;

    void BuildVariants()
    {
        var b = IaBriefFor(iaPrompt);
        iaVariants = Enumerable.Range(0, 4).Select(i => (iaSeed + i, InteriorLayout.Build(b, null, iaSeed + i))).ToList();
        iaVariantsFor = IaBriefKey;
    }

    // ---- the brief: what the prompt is read as, or the brief Claude wrote (through MCP / pasted), which then wins
    /// <summary>A brief written by Claude (JSON: Kind, Rooms [{Name, Type, Area}], Style); empty = the prompt is read offline.</summary>
    string iaClaudeBrief = "";
    string iaUnderstoodFor; string iaUnderstood = "";
    string IaBriefKey => iaPrompt + "\u0001" + iaClaudeBrief;

    /// <summary>The brief used to build: Claude's when there is one (and it reads), else the prompt read by the offline parser.</summary>
    InteriorBrief IaBriefFor(string prompt)
    {
        if (!string.IsNullOrWhiteSpace(iaClaudeBrief))
        {
            try
            {
                var b = InteriorBrief.FromJson(iaClaudeBrief);
                if (b.Rooms.Count > 0) { if (string.IsNullOrWhiteSpace(b.Prompt)) b.Prompt = prompt; return b; }
            }
            catch { }
        }
        return PromptParser.Parse(prompt);
    }

    static string BriefLine(InteriorBrief b) => $"{b.Kind}: " + string.Join(", ", b.Rooms.Select(r => $"{r.Name} {r.EffectiveArea:0} m²"));

    /// <summary>Under the prompt, live: what will be built (so a garage that reads as a flat shows before Generate).</summary>
    void DrawUnderstoodBrief()
    {
        if (iaUnderstoodFor != IaBriefKey)
        {
            iaUnderstoodFor = IaBriefKey;
            try { iaUnderstood = BriefLine(IaBriefFor(iaPrompt)); } catch (Exception e) { iaUnderstood = "?" + e.Message; }
        }
        bool claude = !string.IsNullOrWhiteSpace(iaClaudeBrief);
        Ui.TextColored(claude ? Theme.Gold : Theme.TextDim, (claude ? "Claude's brief: " : "Understood: ") + iaUnderstood);
        if (claude)
        {
            ImGui.SameLine(); if (ImGui.SmallButton(MoloMax.L.TL("Forget Claude's brief"))) iaClaudeBrief = "";
            Theme.Tip("Go back to reading the prompt here, without Claude.");
        }
        if (ImGui.SmallButton(MoloMax.L.TL("Ask Claude"))) { ImGui.SetClipboardText(ClaudeBriefRequest(iaPrompt)); SetStatus("Request copied: paste it to Claude (connected through MCP), it sends the brief here"); }
        Theme.Tip("Copies a request for Claude with your prompt. Paste it in your chat with Claude: through the Polymorph MCP it writes the rooms (kind, sizes, style) straight into this window, then Generate builds exactly that.");
        ImGui.SameLine();
        if (ImGui.SmallButton(MoloMax.L.TL("Paste brief")))
        {
            var clip = ImGui.GetClipboardText() ?? "";
            int a = clip.IndexOf('{'), z = clip.LastIndexOf('}');
            string err = a >= 0 && z > a ? InteriorAiSetBrief(clip[a..(z + 1)]) : "no JSON brief in the clipboard";
            SetStatus(err);
        }
        Theme.Tip("Use a brief Claude wrote in the chat (JSON copied to the clipboard).");
    }

    static string ClaudeBriefRequest(string prompt) =>
        "Polymorph Interior AI: write the brief for this interior and send it with the Polymorph MCP (script_run_cs: " +
        "return app.InteriorAiSetBrief(json); then app.InteriorAiGenerateBrief(seed) if I want it built).\n" +
        "What I want: " + prompt + "\n" +
        "Brief JSON: {\"Kind\": \"garage|house|apartment|shop|office|nightclub|restaurant|gym|...\", \"Rooms\": [{\"Name\": \"workshop\", \"Type\": one of " +
        string.Join("/", RoomTypes.All) + ", \"Area\": m²}], \"Style\": {\"Walls\": \"\", \"Floor\": \"\", \"Ceiling\": \"\", \"LightKelvin\": 4000, \"Dirt\": 0.3, \"Luxury\": 0.3, \"CeilingHeight\": 4, \"Windows\": 0}}. " +
        "The first room is the main one (it gets the entrance). Only the rooms I asked for, sized to fit the building.";

    /// <summary>Claude (MCP) or a paste sets the brief: rooms, sizes, style. Returns what will be built, or why it was refused.</summary>
    public string InteriorAiSetBrief(string json)
    {
        try
        {
            var b = InteriorBrief.FromJson(json);
            if (b.Rooms.Count == 0) return "The brief has no rooms.";
            iaClaudeBrief = json;
            interiorAiOpen = true;
            return "Claude's brief: " + BriefLine(b);
        }
        catch (Exception e) { return "Brief not read: " + e.Message; }
    }

    /// <summary>The brief that will be built now (Claude's or the prompt read here), as JSON: for Claude to check and correct.</summary>
    public string InteriorAiBriefJson => IaBriefFor(iaPrompt).ToJson();
    public string InteriorAiPrompt { get => iaPrompt; set { iaPrompt = value ?? ""; } }
    public void InteriorAiForgetBrief() => iaClaudeBrief = "";
    /// <summary>Builds the current brief (Claude's if set) with a variation seed.</summary>
    public string InteriorAiGenerateBrief(int seed = 1) { iaSeed = seed; return InteriorAiGenerate(string.IsNullOrWhiteSpace(iaPrompt) ? "interior" : iaPrompt, seed); }

    /// <summary>Four plans drawn small (rooms coloured by kind, doors and windows): a click builds that one.</summary>
    void DrawInteriorVariants(bool previewOnly = false)
    {
        int columns = previewOnly ? 2 : 4;
        float cw = (ImGui.GetContentRegionAvail().X - 6 * (columns - 1)) / columns, ch = cw * 0.75f;
        int pick = -1;
        for (int i = 0; i < iaVariants.Count; i++)
        {
            var (seed, lay) = iaVariants[i];
            if (i % columns > 0) ImGui.SameLine();
            var p0 = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("##var" + i, new Vector2(cw, ch))) pick = i;
            bool hov = ImGui.IsItemHovered();
            var dl = ImGui.GetWindowDrawList();
            dl.AddRectFilled(p0, p0 + new Vector2(cw, ch), ImGui.GetColorU32(new Vector4(0.1f, 0.1f, 0.12f, 1)), 4);
            if (hov || previewOnly && mloPlan == i) dl.AddRect(p0, p0 + new Vector2(cw, ch), ImGui.GetColorU32(new Vector4(1, 0.8f, 0.3f, 1)), 4, ImDrawFlags.None, 2);
            float k = MathF.Min((cw - 12) / MathF.Max(1, lay.Width), (ch - 22) / MathF.Max(1, lay.Depth));
            var o = p0 + new Vector2(6, 16);
            Vector2 S(Vector2 v) => o + new Vector2(v.X * k, (lay.Depth - v.Y) * k);
            foreach (var r in lay.Rooms)
            {
                var c = RoomColour(r.Type);
                var a = S(new Vector2(r.Min.X, r.Max.Y)); var b = S(new Vector2(r.Max.X, r.Min.Y));
                dl.AddRectFilled(a + new Vector2(1), b - new Vector2(1), ImGui.GetColorU32(new Vector4(c, 0.85f)));
                string label = r.Plan.Name.Length > 9 ? r.Plan.Name[..9] : r.Plan.Name;
                if (previewOnly ? b.X - a.X > ImGui.CalcTextSize(label).X + 6 && b.Y - a.Y > 17 : b.X - a.X > 28)
                    dl.AddText(a + new Vector2(3, 2), 0xFFFFFFFF, label);
                foreach (var w in r.Windows) dl.AddCircleFilled(S(w.At), 2.5f, 0xFFFFD27F);
            }
            foreach (var op in lay.Plan.Openings.Where(x => !x.Window)) dl.AddCircleFilled(S(new Vector2(op.X, op.Y)), 3, 0xFF30A0FF);
            dl.AddText(p0 + new Vector2(6, 1), 0xFFDDDDDD, previewOnly ? $"{(char)(65+i)}   {lay.Width:0} x {lay.Depth:0} m" : $"#{seed}  {lay.Width:0}x{lay.Depth:0} m");
        }
        if (previewOnly) { if (pick >= 0) mloPlan = pick; return; }
        if (pick >= 0 && !InteriorAiBusy) { iaSeed = iaVariants[pick].Seed; iaVariants = null; InteriorAiGenerate(iaPrompt, iaSeed); }
    }

    static Vector3 RoomColour(string type) => type switch
    {
        RoomTypes.Living or RoomTypes.Lounge => new(0.35f, 0.55f, 0.35f), RoomTypes.Bedroom => new(0.35f, 0.4f, 0.65f), RoomTypes.Bathroom or RoomTypes.Toilet => new(0.3f, 0.6f, 0.65f),
        RoomTypes.Kitchen or RoomTypes.Dining => new(0.7f, 0.5f, 0.25f), RoomTypes.Hall => new(0.3f, 0.3f, 0.3f), RoomTypes.Club or RoomTypes.Bar or RoomTypes.Vip => new(0.6f, 0.3f, 0.6f),
        RoomTypes.Office or RoomTypes.Reception => new(0.5f, 0.5f, 0.3f), _ => new(0.45f, 0.42f, 0.4f),
    };

    static readonly string[] ExamplePrompts = MoloMax.Core.Tools.Interior.InteriorExamples.Prompts;

    void EnsureCatalogue()
    {
        if (iaCatalogue != null || iaLearnTask is { IsCompleted: false }) return;
        try { if (File.Exists(CataloguePath)) { iaCatalogue = PropCatalogue.FromJson(File.ReadAllText(CataloguePath)); if (iaCatalogue.RoomsRead > 0 && iaCatalogue.Version == PropCatalogue.CurrentVersion) { iaBook = null; iaProfiles = null; return; } iaCatalogue = null; } } catch { iaCatalogue = null; }
        if (game == null)
        {
            if (gameTask == null || gameTask.IsCompleted) { if (GameFiles.LooksLikeGta(Settings.GtaFolder, out _)) StartGameLoad(Settings.GtaFolder); else { iaStatus = "Set the GTA V folder (Game files browser) so the props can be learnt from the game."; return; } }
            iaStatus = "Opening the GTA V files…";
            return;
        }
        var g = game;
        iaStatus = "Learning the props of the game's interiors (once, about a minute)…";
        iaLearnTask = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var cat = PropCatalogue.Learn(g.InteriorRoomSamples((s, f) => iaStatus = $"Learning interiors… {f * 100:0}%"));
                Directory.CreateDirectory(Path.GetDirectoryName(CataloguePath));
                File.WriteAllText(CataloguePath, cat.ToJson());
                iaCatalogue = cat;
                iaStatus = $"Learnt {cat.ByType.Sum(k => k.Value.Count)} props in {cat.RoomsRead} rooms of {cat.Interiors} interiors.";
            }
            catch (Exception e) { iaStatus = "Learning failed: " + e.Message; }
        });
    }

    /// <summary>Generates an interior from a prompt (rooms, materials, lights now; game props once they are read).</summary>
    /// <summary>A colour for the trim: off = from the prompt ("black skirting", "plinthes en chêne") or off-white.</summary>
    static void TrimColour(string label, ref bool custom, ref Vector3 colour)
    {
        ImGui.PushID(label);
        ImGui.Checkbox(MoloMax.L.TL("##own"), ref custom); Theme.Tip("Off: the colour said in the prompt (\"black skirting\", \"plinthes en chêne\", \"walnut door frames\"...), else off-white.");
        ImGui.SameLine();
        if (custom) ImGui.ColorEdit3(label, ref colour, ImGuiColorEditFlags.NoInputs);
        else { ImGui.AlignTextToFramePadding(); Ui.TextDisabled(label + ": from the prompt"); }
        ImGui.PopID();
    }

    public string InteriorAiGenerate(string prompt, int seed = 1)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return iaStatus = "Write what the place is first.";
        EnsureLibrary();
        var brief = IaBriefFor(prompt);
        // how kept the place is: dirt, worn corners, dark corners, shadows under the furniture, materials, junk, light
        iaCond = InteriorCondition.Resolve(iaCondition, brief.Style);
        iaCond.ApplyTo(brief.Style);
        iaBrief = brief;
        var rng = new Random(seed);
        // where: in the building read (square to its walls, from its entrance), else at the 3D cursor (MAP) / the origin
        var origin = MapMode ? Cursor3D : Vector3.Zero; float headingDeg = 0;
        Vector2? footprint = null; Vector2 bsize = default; int side = 0; float along = -1;
        var bld = iaBld?.An != null && iaBld.An.Size.X > 2.5f && iaBld.An.Size.Y > 2.5f ? iaBld : null;
        // a garage asked for: the cars come in through the garage door, the workshop on it
        if (bld != null && brief.Rooms.Count > 0 && brief.Rooms[0].Type == RoomTypes.Garage)
        {
            var ops = bld.An.Openings;
            bool entGarage = bld.Entrance >= 0 && bld.Entrance < ops.Count && ops[bld.Entrance].Garage;
            int gi = ops.FindIndex(o => o.Garage);
            if (!entGarage && gi >= 0) SetEntrance(gi);
        }
        if (bld != null)
        {
            var an = bld.An;
            bsize = an.Size;
            Vector3 PL(Vector3 w) { var l = an.ToLocal(w); return new Vector3(l.X - an.RectMin.X, l.Y - an.RectMin.Y, l.Z); }
            // the street door: on the side of the rooms nearest the entrance, where it is along that side
            if (bld.Entrance >= 0 && bld.Entrance < an.Openings.Count)
            {
                var c = PL(an.Openings[bld.Entrance].At);
                var d = new[] { MathF.Abs(c.X), MathF.Abs(bsize.X - c.X), MathF.Abs(c.Y), MathF.Abs(bsize.Y - c.Y) };
                side = Array.IndexOf(d, d.Min());
                along = side < 2 ? c.Y : c.X;
            }
            else side = bsize.X >= bsize.Y ? 2 : 0;
            footprint = side < 2 ? bsize : new Vector2(bsize.Y, bsize.X);
            origin = MapMode ? an.Corner : Vector3.Zero;
            headingDeg = MapMode ? an.Angle * 180 / MathF.PI : 0;
            if (!MapMode) ApplyBuildingFrame();
            // the game's occluders over the rooms go at export
            Scene.Gta ??= new GtaProjectSettings();
            float topZ = (iaUseFloors && an.Levels.Count > 1 ? an.Levels[1] : 0) + brief.Style.CeilingHeight;
            var ocMin = an.HasAnnex ? Vector2.Min(an.RectMin, an.AnnexMin) : an.RectMin; var ocMax = an.HasAnnex ? Vector2.Max(an.RectMax, an.AnnexMax) : an.RectMax;
            Scene.Gta.OccluderCut = iaCutOccluders ? OccluderCut.Make(ocMin, ocMax, an.Angle, an.GroundZ - 1f, an.GroundZ + topZ + 1.5f) : null;
            // the street comes in through the building's own door (its model and collision opened there at export)
            var entOp = bld.Entrance >= 0 && bld.Entrance < an.Openings.Count ? an.Openings[bld.Entrance] : null;
            if (iaOpenEntrance && entOp != null && entOp.Source != "gap in the wall")
            {
                Scene.Gta.EntranceCut = new DoorBox(entOp.At, entOp.Inward, MathF.Min(entOp.Width, 8f), MathF.Min(entOp.Top, 3.5f)).ToArray();
                Scene.Gta.EntranceModel = bld.Name; var m = bld.World;
                Scene.Gta.EntranceModelWorld = new[] { m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44 };
            }
            else { Scene.Gta.EntranceCut = null; Scene.Gta.EntranceModel = null; Scene.Gta.EntranceModelWorld = null; }
        }
        // inside a GTA building its own facade has the windows: none cut in our walls but those of the facade
        if (footprint != null) brief.Style.Windows = 0;
        // a building with floors above: the bedrooms and bathrooms go up a stair from the corridor
        var an0 = bld?.An;
        InteriorBrief down = brief, up = null;
        if (an0 != null && iaUseFloors && an0.Levels.Count > 1) { (down, up) = SplitFloors(brief); if (up == null) down = brief; }
        // the plan (entrance wall at x = 0) → the building's frame: how much of a plan rectangle a floor stands over
        // (mirrored across the plan's depth when the corridor is better on the other long wall)
        bool mirrorY = false;
        Vector2 Tp(Vector2 p, bool mir) { if (mir) p = new Vector2(p.X, (footprint?.Y ?? 0) - p.Y); return side switch { 1 => new(bsize.X - p.X, p.Y), 2 => new(p.Y, p.X), 3 => new(p.Y, bsize.Y - p.X), _ => p }; }
        float PlanCover(int level, Vector2 a, Vector2 b, bool mir)
        {
            var p0 = Tp(a, mir) + an0.RectMin; var p1 = Tp(b, mir) + an0.RectMin;
            return an0.CoverOf(level, Vector2.Min(p0, p1), Vector2.Max(p0, p1));
        }
        // a home in a building: its kitchen one of the game's own, in a room across the whole depth at the far end, as long
        // as the kitchen that suits the place needs
        RoomRequest endKitchen = null; float endL = 0;
        if (an0 != null && footprint is { } kfp && game != null && (brief.Style.Look ?? "") is "house" or "mansion" or "apartment" or "penthouse" or "")
        {
            iaKitchens ??= KitchenSets(game);
            var kreq = down.Rooms.Skip(1).FirstOrDefault(r => r.Type == RoomTypes.Kitchen);
            float lux = brief.Style.Luxury, dirt = iaCond?.Dirt ?? 0;
            int want = dirt > 0.6f ? 0 : lux >= 0.6f ? 2 : 1;
            float best = 0;
            foreach (var k in iaKitchens.Where(k => dirt > 0.6f || k.Tier > 0).OrderBy(k => Math.Abs(k.Tier - want)))
            {
                // along a side wall (the room as long as the kitchen is wide) or along the end wall (as long as it is deep)
                float bySide = kfp.Y >= k.Depth + 0.9f ? k.Width + 0.4f : float.MaxValue, byEnd = kfp.Y >= k.Width + 0.4f ? k.Depth + 1.0f : float.MaxValue;
                float need = MathF.Max(3.2f, MathF.Min(bySide, byEnd));
                if (need > kfp.X * 0.5f) continue;
                // a metre more when the house has it: room to slide the kitchen clear of a back door
                best = MathF.Min(need + 1.0f, kfp.X * 0.5f); break;
            }
            if (kreq != null && best > 0) { endKitchen = kreq; endL = best; down.Rooms.Remove(kreq); }
        }
        // the wings beside the rooms (an L-shaped house): one room each on the floors that stand over them
        var annexReqs = new Dictionary<int, RoomRequest>();
        RoomRequest TakeAnnexRoom(InteriorBrief from, bool upstairs)
        {
            var asz = an0.AnnexMax - an0.AnnexMin; float aa = asz.X * asz.Y;
            var r = from.Rooms.Skip(1).Where(r => MathF.Min(asz.X, asz.Y) >= InteriorLayout.MinWidthFor(r.Type) - 0.05f && !(r.Type == RoomTypes.Kitchen && MathF.Min(asz.X, asz.Y) < 4.7f)).OrderBy(r => MathF.Abs(r.EffectiveArea - aa)).FirstOrDefault();
            if (r != null) { from.Rooms.Remove(r); return r; }
            bool small = MathF.Min(asz.X, asz.Y) < 2.7f;
            return upstairs ? new RoomRequest { Name = small ? "closet" : "bedroom", Type = small ? RoomTypes.Closet : RoomTypes.Bedroom }
                            : new RoomRequest { Name = small || from.Rooms.Any(x => x.Type == RoomTypes.Dining) ? "storage" : "dining", Type = small || from.Rooms.Any(x => x.Type == RoomTypes.Dining) ? RoomTypes.Storage : RoomTypes.Dining };
        }
        InteriorLayoutResult lay = null;
        if (up != null)
        {
            float storey = an0.Levels[1];
            brief.Style.CeilingHeight = MathF.Min(brief.Style.CeilingHeight, storey - 0.35f);
            float h = MathF.Max(2.4f, brief.Style.CeilingHeight);
            if (an0.HasAnnex) annexReqs[0] = TakeAnnexRoom(down, false);
            if (an0.HasAnnex && an0.CoverOf(1, an0.AnnexMin, an0.AnnexMax) >= 0.9f) annexReqs[1] = TakeAnnexRoom(up, true);
            // where the stair goes: the end or the start of a row, the first place the floor above stands over, with the
            // floor above reaching as far as it stands over the rooms
            string stairWhy = "";
            static InteriorBrief Copy(InteriorBrief b) => new() { Prompt = b.Prompt, Kind = b.Kind, Style = b.Style, Notes = new(b.Notes), Wanted = b.Wanted, Rooms = b.Rooms.ToList() };
            foreach (var (atStart, row, mir) in new[] { (false, 1, false), (false, 0, false), (false, 1, true), (true, 1, false), (true, 0, false), (true, 1, true) })
            {
                var d = Copy(down); var u = Copy(up);
                string tag = $"{(atStart ? "start" : "end")} row {row}{(mir ? " mirrored" : "")}";
                // the floor above: from the entrance wall as far as it stands over the rooms
                float X = 0;
                while (X + 0.2f <= footprint.Value.X + 0.01f && PlanCover(1, new Vector2(X, 0), new Vector2(X + 0.2f, footprint.Value.Y), mir) >= 0.9f) X += 0.2f;
                if (X > footprint.Value.X - 0.2f) X = footprint.Value.X;
                if (!atStart && X < footprint.Value.X - endL - 0.01f) { stairWhy += $" [{tag}: the floor above stops at {X:0.0} m]"; continue; }
                if (endKitchen != null) X = MathF.Min(X, footprint.Value.X - endL);
                var gs = new FloorSpec { Rise = storey, StairHeight = storey + h, StairAtStart = atStart, StairRow = row, MaxMainW = atStart ? X - FloorSpec.StairWidth : null, EndRoom = endKitchen, EndLength = endL };
                var g = InteriorLayout.BuildFitted(d, footprint, seed, true, gs);
                if (g.Stair == null) { stairWhy += $" [{tag}: no slot]"; continue; }
                var sr = g.Rooms.First(r => r.Type == RoomTypes.Stairs);
                float scov = PlanCover(1, sr.Min, sr.Max, mir);
                if (scov < 0.95f) { stairWhy += $" [{tag}: floor above over {scov * 100:0} % of the stair]"; continue; }
                if (X < sr.Max.X - 0.01f) { stairWhy += $" [{tag}: floor above reaches {X:0.0} m, stair to {sr.Max.X:0.0}]"; continue; }
                var upRooms = u.Rooms.ToList();
                var ul = InteriorLayout.BuildFitted(u, new Vector2(X, footprint.Value.Y), seed + 1, true,
                    new FloorSpec { FloorZ = storey, Rise = storey, Street = false, MakeStairRoom = false, StairAtStart = atStart, StairRow = g.StairRow, Single = g.Single, MainW = atStart ? g.MainW : null });
                if (MathF.Abs(ul.StairX - g.StairX) > 0.01f || !ul.Rooms.Any(r => r.Type == RoomTypes.Hall)) { stairWhy += $" [{tag}: upstairs does not meet the stair ({string.Join(" ", ul.Notes)})]"; continue; }
                // what found no room upstairs comes down again (the stair keeps its place: same main room)
                var dropped = upRooms.Where(r => !ul.Rooms.Any(x => ReferenceEquals(x.Request, r))).ToList();
                if (dropped.Count > 0)
                {
                    var d2 = Copy(d); d2.Rooms.AddRange(dropped);
                    var g2 = InteriorLayout.BuildFitted(d2, footprint, seed, true, new FloorSpec { Rise = storey, StairHeight = storey + h, StairAtStart = atStart, StairRow = row, MainW = g.MainW, Single = g.Single, EndRoom = endKitchen, EndLength = endL });
                    if (g2.Stair != null && MathF.Abs(g2.StairX - g.StairX) < 0.01f && g2.Single == g.Single && g2.StairRow == g.StairRow) { g = g2; d = d2; u.Notes.RemoveAll(n => dropped.Any(r => n.StartsWith(r.Name))); foreach (var r in dropped) u.Notes.Add($"{r.Name} downstairs: no room for it up there"); }
                }
                MergeFloor(g, ul);
                lay = g; down = d; up = u; mirrorY = mir;
                if (X < footprint.Value.X - 0.3f) brief.Notes.Add($"the floor above stands over {X:0.0} m of the {footprint.Value.X:0.0} m: its rooms stop there");
                break;
            }
            if (lay == null)
            {
                brief.Notes.Add("no place for a stair under the floor above: one floor only" + stairWhy);
                annexReqs.Remove(1);
                foreach (var r in up.Rooms) if (!down.Rooms.Contains(r)) down.Rooms.Add(r);
                up = null;
            }
            else foreach (var n in up.Notes) if (!brief.Notes.Contains(n)) brief.Notes.Add(n + " (upstairs)");
        }
        else if (an0 != null && an0.HasAnnex) annexReqs[0] = TakeAnnexRoom(down, false);
        lay ??= InteriorLayout.BuildFitted(down, footprint, seed, keepAxis: footprint != null, endKitchen != null ? new FloorSpec { EndRoom = endKitchen, EndLength = endL } : null);
        bool floorsUsed = lay.Stair != null;
        if (!ReferenceEquals(down, brief)) foreach (var n in down.Notes) if (!brief.Notes.Contains(n)) brief.Notes.Add(n);
        var facadeDoors = new List<DoorBox>(); var facadeWindows = new List<DoorBox>();
        if (footprint != null)
        {
            var an = bld.An;
            Vector3 PL(Vector3 w) { var l = an.ToLocal(w); return new Vector3(l.X - an.RectMin.X, l.Y - an.RectMin.Y, l.Z); }
            // local plan (entrance wall at x = 0) → building plan
            Vector2 T(Vector2 p) => Tp(p, mirrorY);
            Vector2 Tv(Vector2 v) { if (mirrorY) v = new Vector2(v.X, -v.Y); return side switch { 1 => new(-v.X, v.Y), 2 or 3 => new(v.Y, side == 3 ? -v.X : v.X), _ => v }; }
            foreach (var r in lay.Plan.Rooms) { var a = T(new(r.X0, r.Y0)); var e = T(new(r.X1, r.Y1)); (r.X0, r.Y0, r.X1, r.Y1) = (MathF.Min(a.X, e.X), MathF.Min(a.Y, e.Y), MathF.Max(a.X, e.X), MathF.Max(a.Y, e.Y)); }
            foreach (var op in lay.Plan.Openings) { var p = T(new(op.X, op.Y)); (op.X, op.Y) = (p.X, p.Y); }
            foreach (var r in lay.Rooms) for (int i = 0; i < r.Doors.Count; i++) { var dd = r.Doors[i]; r.Doors[i] = (T(dd.At), Tv(dd.Inward), dd.Width); }
            foreach (var r in lay.Rooms) for (int i = 0; i < r.Windows.Count; i++) { var ww = r.Windows[i]; r.Windows[i] = (T(ww.At), Tv(ww.Inward), ww.Width, ww.Sill, ww.Top); }
            if (lay.Stair is { } st)
            {
                var sp = T(new(st.X, st.Y)); var su = Tv(new(st.UX, st.UY)); var sv = Tv(new(st.VX, st.VY));
                (st.X, st.Y, st.UX, st.UY, st.VX, st.VY) = (sp.X, sp.Y, su.X, su.Y, sv.X, sv.Y);
                lay.Plan.Stairs.Add(st);
            }
            // the street door slides along the main room's wall to the entrance, a reveal out to the facade's doorway
            var main0 = lay.Rooms[0];
            var entOp0 = bld.Entrance >= 0 && bld.Entrance < an.Openings.Count ? an.Openings[bld.Entrance] : null;
            if (along >= 0 && lay.Plan.Openings.Count > 0 && main0.Doors.Count > 0)
            {
                var op = lay.Plan.Openings[0]; var dd = main0.Doors[0];
                bool alongY = side < 2;
                // the doorway as wide and as high as the building's own (a garage door is 4 m, not a door's 1.6 m)
                if (entOp0 != null && entOp0.Width > 0.5f)
                {
                    float wallLen = alongY ? main0.Max.Y - main0.Min.Y : main0.Max.X - main0.Min.X;
                    op.Width = MathF.Min(entOp0.Width, wallLen - 0.4f);
                    if (entOp0.Top > 1.8f) op.Height = MathF.Min(entOp0.Top, lay.Plan.Rooms[0].Height - 0.15f);
                    dd = (dd.At, dd.Inward, op.Width);
                }
                float lo = (alongY ? main0.Min.Y : main0.Min.X) + op.Width / 2 + 0.2f, hi = (alongY ? main0.Max.Y : main0.Max.X) - op.Width / 2 - 0.2f;
                if (hi > lo)
                {
                    float t = Math.Clamp(along, lo, hi);
                    if (alongY) op.Y = t; else op.X = t;
                    main0.Doors[0] = (new Vector2(op.X, op.Y), dd.Inward, dd.Width);
                }
                if (entOp0 != null)
                {
                    var c = PL(entOp0.At);
                    float dist = alongY ? MathF.Abs(c.X - op.X) : MathF.Abs(c.Y - op.Y);
                    if (dist > 0.05f && dist < 1.5f) op.Reveal = dist + 0.1f;
                }
            }
            // the wing: its room, a door on the side it shares with the rooms
            foreach (var (lvA, annexReq) in annexReqs)
            {
                float fzA = lvA == 0 || !floorsUsed ? 0 : an.Levels[1];
                var amn = an.AnnexMin - an.RectMin; var amx = an.AnnexMax - an.RectMin;
                float hh = lay.Plan.Rooms[0].Height;
                var pr = new PlanRoom { Name = UniqueRoomName(lay, annexReq.Name), X0 = amn.X, Y0 = amn.Y, X1 = amx.X, Y1 = amx.Y, Height = hh, FloorZ = fzA };
                var ar = new LaidRoom { Request = annexReq, Plan = pr };
                // the room of the ground floor it touches most, and the middle of what they share
                LaidRoom best = null; float bestLen = 1.2f; Vector2 at = default, inward = default;
                foreach (var r in lay.Rooms.Where(r => MathF.Abs(r.Plan.FloorZ - fzA) < 0.05f && r.Type != RoomTypes.Stairs && r.Type != RoomTypes.Hall || MathF.Abs(r.Plan.FloorZ - fzA) < 0.05f && r.Type == RoomTypes.Hall))
                {
                    void Try(bool vertical, float line, float a0, float a1, Vector2 inw)
                    {
                        float len = a1 - a0; if (len <= bestLen) return;
                        bestLen = len; best = r; inward = inw;
                        float mid = (a0 + a1) / 2;
                        at = vertical ? new Vector2(line, mid) : new Vector2(mid, line);
                    }
                    float oy0 = MathF.Max(r.Min.Y, amn.Y) + 0.2f, oy1 = MathF.Min(r.Max.Y, amx.Y) - 0.2f, ox0 = MathF.Max(r.Min.X, amn.X) + 0.2f, ox1 = MathF.Min(r.Max.X, amx.X) - 0.2f;
                    if (amn.X >= r.Max.X - 0.05f && amn.X - r.Max.X < 2.0f) Try(true, (amn.X + r.Max.X) / 2, oy0, oy1, Vector2.UnitX);
                    if (amx.X <= r.Min.X + 0.05f && r.Min.X - amx.X < 2.0f) Try(true, (amx.X + r.Min.X) / 2, oy0, oy1, -Vector2.UnitX);
                    if (amn.Y >= r.Max.Y - 0.05f && amn.Y - r.Max.Y < 2.0f) Try(false, (amn.Y + r.Max.Y) / 2, ox0, ox1, Vector2.UnitY);
                    if (amx.Y <= r.Min.Y + 0.05f && r.Min.Y - amx.Y < 2.0f) Try(false, (amx.Y + r.Min.Y) / 2, ox0, ox1, -Vector2.UnitY);
                }
                if (best != null)
                {
                    lay.Plan.Rooms.Add(pr); lay.Rooms.Add(ar);
                    // the door on each room's own wall line: at the middle of the gap, the builder cuts both walls
                    float dw = MathF.Min(InteriorLayout.DoorWidth, bestLen - 0.3f);
                    lay.Plan.Openings.Add(new PlanOpening { X = at.X, Y = at.Y, Width = dw, Height = MathF.Min(InteriorLayout.DoorHeight, hh - 0.3f), FloorZ = floorsUsed ? fzA : null });
                    ar.Doors.Add((at, inward, dw)); best.Doors.Add((at, -inward, dw));
                    // the wing stands a wall's thickness away: the portal between them must reach across
                    float gap = inward.X != 0 ? MathF.Abs(inward.X > 0 ? amn.X - best.Max.X : best.Min.X - amx.X) : MathF.Abs(inward.Y > 0 ? amn.Y - best.Max.Y : best.Min.Y - amx.Y);
                    Scene.Gta ??= new GtaProjectSettings();
                    Scene.Gta.PortalMaxGap = MathF.Max(Scene.Gta.PortalMaxGap, gap + 0.3f);
                }
                else brief.Notes.Add($"the wing beside the rooms (floor {lvA}) has no wall in common with them: left empty");
            }
            // the facade's other doors and its windows: each in the room behind it, its reveal out to the facade
            for (int k = 0; k < an.Openings.Count; k++)
            {
                var o = an.Openings[k];
                if (!o.Use || k == bld.Entrance) continue;
                var made = MapFacadeOpening(lay, an, o, PL(o.At), floorsUsed);
                if (made == null) { brief.Notes.Add($"{(o.Door ? "door" : "window")} {k} of the facade has no room behind it"); continue; }
                if (o.Door) facadeDoors.Add(new DoorBox(o.At, o.Inward, MathF.Min(o.Width, 8f), MathF.Min(o.Top, 3.5f)));
                else facadeWindows.Add(new DoorBox(o.At, o.Inward, MathF.Min(o.Width, 8f), MathF.Max(0.3f, o.Top - o.Sill)));
            }
        }
        // the building's own doors and windows opened at export (its model; the doors in its collision too)
        if (Scene.Gta != null) Scene.Gta.WindowCut = null;
        if (Scene.Gta != null && bld != null)
        {
            if (iaOpenEntrance && facadeDoors.Count + facadeWindows.Count > 0)
            {
                Scene.Gta.EntranceCut = (Scene.Gta.EntranceCut ?? Array.Empty<float>()).Concat(facadeDoors.SelectMany(d => d.ToArray())).ToArray();
                Scene.Gta.WindowCut = facadeWindows.Count > 0 ? facadeWindows.SelectMany(d => d.ToArray()).ToArray() : null;
                if (Scene.Gta.EntranceModel == null)
                {
                    Scene.Gta.EntranceModel = bld.Name; var m = bld.World;
                    Scene.Gta.EntranceModelWorld = new[] { m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44 };
                }
            }
        }
        ShowBuildingCut();
        // arches on the shared rooms' doorways (before the doors: an arched doorway gets none); what is chosen in the
        // window wins over what the prompt says, which wins over the place's habits
        var wish = InteriorTrim.ReadPrompt(prompt);
        int head = iaHead != 0 ? iaHead : wish.Head, amount = iaArchAmount != 0 ? iaArchAmount : wish.Amount;
        InteriorTrim.ShapeOpenings(lay, _ => false, brief.Style.Look ?? "", brief.Style.Luxury, seed, head, amount);
        // one door for the interior, its doorways cut to its leaf so it sits in its frame
        iaDoor = null;
        if (iaDoors)
        {
            EnsureCatalogue();
            iaDoor = InteriorFurnisher.ChooseDoor(iaCatalogue, seed, (brief.Style.Look ?? "") is "house" or "mansion" or "" && brief.Rooms.Any(r => r.Type == RoomTypes.Bedroom));
            iaDoorFor = iaDoor != null ? InteriorFurnisher.FitOpenings(lay, iaDoor, InteriorFurnisher.NarrowDoor(iaCatalogue)) : null;
        }
        // varied trim: skirting and casings from the look of the place
        var look = brief.Style.Look ?? "";
        var (autoSk, autoFr) = InteriorTrim.Styles(look, brief.Style.Luxury, seed);
        (iaSkirtingOn, FinishSkirtingStyle) = InteriorTrim.SkirtingSetting(iaSkirting != 0 ? iaSkirting : wish.Skirting, autoSk);
        (iaFramesOn, FinishFrameStyle) = InteriorTrim.FrameSetting(iaFrame != 0 ? iaFrame : wish.Frame, autoFr);
        FinishSkirtingColour = iaSkirtingCustom ? iaSkirtingColour : wish.SkirtingColour ?? InteriorTrim.DefaultColour;
        FinishFrameColour = iaFrameCustom ? iaFrameColour : wish.FrameColour ?? InteriorTrim.DefaultColour;
        FinishTrimTexture = InteriorTrim.TextureKind(iaTrimTexture != 0 ? iaTrimTexture : wish.Texture, iaCond.Dirt, iaSkirtingCustom ? iaSkirtingColour : wish.SkirtingColour, seed);
        FinishTrimSeed = seed;
        FinishSkirtingHeight = brief.Style.Luxury > 0.7f ? 0.12f : 0.10f;
        lay.Plan.Heading = headingDeg;
        lay.Plan.OriginX = origin.X; lay.Plan.OriginY = origin.Y; lay.Plan.OriginZ = origin.Z;
        iaLayout = lay; iaOrigin = origin; iaHeading = headingDeg * MathF.PI / 180f;

        // materials of each room
        var mats = new Dictionary<string, int[]>();
        iaRoomMaterials.Clear();
        if (library != null)
            foreach (var r in lay.Rooms) mats[r.Plan.Name] = RoomMaterials(r, brief, rng, lay.Rooms[0] == r);
        Scene.Plan = lay.Plan;
        Scene.Plan.Gap = 0.1f;
        // builder options: the main room's materials on the passages, finishing on, dirt with the style
        var keep = (int[])RoomMat.Clone();
        if (mats.TryGetValue(lay.Rooms[0].Plan.Name, out var main)) for (int i = 0; i < 3; i++) RoomMat[i] = main[i];
        if (iaSkirtingCustom || wish.SkirtingColour != null) RoomMat[3] = -1; // a colour asked for: the plain skirting material
        FinishSkirting = iaSkirtingOn; FinishFrames = iaFramesOn; FinishJoinDoors = true; FinishCornice = brief.Style.Luxury > 0.6f;
        FinishFloorDirt = iaCond.FloorDirt; FinishCeilingDirt = iaCond.CeilingDirt; FinishCornerWear = iaCond.Wear;
        FinishDirtWidth = iaCond.DirtWidth; FinishAo = iaCond.Ao; toolWearDamage = iaCond.WearDamage;
        // the stair's treads in wood (a light floorboard of the game), its body in the walls' finish
        StairTreadMaterial = -1;
        if (lay.Plan.Stairs.Count > 0 && library != null)
        {
            var wood = InteriorMaterials.Pick(library.Materials, 0, "wood", null, iaCond?.Dirt ?? 0, new Random(seed * 31 + 5), MeanColour);
            if (wood != null) StairTreadMaterial = LibraryMaterial(wood).Id;
        }
        Do("Interior AI: " + Short(prompt), () => Scene.RemoveObjects(o => o.Folder == InteriorFolder));
        BuildPlan(false);
        // each room its own materials
        Do("Interior AI materials", () =>
        {
            foreach (var r in lay.Rooms)
            {
                if (!mats.TryGetValue(r.Plan.Name, out var m)) continue;
                var obj = Scene.Objects.FirstOrDefault(o => o.Folder == PlanFolder && o.GtaType == GtaObjectType.MloRoom && o.Name == r.Plan.Name);
                if (obj == null) continue;
                for (int i = 0; i < 3; i++) RoomMat[i] = m[i];
                ApplyRoomMaterials(obj);
                obj.Gta.RoomTimecycle = brief.Style.Dirt > 0.6f ? "" : obj.Gta.RoomTimecycle;
            }
            if (iaLights) AddInteriorLights(lay, brief);
        });
        for (int i = 0; i < 4; i++) RoomMat[i] = keep[i];

        // props: placed now if the catalogue is there, else once it is learnt
        if (iaProps || iaDoors)
        {
            EnsureCatalogue();
            iaPending = new List<PropPlacement>(); // filled in PumpInteriorAi when the catalogue is ready
            iaPendingSeed = seed;
        }
        InteriorAiReport = $"{brief.Kind}: {lay.Rooms.Count} rooms ({lay.Width:0.0} x {lay.Depth:0.0} m), " + string.Join(", ", lay.Rooms.Select(r => r.Plan.Name));
        iaStatus = InteriorAiReport + (iaPending != null ? ". Furnishing with game props…" : ".");
        if (!MapMode) FrameAll();
        return iaStatus;
    }
    /// <summary>Use the building's floors above (a stair at the end of the corridor, the bedrooms up there).</summary>
    bool iaUseFloors = true;

    /// <summary>The brief split in two floors: the bedrooms, bathrooms and closets upstairs, the rest downstairs. Null up: nothing to put there.</summary>
    static (InteriorBrief Down, InteriorBrief Up) SplitFloors(InteriorBrief b)
    {
        static bool Upstairs(RoomRequest r) => r.Type is RoomTypes.Bedroom or RoomTypes.Bathroom or RoomTypes.Closet;
        var main = b.Rooms.FirstOrDefault();
        var upRooms = b.Rooms.Skip(1).Where(Upstairs).ToList();
        // a toilet stays downstairs when the house has a bathroom up
        if (upRooms.Count == 0) return (b, null);
        // the main room is a bedroom (a studio): the bedroom stays with the stair, the living part goes up instead? keep it simple
        var down = new InteriorBrief { Prompt = b.Prompt, Kind = b.Kind, Style = b.Style, Notes = new(), Wanted = b.Wanted, Rooms = b.Rooms.Where(r => !upRooms.Contains(r)).ToList() };
        // the biggest bedroom first: it is the main room of the floor
        var ordered = upRooms.OrderByDescending(r => r.Type == RoomTypes.Bedroom ? 1 : 0).ThenByDescending(r => r.EffectiveArea).ToList();
        var upB = new InteriorBrief { Prompt = b.Prompt, Kind = b.Kind, Style = b.Style, Notes = new(), Wanted = new(), Rooms = ordered };
        return (down, upB);
    }

    /// <summary>The upper floor's rooms added to the ground floor's layout (names kept unique, its hall is the landing).</summary>
    static void MergeFloor(InteriorLayoutResult lay, InteriorLayoutResult up)
    {
        foreach (var r in up.Rooms)
        {
            r.Plan.Name = UniqueRoomName(lay, r.Type == RoomTypes.Hall ? "landing" : r.Plan.Name);
            lay.Rooms.Add(r); lay.Plan.Rooms.Add(r.Plan);
        }
        lay.Plan.Openings.AddRange(up.Plan.Openings);
        lay.Notes.AddRange(up.Notes);
    }

    static string UniqueRoomName(InteriorLayoutResult lay, string name)
    {
        if (!lay.Plan.Rooms.Any(r => r.Name == name)) return name;
        for (int i = 2; ; i++) if (!lay.Plan.Rooms.Any(r => r.Name == name + "_" + i)) return name + "_" + i;
    }

    /// <summary>
    /// A door or window of the facade in the room behind it: the room of its floor whose outer wall is nearest, the opening
    /// slid along that wall when it would reach a corner, a reveal out to the facade. Null when no room is behind it.
    /// </summary>
    static PlanOpening MapFacadeOpening(InteriorLayoutResult lay, BuildingAnalysis an, FacadeOpening o, Vector3 local, bool floors)
    {
        var q = new Vector2(local.X, local.Y);
        float fz = an.Levels[Math.Clamp(o.Level, 0, an.Levels.Count - 1)];
        if (!floors && o.Level > 0) return null;
        LaidRoom best = null; int bw = -1; float bs = float.MaxValue, bd = 0;
        foreach (var r in lay.Rooms)
        {
            if (MathF.Abs(r.Plan.FloorZ - (floors ? fz : 0)) > 0.05f || r.Type == RoomTypes.Stairs) continue;
            for (int w = 0; w < 4; w++)
            {
                // wall 0: y = min, 1: x = max, 2: y = max, 3: x = min; d = how far out the facade point is
                float d = w switch { 0 => r.Min.Y - q.Y, 1 => q.X - r.Max.X, 2 => q.Y - r.Max.Y, _ => r.Min.X - q.X };
                if (d < -0.5f || d > 3f) continue;
                float a = w % 2 == 0 ? q.X : q.Y, lo = w % 2 == 0 ? r.Min.X : r.Min.Y, hi = w % 2 == 0 ? r.Max.X : r.Max.Y;
                if (hi - lo < 1.0f || a < lo - 1.4f || a > hi + 1.4f) continue;
                // an outer wall only: no room of that floor just beyond it there
                bool covered = lay.Rooms.Any(o2 => o2 != r && MathF.Abs(o2.Plan.FloorZ - r.Plan.FloorZ) < 0.05f && (w switch
                {
                    0 => o2.Max.Y <= r.Min.Y + 0.05f && o2.Max.Y > r.Min.Y - 0.7f,
                    1 => o2.Min.X >= r.Max.X - 0.05f && o2.Min.X < r.Max.X + 0.7f,
                    2 => o2.Min.Y >= r.Max.Y - 0.05f && o2.Min.Y < r.Max.Y + 0.7f,
                    _ => o2.Max.X <= r.Min.X + 0.05f && o2.Max.X > r.Min.X - 0.7f,
                }) && (w % 2 == 0 ? o2.Min.X < a + 0.3f && o2.Max.X > a - 0.3f : o2.Min.Y < a + 0.3f && o2.Max.Y > a - 0.3f));
                if (covered) continue;
                float outside = a < lo ? lo - a : a > hi ? a - hi : 0;
                float score = MathF.Abs(d) + outside * 2;
                if (score < bs) { bs = score; best = r; bw = w; bd = d; }
            }
        }
        if (best == null) return null;
        {
            float lo = bw % 2 == 0 ? best.Min.X : best.Min.Y, hi = bw % 2 == 0 ? best.Max.X : best.Max.Y;
            float wid = MathF.Min(o.Width, hi - lo - 0.5f);
            if (wid < 0.5f) return null;
            float amin = lo + wid / 2 + 0.25f, amax = hi - wid / 2 - 0.25f;
            float a = amin >= amax ? (lo + hi) / 2 : Math.Clamp(bw % 2 == 0 ? q.X : q.Y, amin, amax);
            var at = bw switch { 0 => new Vector2(a, best.Min.Y), 1 => new Vector2(best.Max.X, a), 2 => new Vector2(a, best.Max.Y), _ => new Vector2(best.Min.X, a) };
            var inward = bw switch { 0 => Vector2.UnitY, 1 => -Vector2.UnitX, 2 => -Vector2.UnitY, _ => Vector2.UnitX };
            float h = best.Plan.Height;
            float sill = o.Door ? 0 : Math.Clamp(o.Sill, 0.3f, h - 0.8f), top = o.Door ? MathF.Min(MathF.Max(o.Top, 2.1f), MathF.Min(InteriorLayout.DoorHeight, h - 0.3f)) : MathF.Min(o.Top, h - 0.3f);
            if (top - sill < 0.4f) return null;
            var op = new PlanOpening { X = at.X, Y = at.Y, Width = wid, Height = top - sill, Sill = sill, FloorZ = floors ? best.Plan.FloorZ : null, Reveal = bd > 0.05f ? MathF.Min(bd + 0.1f, 1.6f) : 0 };
            lay.Plan.Openings.Add(op);
            if (o.Door) best.Doors.Add((at, inward, wid)); else best.Windows.Add((at, inward, wid, sill, top));
            return op;
        }
    }

    List<FurnitureSet> iaKitchens;

    /// <summary>The game's whole kitchens (apartments, houses, trailer), read once from the game files.</summary>
    static List<FurnitureSet> KitchenSets(GameFiles g)
    {
        var res = new List<FurnitureSet>();
        if (g == null) return res;
        var names = g.InteriorNames();
        foreach (var (inter, anchor, tier, name) in FurnitureSets.Kitchens)
        {
            try
            {
                var full = names.FirstOrDefault(n => n == inter || n.StartsWith(inter + " ")) ?? inter;
                var set = FurnitureSets.Extract(g.ReadInterior(full), anchor, tier, name);
                if (set != null && set.Items.Count > 0) res.Add(set);
            }
            catch { }
        }
        return res;
    }

    /// <summary>
    /// The interior's game props that have no collision of their own get one in the MLO's .ybn: big standing pieces
    /// (a kitchen run, a bar) their own shape, the others a fitted box. Hung and small things stay without.
    /// </summary>
    int PropCollisions()
    {
        if (game == null) return 0;
        int n = 0;
        var props = Scene.Objects.Where(o => o.Folder == InteriorFolder && o.Gta.GameArchetype != null && o.Gta.Role == GtaRole.Prop && o.GtaType != GtaObjectType.Collision).ToList();
        Do("Interior AI collisions", () =>
        {
            foreach (var o in props)
            {
                if (o.Mesh == null || o.Mesh.Verts.Count == 0) continue;
                var (a, b) = o.Mesh.Bounds(); var sz = (b - a) * o.Scale;
                var wb = o.WorldBounds();
                float floorZ = iaOrigin.Z + (iaLayout?.Rooms.Where(r => true).Select(r => r.Plan.FloorZ).Where(z => z <= wb.Min.Z - iaOrigin.Z + 0.3f).DefaultIfEmpty(0).Max() ?? 0);
                if (wb.Min.Z > floorZ + 0.4f || sz.Z < 0.3f || MathF.Max(sz.X, sz.Y) < 0.35f) continue; // hung, flat or small
                if (OwnCollision(o) != false) continue;
                SceneObject c;
                if (MathF.Max(sz.X, sz.Y) > 2.0f)
                {
                    c = Scene.Add(o.Name + "_col", o.Mesh.Clone(), o.Position, GtaObjectType.Collision);
                    c.Rotation = o.Rotation; c.Scale = o.Scale;
                }
                else
                {
                    var basePt = Vector3.Transform(new Vector3((a.X + b.X) / 2, (a.Y + b.Y) / 2, a.Z), o.World);
                    c = Scene.Add(o.Name + "_col", Primitives.Box(sz.X, sz.Y, sz.Z), basePt, GtaObjectType.Collision);
                    c.Rotation = o.Rotation;
                }
                c.Name = o.Name + "_col"; c.Folder = InteriorFolder; c.Touch();
                n++;
            }
        });
        return n;
    }

    /// <summary>Every game kitchen laid out side by side at the origin (to look at them).</summary>
    public string InteriorAiShowKitchens()
    {
        if (game == null) return "game files not open";
        iaKitchens ??= KitchenSets(game);
        float x = 0; var pl = new List<PropPlacement>();
        foreach (var k in iaKitchens)
        {
            foreach (var it in k.Items) pl.Add(new PropPlacement(it.Archetype, new Vector3(x + it.Position.X, it.Position.Y, it.Position.Z), it.Yaw, k.Name, Exact: true));
            x += k.Width + 2;
        }
        var loads = new Dictionary<string, ArchLoad>();
        foreach (var nme in pl.Select(p => p.Archetype).Distinct())
        {
            try { uint h = MapDocument.Hash(nme); var ld = LoadArchetype(game, h, game.FindModel(h)); if (ld?.Mesh != null) loads[nme] = ld; } catch { }
        }
        Do("Game kitchens", () =>
        {
            foreach (var p in pl)
            {
                if (!loads.TryGetValue(p.Archetype, out var ld)) continue;
                var mesh = ld.Mesh.Clone();
                var map = new int[ld.R.Materials.Count];
                for (int i = 0; i < map.Length; i++)
                {
                    var src = ld.R.Materials[i];
                    var ex = Scene.Materials.FirstOrDefault(m => m.Name == src.Name && m.Shader == src.Shader);
                    if (ex == null) { ex = src.Clone(); ex.Id = Scene.NextMaterialId++; Scene.Materials.Add(ex); }
                    map[i] = ex.Id;
                }
                foreach (var f in mesh.Faces) f.MatId = f.MatId >= 0 && f.MatId < map.Length ? map[f.MatId] : (map.Length > 0 ? map[0] : 0);
                var o = Scene.Add(p.Archetype, mesh, p.Position);
                o.Name = NextName(p.Archetype); o.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, p.Yaw);
            }
        });
        return string.Join("; ", iaKitchens.Select(k => $"{k.Name}: {k.Width:0.0} x {k.Depth:0.0} x {k.Height:0.0} m, {k.Items.Count} pieces ({string.Join(" ", k.Items.Select(i => i.Archetype).Distinct().Take(6))})"));
    }

    int iaPendingSeed;
    PropStat iaDoor;
    Dictionary<PlanOpening, PropStat> iaDoorFor;
    /// <summary>The last check of the doors in their frames (empty: all fit).</summary>
    public List<string> InteriorAiDoorProblems { get; private set; } = new();

    static string Short(string s) => s.Length > 40 ? s[..40] + "…" : s;

    /// <summary>Floor / wall / ceiling of a room from the library: the style's words for the living spaces, the usual finish elsewhere.</summary>
    int[] RoomMaterials(LaidRoom r, InteriorBrief b, Random rng, bool main)
    {
        var res = new[] { -1, -1, -1 };
        bool wet = r.Type is RoomTypes.Bathroom or RoomTypes.Toilet or RoomTypes.Kitchen or RoomTypes.Laundry;
        bool rough = r.Type is RoomTypes.Garage or RoomTypes.Storage;
        var phrases = new[] { b.Style.For(r.Type, 0), b.Style.For(r.Type, 1), b.Style.For(r.Type, 2) };
        var used = new HashSet<string>();
        for (int slot = 0; slot < 3; slot++)
        {
            var (fin, col) = InteriorMaterials.Read(phrases[slot]);
            // wet rooms keep tiles on the floor, rough rooms concrete; the colour asked for still counts on the walls
            if (rough || (wet && slot == 0) || (wet && slot == 1 && fin is not ("tile" or "marble"))) fin = null;
            if (rough) col = null;
            fin ??= InteriorMaterials.DefaultFinish(r.Type, slot, b.Style.Luxury, b.Style.Dirt);
            var m = InteriorMaterials.Pick(library.Materials, slot, fin, col, b.Style.Dirt, rng, MeanColour, used);
            if (m == null) continue;
            used.Add(m.Id);
            var g = LibraryMaterial(m);
            // the colour asked for and no game texture close to it: a tinted copy of the texture (same grain, that colour)
            if (col is { } want && MeanColour(m) is { } have && Vector3.Distance(have, want) > 0.08f && TintedMaterial(g, have, want) is { } tinted) g = tinted;
            res[slot] = g.Id;
            iaRoomMaterials[$"{r.Plan.Name} {(slot == 0 ? "floor" : slot == 1 ? "walls" : "ceiling")}"] = m.Name;
        }
        return res;
    }

    /// <summary>A copy of a material whose diffuse is recoloured to <paramref name="want"/> (light and grain kept): PNG beside the scene, converted to DDS at export.</summary>
    GtaMaterial TintedMaterial(GtaMaterial g, Vector3 have, Vector3 want)
    {
        try
        {
            if (string.IsNullOrEmpty(g.DiffuseTexture) || !File.Exists(g.DiffuseTexture)) return null;
            string hex = $"{(int)(want.X * 255):x2}{(int)(want.Y * 255):x2}{(int)(want.Z * 255):x2}";
            string name = g.Name + "_" + hex;
            var ex = Scene.Materials.FirstOrDefault(x => x.Name == name);
            if (ex != null) return ex;
            var img = TextureReader.Load(g.DiffuseTexture, 1024);
            if (img == null) return null;
            float haveL = MathF.Max(0.02f, 0.3f * have.X + 0.59f * have.Y + 0.11f * have.Z);
            for (int i = 0; i < img.Pixels.Length; i += 4)
            {
                float l = (0.3f * img.Pixels[i] + 0.59f * img.Pixels[i + 1] + 0.11f * img.Pixels[i + 2]) / 255f / haveL;
                img.Pixels[i] = (byte)Math.Clamp(want.X * l * 255, 0, 255);
                img.Pixels[i + 1] = (byte)Math.Clamp(want.Y * l * 255, 0, 255);
                img.Pixels[i + 2] = (byte)Math.Clamp(want.Z * l * 255, 0, 255);
            }
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Polymorph", "InteriorAI");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, name + ".png");
            MoloMax.Core.Splats.SplatScan.SavePng(img, file);
            var t = g.Clone(); t.Id = Scene.NextMaterialId++; t.Name = name; t.DiffuseTexture = file;
            Scene.Materials.Add(t);
            return t;
        }
        catch { return null; }
    }

    Vector3? MeanColour(LibMaterial m)
    {
        if (iaMeanColour.TryGetValue(m.Id, out var c)) return c;
        Vector3? res = null;
        try
        {
            var path = library.PreviewPath(m) ?? library.TexturePath(m.Diffuse);
            var img = path != null ? TextureReader.Load(path, 64) : null;
            if (img != null && img.Pixels.Length >= 4)
            {
                double r = 0, g = 0, bl = 0; int n = img.Pixels.Length / 4;
                for (int i = 0; i < n; i++) { r += img.Pixels[i * 4]; g += img.Pixels[i * 4 + 1]; bl += img.Pixels[i * 4 + 2]; }
                res = new Vector3((float)(r / n / 255), (float)(g / n / 255), (float)(bl / n / 255));
            }
        }
        catch { }
        return iaMeanColour[m.Id] = res;
    }

    void AddInteriorLights(InteriorLayoutResult lay, InteriorBrief b)
    {
        if (!Scene.Folders.Contains(InteriorFolder)) Scene.Folders.Add(InteriorFolder);
        var colour = InteriorMaterials.Colours.TryGetValue((b.Style.LightColour ?? "").ToLowerInvariant(), out var lc) ? lc : (Vector3?)null;
        int ci = 0;
        foreach (var r in lay.Rooms)
        {
            var size = r.Max - r.Min;
            int nx = Math.Max(1, (int)MathF.Round(size.X / 4.5f)), ny = Math.Max(1, (int)MathF.Round(size.Y / 4.5f));
            for (int ix = 0; ix < nx; ix++)
                for (int iy = 0; iy < ny; iy++)
                {
                    var p = IaW(new Vector3(r.Min.X + size.X * (ix + 0.5f) / nx, r.Min.Y + size.Y * (iy + 0.5f) / ny, r.Plan.FloorZ + r.Plan.Height - 0.3f));
                    var l = Scene.Add("light_" + r.Plan.Name, new PolyMesh(), p, GtaObjectType.Light);
                    l.Name = NextName("light_" + r.Plan.Name); l.Folder = InteriorFolder;
                    float range = MathF.Max(size.X / nx, size.Y / ny) * 0.9f + 1.5f;
                    var gl = new GtaLight { Kind = GtaLightKind.Point, Range = range, Intensity = (b.Style.Dirt > 0.6f ? 3f : 4f + 4f * b.Style.Luxury) * iaCond.Light, InteriorOnly = true, CastShadows = nx * ny <= 2 };
                    // a club gets its colour in the main rooms, the rest stays white
                    if (colour is { } c && r.Type is RoomTypes.Club or RoomTypes.Vip or RoomTypes.Bar) gl.Colour = (ci++ % 2 == 0) ? c : Vector3.Lerp(c, new Vector3(0.1f, 0.3f, 1f), 0.6f);
                    else { gl.UseTemperature = true; gl.Temperature = b.Style.LightKelvin; }
                    l.Gta.Light = gl;
                    l.WireColour = new Vector3(1f, 0.85f, 0.4f);
                }
        }
    }

    RoleBook iaBook;
    // ---- script access to the building part
    /// <summary>MODEL: the game building of that name (read in the background; poll InteriorAiBuildingBusy).</summary>
    public string InteriorAiUseBuilding(string name)
    {
        if (game == null) return "game files not open";
        var a = game.Search(name, true, true, false).FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (a == null) return "no game model " + name;
        a = LatestVersion(a);
        if (MapMode) return "MODEL mode only (MAP: select it and use InteriorAiUseSelectedBuilding)";
        PickBuildingModel(a); return "reading " + a.Name;
    }
    /// <summary>MAP: the selected building of the map.</summary>
    public string InteriorAiUseSelectedBuilding() { if (Current == null || string.IsNullOrEmpty(Current.Gta.MapArchetype)) return "select a map building first"; PickBuildingFromMap(Current); return "reading " + Current.Gta.MapArchetype; }
    public bool InteriorAiBuildingBusy { get { PumpBuilding(); return iaBldTask != null; } }
    /// <summary>What was read: ground, rooms rectangle, openings (index, kind, world point, source).</summary>
    public string InteriorAiBuildingInfo
    {
        get
        {
            PumpBuilding();
            if (iaBld?.An == null) return "none";
            var an = iaBld.An;
            return $"{iaBld.Name} angle {an.Angle * 180 / MathF.PI:0.0} ground {an.GroundZ:0.00} inside {an.InsideArea:0} rect {an.Size.X:0.0}x{an.Size.Y:0.0} corner {an.Corner} entrance {iaBld.Entrance} entranceInRect {an.EntranceInRect}; "
                + string.Join("; ", an.Openings.Select((o, i) => $"#{i} {(o.Door ? "door" : "window")} {o.Width:0.0}m at {o.At.X:0.0},{o.At.Y:0.0},{o.At.Z:0.0} {o.Source}{(o.Use ? "" : " (off)")}")) + "; " + string.Join(" ", an.Notes);
        }
    }
    public void InteriorAiSetEntrance(int i) => SetEntrance(i);
    /// <summary>A door or window at a world point of the facade (like a click on it).</summary>
    public string InteriorAiAddOpening(Vector3 world, bool door)
    {
        var op = iaBld?.An?.OpeningAt(world, door);
        if (op == null) return "not on the facade";
        iaBld.An.Openings.Add(op);
        if (door) SetEntrance(iaBld.An.Openings.Count - 1);
        return op.ToString();
    }
    public void InteriorAiClearBuilding() => ClearBuilding();

    /// <summary>Game models whose name matches, with their box (the props a role needs that the rooms never show alone).</summary>
    static IEnumerable<PropStat> GameModelsMatching(GameFiles g, System.Text.RegularExpressions.Regex rx)
    {
        int n = 0;
        foreach (var a in g.Models)
        {
            if (a.Ext is not (".ydr" or ".yft") || !rx.IsMatch(a.Name)) continue;
            var name = a.Name.ToLowerInvariant();
            if (name.Contains("_lod") || name.Contains("slod") || name.StartsWith("hei_heist_") && name.Contains("cs_")) continue;
            if (g.ArchetypeBox(a.Hash) is not { } box) continue;
            var st = new PropStat { Name = name, Type = "game", Count = 0, Min = new[] { box.Min.X, box.Min.Y, box.Min.Z }, Max = new[] { box.Max.X, box.Max.Y, box.Max.Z } };
            st.Yaw[0] = 1;
            yield return st;
            if (++n > 400) yield break;
        }
    }

    /// <summary>The objects the prompt names: from the learnt props first, else any game model whose name has the words (with its box).</summary>
    static List<PropStat> WantedProps(InteriorBrief b, PropCatalogue cat, GameFiles g, List<string> notes)
    {
        var res = new List<PropStat>();
        if (b?.Wanted == null) return res;
        foreach (var words in b.Wanted)
        {
            var known = cat.ByType.Values.SelectMany(l => l).Where(s => words.Any(s.Name.Contains)).OrderByDescending(s => s.Count).FirstOrDefault();
            if (known != null) { res.Add(known); continue; }
            PropStat found = null;
            foreach (var a in g.Models.Where(m => m.Ext is ".ydr" or ".yft" && words.Any(w => m.Name.Contains(w, StringComparison.OrdinalIgnoreCase))).OrderBy(m => m.Name.Length).Take(20))
            {
                if (g.ArchetypeBox(a.Hash) is not { } box) continue;
                var size = box.Max - box.Min;
                if (size.Z < 0.3f || size.X * size.Y < 0.2f || MathF.Max(size.X, size.Y) > 6) continue;
                found = new PropStat { Name = a.Name.ToLowerInvariant(), Type = "wanted", Count = 1, Min = new[] { box.Min.X, box.Min.Y, box.Min.Z }, Max = new[] { box.Max.X, box.Max.Y, box.Max.Z } };
                found.Yaw[0] = 1;
                break;
            }
            if (found != null) res.Add(found); else notes.Add($"No game model found for '{words[0]}'.");
        }
        return res;
    }

    PropProfiles iaProfiles;
    System.Threading.Tasks.Task<PropProfiles> iaProfileTask;
    static string ProfilesPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Polymorph", "prop_profiles.json");

    /// <summary>
    /// The profile database: loaded, refreshed with the learnt placements and the role book, and the fronts of the seats,
    /// beds and toilets found from their shapes (models read once, then kept in the file).
    /// </summary>
    static PropProfiles BuildProfiles(GameFiles g, PropCatalogue cat, RoleBook book)
    {
        PropProfiles db;
        try { db = File.Exists(ProfilesPath) ? PropProfiles.FromJson(File.ReadAllText(ProfilesPath)) : new PropProfiles(); } catch { db = new PropProfiles(); }
        db.Update(cat, book);
        foreach (var role in new[] { "bed", "sofa", "armchair", "dchair", "ochair", "toilet", "booth" })
        {
            if (!book.ByRole.TryGetValue(role, out var list)) continue;
            foreach (var s in list.Take(14))
            {
                var p = db.Get(s.Name);
                if (p == null || p.Validation == "validated" || p.FrontSource == "geometry") continue;
                try
                {
                    uint h = MapDocument.Hash(s.Name);
                    var ld = LoadArchetype(g, h, g.FindModel(h));
                    if (ld?.Mesh != null) PropProfiles.FrontFromGeometry(p, ld.Mesh.Verts);
                }
                catch { }
            }
        }
        try { Directory.CreateDirectory(Path.GetDirectoryName(ProfilesPath)); File.WriteAllText(ProfilesPath, db.ToJson()); } catch { }
        return db;
    }

    /// <summary>A person's correction on a placed game prop: its front is the side now facing <paramref name="worldDir"/>; saved and used from now on.</summary>
    public string InteriorAiSetFront(SceneObject o, Vector2 worldDir)
    {
        if (o?.Gta.GameArchetype == null || game == null) return "Select a game prop placed by Interior AI.";
        // the world direction in the model's own space, snapped to an axis
        var inv = Quaternion.Inverse(o.Rotation);
        var local = Vector3.Transform(new Vector3(worldDir, 0), inv);
        string axis = MathF.Abs(local.X) > MathF.Abs(local.Y) ? (local.X > 0 ? "+x" : "-x") : (local.Y > 0 ? "+y" : "-y");
        iaProfiles ??= File.Exists(ProfilesPath) ? PropProfiles.FromJson(File.ReadAllText(ProfilesPath)) : new PropProfiles();
        var box = game.ArchetypeBox(MapDocument.Hash(o.Gta.GameArchetype)) ?? (Vector3.Zero, Vector3.One);
        iaProfiles.SetFront(o.Gta.GameArchetype, axis, box.Min, box.Max);
        try { File.WriteAllText(ProfilesPath, iaProfiles.ToJson()); } catch { }
        return $"{o.Gta.GameArchetype}: front is {axis} (validated, used for every next interior).";
    }

    /// <summary>Each frame: the catalogue learnt → placements; the game models read → objects in the scene.</summary>
    void PumpInteriorAi()
    {
        if (iaPending == null || iaLayout == null) return;
        if (iaLoadTask == null)
        {
            if (iaCatalogue == null) { if (iaLearnTask == null || iaLearnTask.IsCompleted) EnsureCatalogue(); if (iaLearnTask == null && game == null && gameTask == null) { iaPending = null; } return; }
            if (game == null) { if (gameTask == null || gameTask.IsCompleted) { if (GameFiles.LooksLikeGta(Settings.GtaFolder, out _)) StartGameLoad(Settings.GtaFolder); else { iaStatus = "No GTA V folder: rooms built without game props."; iaPending = null; return; } } return; }
            iaBook ??= RoleBook.Build(iaCatalogue, rx => GameModelsMatching(game, rx));
            // fronts: profiles from the game's placements, then the shapes of the seats / beds / toilets the book may pick
            if (iaProfiles == null)
            {
                if (iaProfileTask == null)
                {
                    var g0 = game; var book0 = iaBook; var cat0 = iaCatalogue;
                    iaStatus = "Finding which way the game's furniture faces…";
                    iaProfileTask = System.Threading.Tasks.Task.Run(() => BuildProfiles(g0, cat0, book0));
                }
                if (!iaProfileTask.IsCompleted) return;
                iaProfiles = iaProfileTask.IsCompletedSuccessfully ? iaProfileTask.Result : new PropProfiles();
                iaProfileTask = null;
            }
            var notes = new List<string>();
            var wanted = WantedProps(iaBrief, iaCatalogue, game, notes);
            iaKitchens ??= KitchenSets(game);
            var place = InteriorFurnisher.Furnish(iaLayout, iaCatalogue, new InteriorFurnisher.Options { Seed = iaPendingSeed, Luxury = iaBrief?.Style.Luxury ?? 0.5f, Doors = iaDoors, Wanted = wanted, Book = iaBook, Profiles = iaProfiles, Door = iaDoor, DoorFor = iaDoorFor, Look = iaBrief?.Style.Look ?? "", Kitchens = iaKitchens, Dirt = iaCond?.Dirt ?? 0 }, notes);
            // every door measured in its frame
            if (iaDoors)
            {
                var cat = iaCatalogue;
                InteriorAiDoorProblems = InteriorFurnisher.CheckDoors(iaLayout, place, n => cat.Doors.FirstOrDefault(d => d.Name == n), iaDoorFor);
                notes.Add(InteriorAiDoorProblems.Count == 0 ? $"doors: {place.Count(p => p.Door)} in their frames" : "doors: " + string.Join("; ", InteriorAiDoorProblems.Take(4)));
            }
            if (notes.Count > 0) InteriorAiReport += " (" + string.Join("; ", notes.Take(12)) + ")";
            if (!iaProps) place = place.Where(p => p.Door).ToList();
            iaPending = place;
            var g = game; var names = place.Select(p => p.Archetype).Distinct().ToList();
            iaStatus = $"Reading {names.Count} game models…";
            iaLoadTask = System.Threading.Tasks.Task.Run(() =>
            {
                var res = new Dictionary<string, ArchLoad>();
                g.BuildTypeIndex();
                System.Threading.Tasks.Parallel.ForEach(names, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, n =>
                {
                    try
                    {
                        uint h = MapDocument.Hash(n);
                        var ld = LoadArchetype(g, h, g.FindModel(h));
                        if (ld?.Mesh != null && ld.Mesh.Faces.Count > 0) lock (res) res[n] = ld;
                    }
                    catch { }
                });
                return res;
            });
            return;
        }
        if (!iaLoadTask.IsCompleted) return;
        var loads = iaLoadTask.IsCompletedSuccessfully ? iaLoadTask.Result : new();
        var pl = iaPending; iaPending = null; iaLoadTask = null;
        int made = 0, missing = 0;
        Do("Interior AI props", () =>
        {
            if (!Scene.Folders.Contains(InteriorFolder)) Scene.Folders.Add(InteriorFolder);
            var meshOf = new Dictionary<string, (PolyMesh Mesh, string Key)>();
            var twistOf = new Dictionary<string, float>();
            foreach (var p0 in pl)
            {
                var p = p0;
                if (!loads.TryGetValue(p.Archetype, out var ld)) { missing++; continue; }
                // a model drawn turned in its file is squared: turned back by its twist about the middle of its footprint
                // (the squared shape stays inside the space it was given); doors and Rockstar's own dressing stay as they are
                if (!p.Door && !p.Exact)
                {
                    if (!twistOf.TryGetValue(p.Archetype, out float tw)) twistOf[p.Archetype] = tw = PropTwist.Of(ld.Mesh.Verts);
                    if (tw != 0)
                    {
                        var bc = (ld.Mesh.Verts.Aggregate(new Vector3(float.MaxValue), Vector3.Min) + ld.Mesh.Verts.Aggregate(new Vector3(float.MinValue), Vector3.Max)) / 2;
                        var c2 = new Vector2(p.Position.X, p.Position.Y) + Vector2.Transform(new Vector2(bc.X, bc.Y), Matrix3x2.CreateRotation(p.Yaw));
                        var o2 = c2 - Vector2.Transform(new Vector2(bc.X, bc.Y), Matrix3x2.CreateRotation(p.Yaw - tw));
                        p = p with { Position = new Vector3(o2, p.Position.Z), Yaw = p.Yaw - tw };
                    }
                }
                if (!meshOf.TryGetValue(p.Archetype, out var mk))
                {
                    var mesh = ld.Mesh.Clone();
                    var map = new int[ld.R.Materials.Count];
                    for (int i = 0; i < map.Length; i++)
                    {
                        var src = ld.R.Materials[i];
                        var ex = Scene.Materials.FirstOrDefault(x => x.Name == src.Name && x.Shader == src.Shader);
                        if (ex == null) { ex = src.Clone(); ex.Id = Scene.NextMaterialId++; Scene.Materials.Add(ex); }
                        map[i] = ex.Id;
                    }
                    foreach (var f in mesh.Faces) f.MatId = f.MatId >= 0 && f.MatId < map.Length ? map[f.MatId] : (map.Length > 0 ? map[0] : 0);
                    meshOf[p.Archetype] = mk = (mesh, Scene.NewInstanceKey());
                }
                var o = Scene.Add(p.Archetype, mk.Mesh, IaW(p.Position));
                o.Name = NextName(p.Archetype); o.Folder = InteriorFolder;
                o.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, p.Yaw + iaHeading);
                o.InstanceKey = mk.Key;
                o.Gta.GameArchetype = p.Archetype; o.Gta.Role = p.Door ? GtaRole.Door : GtaRole.Prop; o.Gta.NoAutoCollision = true; o.Gta.PropCollision = GtaPropCollision.None;
                made++;
            }
        });
        int cols = PropCollisions();
        int shadows = iaCond.Shadow > 0.01f ? ContactShadows(pl, iaCond.Shadow) : 0;
        InteriorAiReport += $"; {made} game props ({pl.Count(p => p.Door)} doors, {cols} given a collision)" + (shadows > 0 ? $", {shadows} contact shadows, condition {iaCond.Name.ToLowerInvariant()}" : "") + (missing > 0 ? $", {missing} not found in the game files" : "");
        iaStatus = InteriorAiReport + ".";
    }

    /// <summary>
    /// A soft shadow under each piece standing on the floor (its footprint and a little more, a blob decal on the floor):
    /// the furniture sits on the floor instead of floating over it. Part of the shell, so it goes in the MLO.
    /// </summary>
    int ContactShadows(List<PropPlacement> placed, float opacity)
    {
        var set = new ShadowSettings { Opacity = opacity, Softness = 0.55f, Roundness = 3f, Margin = 0.08f };
        var key = $"molo_shadow_{(int)(set.Opacity * 100)}_{(int)(set.Softness * 100)}_{(int)(set.Roundness * 10)}";
        var path = SaveGenerated(key, ProcTextures.BlobShadow(set.Opacity, set.Softness, set.Roundness));
        var mat = ToolMaterial(key, "decal", Vector3.Zero); mat.DiffuseTexture = path;
        int n = 0;
        Do("Interior AI contact shadows", () =>
        {
            var objs = Scene.Objects.Where(o => o.Folder == InteriorFolder && o.Gta.GameArchetype != null && o.Gta.Role == GtaRole.Prop).ToList();
            foreach (var o in objs)
            {
                if (o.Mesh == null || o.Mesh.Faces.Count == 0) continue;
                var (mn, mx) = o.WorldBounds();
                // on the floor and big enough to cast one (not a lamp on a table, not a frame on a wall)
                float floorZ = iaOrigin.Z + (iaLayout?.Rooms.Select(r => r.Plan.FloorZ).DefaultIfEmpty(0).Min() ?? 0);
                if (mn.Z > floorZ + 0.12f) continue;
                if ((mx.X - mn.X) * (mx.Y - mn.Y) < 0.04f || mx.Z - mn.Z < 0.25f) continue;
                var r2 = DecalTools.FakeShadow(mn, mx, set);
                r2.Mesh.SetAllMaterial(mat.Id);
                var s = Scene.Add("shadow", r2.Mesh, new Vector3(r2.Position.X, r2.Position.Y, floorZ + 0.004f));
                s.Name = NextName("contact_shadow"); s.Folder = InteriorFolder;
                s.Gta.NoAutoCollision = true; s.Gta.Role = GtaRole.Shell;
                n++;
            }
        });
        return n;
    }
}
