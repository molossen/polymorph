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
    bool tcRevealSetup;
    string tcFolder, tcConfig, tcSetupPanel, tcSetupMessage;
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
        TimecycleSetup("room");
        if (ImGui.Button(L.TL(tcLiveRoom == null ? "Preview in FiveM" : "Stop FiveM preview")))
        {
            if (tcLiveRoom != null) tcLiveRoom = null;
            else
            {
                tcFolder = CurrentPreviewFolder();
                if (tcFolder == null)
                {
                    BeginTimecycleSetup("room");
                }
                else
                {
                    tcLiveRoom = obj;
                    tcSentAt = 0;
                }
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

    void ChangeServerResources(string path)
    {
        if (Settings.ServerResourcesFolder == path) return;
        tcLiveRoom = null;
        tcSetupPanel = tcSetupMessage = tcFolder = tcConfig = null;
        Settings.TimecycleResourceFolder = Settings.TimecycleServerConfig = null;
        Settings.ServerResourcesFolder = path;
        Settings.Save();
    }

    string CurrentPreviewFolder()
    {
        if (TimecycleInstaller.Installed(tcFolder)) return tcFolder;
        if (TimecycleInstaller.Installed(Settings.TimecycleResourceFolder)) return Settings.TimecycleResourceFolder;
        var cfg = TimecycleInstaller.FindConfig(Settings.ServerResourcesFolder);
        if (cfg == null) return null;
        var folder = Path.Combine(Path.GetDirectoryName(cfg), "resources", TimecycleInstaller.Name);
        return TimecycleInstaller.Installed(folder) ? folder : null;
    }

    void BeginTimecycleSetup(string panel)
    {
        tcRevealSetup = true;
        tcSetupPanel = panel;
        tcSetupMessage = null;
        tcConfig = TimecycleInstaller.FindConfig(Settings.TimecycleServerConfig)
            ?? TimecycleInstaller.FindConfig(Settings.ServerResourcesFolder)
            ?? TimecycleInstaller.FindConfig(tcFolder);
    }

    void InstallTimecyclePreview(string config)
    {
        var result = TimecycleInstaller.Install(Path.Combine(AppContext.BaseDirectory, "Assets", TimecycleInstaller.Name), config);
        tcLiveRoom = null;
        tcFolder = Settings.TimecycleResourceFolder = result.Folder;
        Settings.TimecycleServerConfig = config;
        Settings.Save();
        tcSetupPanel = null;
        tcSetupMessage = result.AddedResource || result.Backup != null
            ? L.T("Ready for the next server start. No restart was triggered.")
            : L.T("Already installed and configured.");
        if (result.Backup != null) tcSetupMessage += "\n" + L.T("Backup") + "  " + Path.GetFileName(result.Backup);
    }

    void TimecycleSetup(string panel)
    {
        ImGui.PushID("preview-setup-" + panel);
        if (tcSetupPanel != panel)
        {
            if (ImGui.Button(L.TL("Install FiveM preview (pm_tc_preview)"), new Vector2(-1, 0))) BeginTimecycleSetup(panel);
        }
        if (tcSetupPanel == panel)
        {
            Ui.TextWrapped("Install pm_tc_preview under resources and back up the selected config before editing it. Existing /pmtc permissions take priority. Otherwise group.admin gets access.");
            if (!string.IsNullOrEmpty(tcConfig)) Ui.TextWrapped(tcConfig);
            if (ImGui.Button(L.TL("Choose .cfg")))
            {
                using var d = new System.Windows.Forms.OpenFileDialog
                {
                    Filter = "FiveM (*.cfg)|*.cfg", InitialDirectory = Path.GetDirectoryName(tcConfig ?? ""), CheckFileExists = true
                };
                if (ShowFileDialog(d) == System.Windows.Forms.DialogResult.OK) { tcConfig = d.FileName; tcSetupMessage = null; }
                Input.ReleaseAllKeys();
            }
            ImGui.SameLine();
            ImGui.BeginDisabled(string.IsNullOrEmpty(tcConfig));
            if (ImGui.Button(L.TL("Install and configure")))
            {
                try { InstallTimecyclePreview(tcConfig); }
                catch (Exception ex) { tcSetupMessage = ex.Message; }
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            if (ImGui.Button(L.TL("Cancel##tcsetup"))) { tcSetupPanel = null; tcSetupMessage = null; }
            if (tcSetupPanel != null && ImGui.Button(L.TL("Use an existing pm_tc_preview folder")))
            {
                var folder = PickFolder(L.T("Select the running pm_tc_preview resource"));
                if (TimecycleInstaller.Installed(folder))
                {
                    tcLiveRoom = null;
                    tcFolder = Settings.TimecycleResourceFolder = folder;
                    Settings.TimecycleServerConfig = TimecycleInstaller.FindConfig(folder);
                    Settings.Save();
                    tcSetupPanel = tcSetupMessage = null;
                }
                else if (folder != null) tcSetupMessage = L.T("Select the running pm_tc_preview resource");
            }
        }
        if (tcSetupPanel == panel && tcRevealSetup) { ImGui.SetScrollHereY(0.85f); tcRevealSetup = false; }
        if (tcSetupMessage != null) Ui.TextWrapped(tcSetupMessage);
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
