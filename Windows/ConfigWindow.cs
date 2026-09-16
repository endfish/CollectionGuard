using CollectionGuard.Localization;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace CollectionGuard.Windows;

public sealed class ConfigWindow : Window
{
    private readonly Plugin plugin;

    public ConfigWindow(Plugin plugin)
        : base($"{UiText.Get("Title")}###CollectionGuardConfig")
    {
        this.plugin = plugin;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(400f, 260f),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        this.Size = new Vector2(470f, 390f);
    }

    public override void Draw()
    {
        this.WindowName = $"{UiText.Get("Title")}###CollectionGuardConfig";
        var configuration = this.plugin.Configuration;
        var changed = false;

        ImGui.TextUnformatted(UiText.Get("SectionGeneral"));
        ImGui.Separator();

        ImGui.SetNextItemWidth(160f);
        var language = (int)configuration.Language;
        if (ImGui.Combo(UiText.Get("Language"), ref language, $"{UiText.Get("Chinese")}\0{UiText.Get("English")}\0"))
        {
            configuration.Language = language == 1 ? UiLanguage.English : UiLanguage.Chinese;
            UiText.Language = configuration.Language;
            changed = true;
        }

        var showHover = configuration.ShowHoverHint;
        if (ImGui.Checkbox(UiText.Get("ShowHoverHint"), ref showHover))
        {
            configuration.ShowHoverHint = showHover;
            changed = true;
        }

        var thickness = configuration.MarkerThickness;
        ImGui.SetNextItemWidth(220f);
        if (ImGui.SliderFloat(UiText.Get("MarkerThickness"), ref thickness, 2f, 6f, "%.1f px"))
        {
            configuration.MarkerThickness = thickness;
            changed = true;
        }

        ImGui.TextDisabled(UiText.Get("MarkerHint"));

        ImGui.Spacing();
        ImGui.TextUnformatted(UiText.Get("SectionWindows"));
        ImGui.Separator();

        changed |= Checkbox(UiText.Get("MarkArmoire"), configuration.MarkArmoire, value => configuration.MarkArmoire = value);
        changed |= Checkbox(UiText.Get("MarkDresserPicker"), configuration.MarkDresserPicker, value => configuration.MarkDresserPicker = value);
        changed |= Checkbox(UiText.Get("MarkArmoireInDresser"), configuration.MarkArmoireInDresser, value => configuration.MarkArmoireInDresser = value);

        ImGui.Spacing();
        ImGui.TextUnformatted(UiText.Get("SectionDebug"));
        ImGui.Separator();

        var statusPanel = configuration.StatusPanel;
        if (ImGui.Checkbox(UiText.Get("StatusPanel"), ref statusPanel))
        {
            configuration.StatusPanel = statusPanel;
            this.plugin.StatusWindow.IsOpen = statusPanel;
            changed = true;
        }

        changed |= Checkbox(UiText.Get("ScanPaused"), configuration.ScanningPaused, value => configuration.ScanningPaused = value);
        changed |= Checkbox(UiText.Get("NotifyOnLoad"), configuration.NotifyOnLoad, value => configuration.NotifyOnLoad = value);

        var debugPanel = configuration.DebugPanel;
        if (ImGui.Checkbox(UiText.Get("DebugPanel"), ref debugPanel))
        {
            configuration.DebugPanel = debugPanel;
            this.plugin.DiagnosticsWindow.IsOpen = debugPanel;
            changed = true;
        }

        changed |= Checkbox(UiText.Get("VerboseLogging"), configuration.VerboseLogging, value => configuration.VerboseLogging = value);

        if (changed)
            configuration.Save(Plugin.PluginInterface);

        ImGui.Spacing();
        ImGui.Separator();
        this.plugin.DrawDataStatusLines();
    }

    private static bool Checkbox(string label, bool current, Action<bool> assign)
    {
        var value = current;
        if (!ImGui.Checkbox(label, ref value))
            return false;

        assign(value);
        return true;
    }
}
