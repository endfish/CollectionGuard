using CollectionGuard.Localization;
using CollectionGuard.Models;
using CollectionGuard.Services;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace CollectionGuard.Windows;

public sealed class StatusWindow : Window
{
    private readonly Plugin plugin;

    public StatusWindow(Plugin plugin)
        : base($"{UiText.Get("Title")} · {UiText.Get("StatusPanelTitle")}###CollectionGuardStatus")
    {
        this.plugin = plugin;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(380f, 150f),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        this.Size = new Vector2(500f, 250f);
    }

    public override void Draw()
    {
        this.WindowName = $"{UiText.Get("Title")} · {UiText.Get("StatusPanelTitle")}###CollectionGuardStatus";
        if (ImGui.SmallButton(UiText.Get("DumpAddons")))
            this.plugin.DumpOpenAddons("状态面板");
        ImGui.SameLine();
        if (ImGui.SmallButton(UiText.Get("OpenDiagnostics")))
            this.plugin.DiagnosticsWindow.IsOpen = true;
        ImGui.SameLine();
        if (ImGui.SmallButton(UiText.Get("OpenSettings")))
            this.plugin.ConfigWindow.IsOpen = true;

        ImGui.Separator();
        this.DrawAddonLine(
            UiText.Get("WindowArmoire"),
            CollectionWindowScanner.ArmoireAddonName,
            this.plugin.ArmoireAddonFound,
            this.plugin.ArmoireAddonVisible,
            this.plugin.LastArmoireSnapshot);
        this.DrawAddonLine(
            UiText.Get("WindowDresserPicker"),
            CollectionWindowScanner.DresserPickerAddonName,
            this.plugin.PickerAddonFound,
            this.plugin.PickerAddonVisible,
            this.plugin.LastPickerSnapshot);

        ImGui.Separator();
        var state = this.plugin.StateService.Current;
        ImGui.TextUnformatted($"{UiText.Get("DataArmoire")}: {Describe(state.ArmoireKnown)} · v{state.Version}");
        ImGui.TextUnformatted(
            $"{UiText.Get("DataDresser")}: {Describe(state.DresserKnown)}"
            + $"   {UiText.Get("DresserSlots")}={state.DresserOccupiedSlots}"
            + $"   {UiText.Get("DresserSets")}={state.DresserSetCount}");

        if (!this.plugin.SheetService.Loaded)
            ImGui.TextColored(new Vector4(1f, 0.5f, 0.5f, 1f), $"数据表: {this.plugin.SheetService.LoadError ?? "未载入"}");
        if (this.plugin.OverlayBlockedByGame)
            ImGui.TextDisabled(UiText.Get("OverlayBlocked"));
        if (this.plugin.ScanDisabledNote is { Length: > 0 } disabled)
            ImGui.TextColored(new Vector4(1f, 0.6f, 0.4f, 1f), disabled);

        ImGui.Separator();
        ImGui.TextDisabled(UiText.Get("StatusHint"));
    }

    private void DrawAddonLine(string label, string addonName, bool found, bool visible, ScannedWindow snapshot)
    {
        var state = !found ? UiText.Get("NotFound") : !visible ? UiText.Get("FoundHidden") : UiText.Get("FoundVisible");
        var color = !found
            ? new Vector4(1f, 0.55f, 0.45f, 1f)
            : !visible ? new Vector4(1f, 0.85f, 0.45f, 1f) : new Vector4(0.6f, 0.9f, 0.6f, 1f);
        ImGui.TextUnformatted($"{label} ({addonName}):");
        ImGui.SameLine();
        ImGui.TextColored(color, state);

        if (!found || (snapshot.Summary.Length == 0 && snapshot.Note.Length == 0))
            return;

        ImGui.Indent();
        ImGui.TextDisabled(snapshot.Summary.Length > 0 ? snapshot.Summary : snapshot.Note);
        ImGui.Unindent();
    }

    private static string Describe(bool known) => UiText.Get(known ? "DataLoaded" : "DataNotLoaded");
}
