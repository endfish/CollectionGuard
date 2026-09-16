using CollectionGuard.Configuration;
using CollectionGuard.Localization;
using CollectionGuard.Models;
using CollectionGuard.Services;
using CollectionGuard.Windows;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace CollectionGuard;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/collectionguard";
    private const string CommandAlias = "/cg";

    [PluginService]
    internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    [PluginService]
    internal static ICommandManager CommandManager { get; private set; } = null!;

    [PluginService]
    internal static IDataManager DataManager { get; private set; } = null!;

    [PluginService]
    internal static IGameGui GameGui { get; private set; } = null!;

    [PluginService]
    internal static IClientState ClientState { get; private set; } = null!;

    [PluginService]
    internal static IFramework Framework { get; private set; } = null!;

    [PluginService]
    internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;

    [PluginService]
    internal static IChatGui ChatGui { get; private set; } = null!;

    [PluginService]
    internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("CollectionGuard");
    private readonly HintRenderer hintRenderer;
    private readonly CollectionWindowScanner scanner;
    private readonly AddonDiagnostics addonDiagnostics;

    public Plugin()
    {
        this.Configuration = PluginInterface.GetPluginConfig() as PluginConfiguration ?? new PluginConfiguration();
        this.Configuration.Normalize();
        UiText.Language = this.Configuration.Language;

        this.SheetService = new CollectionSheetService(DataManager, Log);
        this.SheetService.EnsureLoaded();
        this.StateService = new StorageStateService(this.SheetService, Log);
        this.StateService.Refresh(force: true);

        this.addonDiagnostics = new AddonDiagnostics(Log);
        this.scanner = new CollectionWindowScanner(
            AddonLifecycle,
            GameGui,
            this.SheetService,
            this.StateService,
            this.Configuration,
            Log);
        this.hintRenderer = new HintRenderer(this.Configuration, this.StateService);

        this.ConfigWindow = new ConfigWindow(this);
        this.DiagnosticsWindow = new DiagnosticsWindow(this) { IsOpen = this.Configuration.DebugPanel };
        this.StatusWindow = new StatusWindow(this) { IsOpen = this.Configuration.StatusPanel };
        this.windowSystem.AddWindow(this.ConfigWindow);
        this.windowSystem.AddWindow(this.DiagnosticsWindow);
        this.windowSystem.AddWindow(this.StatusWindow);

        var commandInfo = new CommandInfo(this.OnCommand) { HelpMessage = UiText.Get("CommandHelp") };
        CommandManager.AddHandler(CommandName, commandInfo);
        CommandManager.AddHandler(CommandAlias, commandInfo);

        PluginInterface.UiBuilder.Draw += this.OnDraw;
        PluginInterface.UiBuilder.OpenConfigUi += this.OpenConfigWindow;
        PluginInterface.UiBuilder.OpenMainUi += this.OpenConfigWindow;
        Framework.Update += this.OnFrameworkUpdate;

        Log.Information(UiText.Get("Initialized"));
        if (this.Configuration.NotifyOnLoad)
            ChatGui.Print(UiText.Get("ChatLoaded"), "CollectionGuard");
    }

    public PluginConfiguration Configuration { get; }

    public CollectionSheetService SheetService { get; }

    public StorageStateService StateService { get; }

    public ConfigWindow ConfigWindow { get; }

    public DiagnosticsWindow DiagnosticsWindow { get; }

    public StatusWindow StatusWindow { get; }

    public ScannedWindow LastArmoireSnapshot => this.scanner.ArmoireSnapshot;

    public ScannedWindow LastPickerSnapshot => this.scanner.DresserSnapshot;

    public bool ArmoireAddonFound { get; private set; }

    public bool ArmoireAddonVisible { get; private set; }

    public bool PickerAddonFound { get; private set; }

    public bool PickerAddonVisible { get; private set; }

    public bool OverlayBlockedByGame { get; private set; }

    public string ScanDisabledNote
    {
        get
        {
            if (this.Configuration.ScanningPaused)
                return "扫描已暂停（/cg pause 可恢复）";

            var parts = new List<string>();
            if (this.scanner.ArmoireDisabled)
                parts.Add("收藏柜界面");
            if (this.scanner.DresserDisabled)
                parts.Add("幻化柜存入列表");
            if (this.StateService.DisabledNote.Length > 0)
                parts.Add(this.StateService.DisabledNote);
            return parts.Count == 0 ? string.Empty : $"已停用：{string.Join("、", parts)}";
        }
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= this.OnDraw;
        PluginInterface.UiBuilder.OpenConfigUi -= this.OpenConfigWindow;
        PluginInterface.UiBuilder.OpenMainUi -= this.OpenConfigWindow;
        Framework.Update -= this.OnFrameworkUpdate;
        this.scanner.Dispose();
        this.windowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(CommandName);
        CommandManager.RemoveHandler(CommandAlias);
    }

    public void DrawDataStatusLines()
    {
        ImGui.TextUnformatted($"{UiText.Get("DebugArmoireLoaded")}: {this.StateService.ArmoireKnown}");
        ImGui.TextUnformatted($"{UiText.Get("DebugDresserLoaded")}: {this.StateService.DresserKnown}");
        ImGui.TextUnformatted($"{UiText.Get("DebugDresserSlots")}: {this.StateService.DresserOccupiedSlots}");
    }

    public void DumpOpenAddons(string reason)
    {
        var count = this.addonDiagnostics.LogOpenAddons(reason);
        ChatGui.Print(UiText.Format("DumpAddonsDone", count), "CollectionGuard");
    }

    private void OpenConfigWindow() => this.ConfigWindow.IsOpen = true;

    private void OnCommand(string command, string args)
    {
        var argument = args.Trim();
        if (argument.Equals("addons", StringComparison.OrdinalIgnoreCase)
            || argument.Equals("界面", StringComparison.Ordinal))
        {
            this.DumpOpenAddons("命令");
            return;
        }

        if (argument.Equals("panel", StringComparison.OrdinalIgnoreCase))
        {
            this.StatusWindow.Toggle();
            this.Configuration.StatusPanel = this.StatusWindow.IsOpen;
            this.Configuration.Save(PluginInterface);
            return;
        }

        if (argument.Equals("pause", StringComparison.OrdinalIgnoreCase)
            || argument.Equals("暂停", StringComparison.Ordinal))
        {
            this.Configuration.ScanningPaused = !this.Configuration.ScanningPaused;
            this.Configuration.Save(PluginInterface);
            ChatGui.Print(
                this.Configuration.ScanningPaused ? UiText.Get("ScanPausedOn") : UiText.Get("ScanPausedOff"),
                "CollectionGuard");
            return;
        }

        if (argument.Equals("debug", StringComparison.OrdinalIgnoreCase))
        {
            this.DiagnosticsWindow.Toggle();
            this.Configuration.DebugPanel = this.DiagnosticsWindow.IsOpen;
            this.Configuration.Save(PluginInterface);
            return;
        }

        this.ConfigWindow.Toggle();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (ClientState.IsLoggedIn)
            this.StateService.Refresh();
    }

    private void OnDraw()
    {
        this.windowSystem.Draw();
        if (!ClientState.IsLoggedIn)
            return;

        this.UpdateAddonPresence();
        this.OverlayBlockedByGame = this.scanner.IsGameOverlayBlocking();
        if (!this.Configuration.ScanningPaused && !this.OverlayBlockedByGame)
        {
            this.hintRenderer.BeginFrame();
            if (this.ArmoireAddonVisible)
                this.hintRenderer.Draw(this.LastArmoireSnapshot);
            if (this.PickerAddonVisible)
                this.hintRenderer.Draw(this.LastPickerSnapshot);
            this.hintRenderer.EndFrame();
        }

        if (this.Configuration.StatusPanel || this.Configuration.VerboseLogging)
            this.addonDiagnostics.TrackCandidates(this.Configuration.VerboseLogging);
    }

    private void UpdateAddonPresence()
    {
        var armoire = GameGui.GetAddonByName(CollectionWindowScanner.ArmoireAddonName, 1);
        this.ArmoireAddonFound = !armoire.IsNull;
        this.ArmoireAddonVisible = !armoire.IsNull && armoire.IsVisible;

        var picker = GameGui.GetAddonByName(CollectionWindowScanner.DresserPickerAddonName, 1);
        this.PickerAddonFound = !picker.IsNull;
        this.PickerAddonVisible = !picker.IsNull && picker.IsVisible;
    }
}
