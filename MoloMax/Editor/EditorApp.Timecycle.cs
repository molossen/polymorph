using System.Text.Json;
using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta;
using MoloMax.Core.Gta.Export;
using MoloMax.Core.Scenes;
using MoloMax.UI;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    string tcFolder;
    SceneObject tcLiveRoom;
    RoomAmbience tcSent;
    long tcSentAt;

    void RoomTimecyclePanel(MloLayout layout)
    {
        if (!Ui.Header("Custom ambience", ImGuiTreeNodeFlags.DefaultOpen)) { tcLiveRoom = null; return; }
        var room = layout.Rooms.FirstOrDefault(r => r.Source != null && r.Source.Id == ActiveId) ?? layout.Rooms[1];
        ImGui.PushID("room-timecycle");
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##room", room.Name))
        {
            foreach (var r in layout.Rooms.Skip(1))
                if (ImGui.Selectable(r.Name, r == room)) { SelectOnly(r.Source); room = r; }
            ImGui.EndCombo();
        }
        var obj = room.Source;
        if (tcLiveRoom != obj || obj.Gta.CustomTimecycle == null || Environment.TickCount64 - tcSentAt > 3500) tcLiveRoom = null;
        var gta = obj.Gta;
        void Set(RoomAmbience next) => Do("Room timecycle", () => gta.CustomTimecycle = next);
        if (gta.CustomTimecycle == null)
        {
            if (ImGui.Button(L.TL("Create a timecycle"), new Vector2(-1, 0))) Set(RoomAmbience.Balanced);
            ImGui.PopID();
            return;
        }

        float width = (ImGui.GetContentRegionAvail().X - 2 * ImGui.GetStyle().ItemSpacing.X) / 3;
        if (ImGui.Button(L.TL("Bright room"), new Vector2(width, 0))) Set(RoomAmbience.Bright);
        ImGui.SameLine();
        if (ImGui.Button(L.TL("Balanced room"), new Vector2(width, 0))) Set(RoomAmbience.Balanced);
        ImGui.SameLine();
        if (ImGui.Button(L.TL("Dark room"), new Vector2(width, 0))) Set(RoomAmbience.Dark);
        var a = gta.CustomTimecycle;
        void Slider(string label, float value, float max, Func<float, RoomAmbience> edit)
        {
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.52f);
            float percent = value * 100 / max;
            bool changed = ImGui.SliderFloat(L.TL(label), ref percent, 0, 100, "%.1f %%", ImGuiSliderFlags.AlwaysClamp);
            if (ImGui.IsItemActivated()) { Undo.Record("Room timecycle", Scene, false); Undo.EditDone(Scene); }
            if (changed) { gta.CustomTimecycle = edit(MathF.Round(percent * max / 100, 3)); Dirty = true; }
        }
        Slider("Natural light", a.Daylight, 1, n => a with { Daylight = n });
        Slider("Interior light", a.Interior, 2, n => a with { Interior = n });
        Slider("Contact shadows", a.Shadows, 12, n => a with { Shadows = n });
        Slider("Dark edges", a.Vignette, 1, n => a with { Vignette = n });
        Slider("Desaturation", a.Desaturation, 1, n => a with { Desaturation = n });
        Ui.TextWrapped("Export includes the room link, XML and fxmanifest.lua.");
        if (ImGui.Button(L.TL("Restore original timecycle"))) { tcLiveRoom = null; Set(null); }
        Ui.TextDisabled("FiveM   pm_tc_preview   |   ACE command.pmtc");
        if (ImGui.Button(L.TL(tcLiveRoom == null ? "Preview in FiveM" : "Stop FiveM preview")))
        {
            if (tcLiveRoom != null) tcLiveRoom = null;
            else
            {
                tcFolder ??= PickFolder(L.T("Select the running pm_tc_preview resource"));
                if (tcFolder != null && File.Exists(Path.Combine(tcFolder, "server.js")) &&
                    File.Exists(Path.Combine(tcFolder, "fxmanifest.lua")) && Path.GetFileName(tcFolder) == "pm_tc_preview")
                {
                    tcLiveRoom = obj;
                    tcSentAt = 0;
                }
                else { tcFolder = null; SetStatus(L.T("Select the running pm_tc_preview resource")); }
            }
        }
        if (tcLiveRoom != null && gta.CustomTimecycle != null)
        {
            Ui.TextWrapped("In FiveM, enter this room and type /pmtc. Keep this panel open.");
            try { SendTimecycle(room.Name, gta.CustomTimecycle); }
            catch (Exception ex) { tcLiveRoom = null; tcFolder = null; SetStatus(ex.Message); }
        }
        ImGui.PopID();
    }

    // One writer, one optional test resource. Closing the panel stops the heartbeat.
    void SendTimecycle(string room, RoomAmbience a)
    {
        long now = Environment.TickCount64;
        if (now - tcSentAt < (a == tcSent ? 750 : 80)) return;
        var json = JsonSerializer.Serialize(new { room, vars = a.Variables(), sent = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        var path = Path.Combine(tcFolder, "pm-live.json");
        File.WriteAllText(path + ".tmp", json);
        File.Move(path + ".tmp", path, true);
        tcSent = a;
        tcSentAt = now;
    }
}
