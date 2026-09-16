using CollectionGuard.Localization;
using CollectionGuard.Models;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace CollectionGuard.Windows;

/// <summary>仅显示已清洗文本、数值状态与几何；绝不保存或显示原生地址。</summary>
public sealed class DiagnosticsWindow : Window
{
    private readonly Plugin plugin;

    public DiagnosticsWindow(Plugin plugin)
        : base($"{UiText.Get("DebugTitle")}###CollectionGuardDebug")
    {
        this.plugin = plugin;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(560f, 300f),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        this.Size = new Vector2(800f, 560f);
    }

    public override void Draw()
    {
        this.WindowName = $"{UiText.Get("DebugTitle")}###CollectionGuardDebug";
        var sheets = this.plugin.SheetService;
        var state = this.plugin.StateService.Current;

        ImGui.TextUnformatted($"{UiText.Get("DebugSheets")}: cabinet={sheets.CabinetEntryCount}, outfits={sheets.SetItemCount}, pieces={sheets.SetLookupCount}");
        ImGui.TextUnformatted($"snapshot=v{state.Version} armoire={state.ArmoireKnown}/{state.ArmoireBits.Length}B dresser={state.DresserKnown}/{state.DresserOccupiedSlots}");
        if (state.OutfitMissingMasks.Count > 0)
        {
            ImGui.TextDisabled("outfit missing masks: " + string.Join(", ", state.OutfitMissingMasks.Take(10).Select(static pair => $"#{pair.Key}=0x{pair.Value:X3}")));
        }

        ImGui.Separator();
        this.DrawSnapshot(this.plugin.LastArmoireSnapshot);
        this.DrawSnapshot(this.plugin.LastPickerSnapshot);
    }

    private void DrawSnapshot(ScannedWindow window)
    {
        ImGui.Spacing();
        ImGui.TextUnformatted($"{window.AddonName}: window=v{window.Version}, state=v{window.StateVersion}, rows={window.Rows.Count}, marks={window.MarkedCount}");
        ImGui.TextDisabled($"ambiguous={window.AmbiguousCount} skipped={window.SkippedCount} disabled={window.DisabledCount}");
        foreach (var line in window.Diagnostics)
            ImGui.TextDisabled(line);

        if (window.Rows.Count == 0)
        {
            if (window.Note.Length > 0)
                ImGui.TextDisabled(window.Note);
            return;
        }

        if (!ImGui.BeginTable($"rows-{window.AddonName}", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit))
            return;

        ImGui.TableSetupColumn("#");
        ImGui.TableSetupColumn(UiText.Get("DebugRowText"));
        ImGui.TableSetupColumn(UiText.Get("DebugRowItem"));
        ImGui.TableSetupColumn(UiText.Get("DebugRowPlace"));
        ImGui.TableSetupColumn("method / disabled");
        ImGui.TableSetupColumn("geometry");
        ImGui.TableHeadersRow();

        foreach (var row in window.Rows)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(row.SourceIndex.ToString());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(row.RowText);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(row.Status.ItemId.ToString());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(row.Status.DescribePlace());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{row.ResolutionMethod} / {row.GameDisabled}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{row.Rect.Left:0},{row.Rect.Top:0} {row.Rect.Width:0}x{row.Rect.Height:0}");
        }

        ImGui.EndTable();
    }
}
