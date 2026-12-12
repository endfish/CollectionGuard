using CollectionGuard.Configuration;
using CollectionGuard.Models;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Memory;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace CollectionGuard.Services;

/// <summary>
/// 在目标窗口完成绘制后复制可验证的行数据；跨帧快照不保存任何原生地址。
/// </summary>
public sealed unsafe class CollectionWindowScanner : IDisposable
{
    public const string ArmoireAddonName = "Cabinet";
    public const string DresserPickerAddonName = "MiragePrismPrismBoxCrystallize";

    private const int ArmoireCapacity = 140;
    private const int DresserCandidateCapacity = 140;
    private const int TreeItemCapacity = 800;

    private static readonly string[] BlockingAddons =
    [
        "SelectYesno",
        "SelectString",
        "SelectOk",
        "SelectIconString",
        "SelectIconStringTitle",
        "ContextMenu",
        "ContextMenuTitle",
    ];

    private readonly IAddonLifecycle lifecycle;
    private readonly IClientState clientState;
    private readonly IGameGui gameGui;
    private readonly CollectionSheetService sheets;
    private readonly StorageStateService state;
    private readonly PluginConfiguration configuration;
    private readonly IPluginLog log;

    private ScannedWindow armoireSnapshot = ScannedWindow.Empty(StorageWindowKind.Armoire, ArmoireAddonName);
    private ScannedWindow dresserSnapshot = ScannedWindow.Empty(StorageWindowKind.DresserPicker, DresserPickerAddonName);
    private long snapshotVersion;
    private bool armoireDisabled;
    private bool dresserDisabled;
    private string lastDresserResult = string.Empty;
    private long lastDresserLogTick;

    public CollectionWindowScanner(
        IAddonLifecycle lifecycle,
        IClientState clientState,
        IGameGui gameGui,
        CollectionSheetService sheets,
        StorageStateService state,
        PluginConfiguration configuration,
        IPluginLog log)
    {
        this.lifecycle = lifecycle;
        this.clientState = clientState;
        this.gameGui = gameGui;
        this.sheets = sheets;
        this.state = state;
        this.configuration = configuration;
        this.log = log;

        lifecycle.RegisterListener(AddonEvent.PostDraw, ArmoireAddonName, this.OnArmoirePostDraw);
        lifecycle.RegisterListener(AddonEvent.PostDraw, DresserPickerAddonName, this.OnDresserPostDraw);
        lifecycle.RegisterListener(AddonEvent.PreFinalize, [ArmoireAddonName, DresserPickerAddonName], this.OnPreFinalize);
    }

    public ScannedWindow ArmoireSnapshot => Volatile.Read(ref this.armoireSnapshot);

    public ScannedWindow DresserSnapshot => Volatile.Read(ref this.dresserSnapshot);

    public bool ArmoireDisabled => this.armoireDisabled;

    public bool DresserDisabled => this.dresserDisabled;

    private bool Diagnose => this.configuration.DebugPanel || this.configuration.VerboseLogging;

    public void Dispose()
    {
        this.lifecycle.UnregisterListener(this.OnArmoirePostDraw, this.OnDresserPostDraw, this.OnPreFinalize);
        this.ClearArmoire();
        this.ClearDresser();
    }

    public bool IsGameOverlayBlocking()
    {
        foreach (var name in BlockingAddons)
        {
            var addon = this.gameGui.GetAddonByName(name, 1);
            if (!addon.IsNull && addon.IsVisible)
                return true;
        }

        return false;
    }

    private void OnArmoirePostDraw(AddonEvent type, AddonArgs args)
    {
        if (this.armoireDisabled || this.configuration.ScanningPaused)
        {
            this.ClearArmoire();
            return;
        }

        try
        {
            Volatile.Write(ref this.armoireSnapshot, this.ScanArmoire(args));
        }
        catch (Exception ex)
        {
            this.armoireDisabled = true;
            this.ClearArmoire();
            this.log.Error(ex, "[CollectionGuard] 收藏柜扫描发生托管异常，本次登录内已停用该模块。");
        }
    }

    private void OnDresserPostDraw(AddonEvent type, AddonArgs args)
    {
        if (this.dresserDisabled || this.configuration.ScanningPaused)
        {
            this.ClearDresser();
            return;
        }

        try
        {
            var snapshot = this.ScanDresser(args);
            Volatile.Write(ref this.dresserSnapshot, snapshot);
            var result = snapshot.Note.Length > 0 ? snapshot.Note
                : $"行={snapshot.Rows.Count} 标记={snapshot.MarkedCount} 跳过={snapshot.SkippedCount} 幻化柜已载入={this.state.DresserKnown}";
            var now = Environment.TickCount64;
            if (result != this.lastDresserResult && now - this.lastDresserLogTick >= 2000)
            {
                this.lastDresserResult = result;
                this.lastDresserLogTick = now;
                this.log.Information("[CollectionGuard] 幻化柜扫描：{0}", result);
            }
        }
        catch (Exception ex)
        {
            this.dresserDisabled = true;
            this.ClearDresser();
            this.log.Error(ex, "[CollectionGuard] 幻化柜存入列表扫描发生托管异常，本次登录内已停用该模块。");
        }
    }

    private void OnPreFinalize(AddonEvent type, AddonArgs args)
    {
        if (string.Equals(args.AddonName, ArmoireAddonName, StringComparison.Ordinal))
            this.ClearArmoire();
        else if (string.Equals(args.AddonName, DresserPickerAddonName, StringComparison.Ordinal))
            this.ClearDresser();
    }

    private ScannedWindow ScanArmoire(AddonArgs args)
    {
        var version = Interlocked.Increment(ref this.snapshotVersion);
        if (!this.clientState.IsLoggedIn || args.Addon.IsNull || !args.Addon.IsVisible)
            return ScannedWindow.Empty(StorageWindowKind.Armoire, ArmoireAddonName, version);

        this.state.Refresh();
        var addon = (AddonCabinet*)args.Addon.Address;
        var list = addon->ItemList;
        var uiScale = ResolveUiScale(args);
        if (!ValidateList(list, ArmoireCapacity)
            || !TryGetComponentRect(list, uiScale, out var listRect)
            || !TryGetContentRect(list, listRect, uiScale, out var contentRect)
            || list->ScrollOffset >= list->ItemHeight
            || list->ColumnCount != 1
            || !TryGetWindowRect(args, out var windowRect))
        {
            return InvalidSnapshot(StorageWindowKind.Armoire, ArmoireAddonName, version, "列表几何或计数校验失败");
        }

        var listLength = Math.Clamp(list->ListLength, 0, ArmoireCapacity);
        var firstVisible = list->FirstVisibleItemIndex;
        if (firstVisible < 0 || (listLength > 0 && firstVisible >= listLength))
            return InvalidSnapshot(StorageWindowKind.Armoire, ArmoireAddonName, version, "首行索引尚未就绪");
        var visibleCount = list->VisibleRowCount is > 0 and <= ArmoireCapacity
            ? list->VisibleRowCount + 2
            : ArmoireCapacity;
        var rowHeight = ResolveRowHeight(list) * uiScale;
        // CabinetStore.uld 的装备行原点是 (0, 0)。BaseScrollOffset 是末页余量，不是上边距。
        var y = CollectionGuardLogic.GetListRowTop(listRect.Top, 0, ResolveRowHeight(list), list->ScrollOffset, uiScale);
        var rows = new List<ScannedRow>(Math.Min(visibleCount, listLength));
        var skipped = 0;
        var snapshot = this.state.Current;
        var slots = addon->ItemSlots;

        for (var index = firstVisible; index < listLength && index < firstVisible + visibleCount; index++)
        {
            var top = y;
            y += rowHeight;
            var clipped = new ScreenRect(contentRect.Left, top, contentRect.Right, top + rowHeight).Intersect(contentRect);
            if (!clipped.IsValid)
                continue;

            var cleanRowText = CollectionSheetService.Compact(ReadUtf8(in slots[index].Name));
            if (cleanRowText.Length == 0
                || !this.sheets.TryResolveCabinetByExactName(cleanRowText, out var cabinetRowId, out var itemId))
            {
                skipped++;
                continue;
            }

            var name = this.sheets.GetItemName(itemId);
            var inArmoire = snapshot.ArmoireKnown && this.state.IsCabinetRowStored(cabinetRowId);
            var status = this.state.BuildStatus(itemId, name);
            if (status.InArmoire != inArmoire)
                status = status with { InArmoire = inArmoire };

            rows.Add(new ScannedRow(
                index,
                cleanRowText,
                status,
                clipped,
                inArmoire ? RowMark.Armoire : RowMark.None,
                "exact-name",
                false));
        }

        var diagnostics = this.Diagnose
            ? new[]
            {
                $"state=v{snapshot.Version} known={snapshot.ArmoireKnown} bits={snapshot.ArmoireBits.Length}",
                $"geometry=first:{firstVisible} base:{list->BaseScrollOffset} scroll:{list->ScrollOffset} height:{rowHeight:0.##} scale:{uiScale:0.##}",
                $"resolution=exact-name:{rows.Count} skipped:{skipped}",
            }
            : Array.Empty<string>();

        return new ScannedWindow
        {
            Kind = StorageWindowKind.Armoire,
            AddonName = ArmoireAddonName,
            Version = version,
            StateVersion = snapshot.Version,
            UpdatedAtTick = Environment.TickCount64,
            WindowRect = windowRect,
            ListRect = listRect,
            Rows = rows.ToArray(),
            Diagnostics = diagnostics,
            SkippedCount = skipped,
            Summary = $"行={rows.Count} 标记={rows.Count(static row => row.Marked)} 跳过={skipped} 状态=v{snapshot.Version}",
        };
    }

    private ScannedWindow ScanDresser(AddonArgs args)
    {
        var version = Interlocked.Increment(ref this.snapshotVersion);
        if (!this.clientState.IsLoggedIn || args.Addon.IsNull || !args.Addon.IsVisible)
            return ScannedWindow.Empty(StorageWindowKind.DresserPicker, DresserPickerAddonName, version);

        this.state.Refresh();
        if (!TryGetWindowRect(args, out var windowRect))
            return InvalidSnapshot(StorageWindowKind.DresserPicker, DresserPickerAddonName, version, "窗口几何校验失败");

        var uiScale = ResolveUiScale(args);
        ScannedWindow InvalidDresserList(string note)
            => InvalidSnapshot(StorageWindowKind.DresserPicker, DresserPickerAddonName, version, note, windowRect, uiScale);

        var addon = (AddonMiragePrismPrismBoxCrystallize*)args.Addon.Address;
        var tree = addon->ItemTreeList;
        var list = (AtkComponentList*)tree;
        if (tree == null
            || list->ListLength is < 0 or > TreeItemCapacity
            || list->ScrollOffset < 0
            || !TryGetComponentRect(list, uiScale, out var listRect)
            || !TryGetTreeContentRect(list, listRect, uiScale, out var contentRect))
        {
            return InvalidDresserList(
                tree == null ? "树列表尚未载入" : $"树列表几何或计数校验失败：length={list->ListLength} first={list->FirstVisibleItemIndex} width={list->ItemWidth} height={list->ItemHeight} scroll={list->ScrollOffset} bar={list->IsScrollBarVisible}");
        }

        var itemVector = tree->Items;
        if (!CollectionGuardLogic.TryGetVectorCount(
                (ulong)itemVector.First, (ulong)itemVector.Last, (ulong)itemVector.End,
                sizeof(nint), TreeItemCapacity, out var treeCount)
            || tree->ItemCount != treeCount)
            return InvalidDresserList($"树列表项数量校验失败：vector={treeCount} items={tree->ItemCount}");

        if (tree->LayoutRefreshPending)
            return InvalidDresserList("树列表正在更新布局");
        if (tree->MaxScrollPosition > TreeItemCapacity * 200 || list->ScrollOffset > tree->MaxScrollPosition)
            return InvalidDresserList("树列表滚动范围校验失败");

        var agent = (AgentMiragePrismPrismBox*)this.gameGui.GetAgentById((int)AgentId.MiragePrismPrismBox).Address;
        if (agent == null || !agent->IsDataLoaded || agent->Data == null)
            return InvalidDresserList("候选装备数据未载入");

        var data = agent->Data;
        var nativeCandidates = data->CrystallizeItems;
        var candidateCount = (int)data->CrystallizeItemCount;
        if (candidateCount < 0 || candidateCount > Math.Min(nativeCandidates.Length, DresserCandidateCapacity))
            return InvalidDresserList("候选装备数量越界");
        var candidates = new Candidate[candidateCount];
        var names = new Dictionary<string, HashSet<uint>>(StringComparer.Ordinal);
        for (var i = 0; i < candidateCount; i++)
        {
            var itemId = CollectionSheetService.NormalizeItemId(nativeCandidates[i].ItemId);
            var itemName = this.sheets.GetItemName(itemId);
            var cleanName = CollectionSheetService.Compact(itemName);
            candidates[i] = new Candidate(itemId, itemName, cleanName);
            if (itemId == 0 || cleanName.Length == 0)
                continue;

            if (!names.TryGetValue(cleanName, out var ids))
            {
                ids = [];
                names[cleanName] = ids;
            }

            ids.Add(itemId);
        }

        var rows = new List<ScannedRow>(64);
        var skipped = 0;
        var ambiguous = 0;
        var disabled = 0;
        var indexMatches = 0;
        var nameMatches = 0;
        var snapshot = this.state.Current;

        var metrics = new LogicalRowMetric[treeCount];
        for (var index = 0; index < treeCount; index++)
        {
            var item = itemVector[index].Value;
            if (item == null)
                return InvalidDresserList("树列表含空条目");
            if ((item->State & TreeListItemState.Expanding) != 0)
                return InvalidDresserList("树列表正在展开或折叠");
            if (item->IsHidden)
            {
                metrics[index] = new LogicalRowMetric(0, true, false);
                continue;
            }

            if (item->Height is <= 1 or >= 200)
                return InvalidDresserList("树列表行高校验失败");
            var height = item->Height;
            var heading = (item->Type & (TreeListItemType.Group | TreeListItemType.SectionHeader)) != 0;
            metrics[index] = new LogicalRowMetric(height, false, heading);
        }

        // AtkComponentTreeList 的 ScrollOffset 是总滚动像素，不能作为普通列表的行内余量。
        var visibleRows = CollectionGuardLogic.BuildTreeRowGeometry(
            metrics,
            listRect.Top,
            listRect.Bottom,
            list->ScrollOffset,
            uiScale);

        foreach (var geometry in visibleRows)
        {
            var index = geometry.SourceIndex;
            var item = itemVector[index].Value;
            if (item == null)
                continue;

            var clipped = new ScreenRect(contentRect.Left, geometry.Top, contentRect.Right, geometry.Bottom);
            if (!clipped.IsValid)
                continue;

            var rowText = CollectionSheetService.Compact(ReadTreeText(item));
            var itemId = ResolveCandidate(item, rowText, candidates, names, out var method, out var isAmbiguous);
            if (itemId == 0)
            {
                skipped++;
                if (isAmbiguous)
                    ambiguous++;
                continue;
            }

            if (method == "verified-index")
                indexMatches++;
            else
                nameMatches++;

            var status = this.state.BuildStatus(itemId, this.sheets.GetItemName(itemId));
            var gameDisabled = (item->State & TreeListItemState.Disabled) != 0;
            if (gameDisabled)
                disabled++;

            var mark = status.DresserPresence switch
            {
                DresserPresence.DirectItem => RowMark.DresserDirect,
                DresserPresence.OutfitPiece => RowMark.DresserOutfitPiece,
                _ when status.InArmoire && this.configuration.MarkArmoireInDresser => RowMark.Armoire,
                _ => RowMark.None,
            };

            rows.Add(new ScannedRow(index, rowText, status, clipped, mark, method, gameDisabled));
            if (rows.Count >= 100)
                break;
        }

        var diagnostics = new List<string>();
        if (this.Diagnose)
        {
            diagnostics.Add($"state=v{snapshot.Version} dresser={snapshot.DresserKnown} occupied={snapshot.DresserOccupiedSlots}");
            diagnostics.Add($"geometry=total-scroll:{list->ScrollOffset}/{tree->MaxScrollPosition} tree-count:{treeCount} content-width:{contentRect.Width:0.##} scale:{uiScale:0.##}");
            diagnostics.Add($"resolution=index:{indexMatches} exact-name:{nameMatches} ambiguous:{ambiguous} skipped:{skipped}");
            diagnostics.Add($"disabled={disabled} (diagnostic-only)");
            foreach (var (setItemId, mask) in snapshot.OutfitMissingMasks.Take(12))
                diagnostics.Add($"outfit=#{setItemId} missing-mask=0x{mask:X3}");
        }

        return new ScannedWindow
        {
            Kind = StorageWindowKind.DresserPicker,
            AddonName = DresserPickerAddonName,
            Version = version,
            StateVersion = snapshot.Version,
            UpdatedAtTick = Environment.TickCount64,
            WindowRect = windowRect,
            WindowScale = uiScale,
            ListRect = listRect,
            Rows = rows.ToArray(),
            Diagnostics = diagnostics.ToArray(),
            AmbiguousCount = ambiguous,
            SkippedCount = skipped,
            DisabledCount = disabled,
            Summary = $"行={rows.Count} 标记={rows.Count(static row => row.Marked)} 歧义={ambiguous} 跳过={skipped} 状态=v{snapshot.Version}",
        };
    }

    private static uint ResolveCandidate(
        AtkComponentTreeListItem* item,
        string cleanRowText,
        IReadOnlyList<Candidate> candidates,
        IReadOnlyDictionary<string, HashSet<uint>> names,
        out string method,
        out bool ambiguous)
    {
        method = string.Empty;
        ambiguous = false;
        if (cleanRowText.Length == 0)
            return 0;

        var verifiedIds = new HashSet<uint>();
        var values = item->UIntValues;
        if (!CollectionGuardLogic.TryGetVectorCount((ulong)values.First, (ulong)values.Last, (ulong)values.End,
                sizeof(uint), 32, out var valueCount))
            return 0;
        if (valueCount is > 1 and <= 32)
        {
            for (var i = 1; i < valueCount; i++)
            {
                var value = values[i];
                TryAddVerifiedIndex((long)value, cleanRowText, candidates, verifiedIds);
                if (value > 0)
                    TryAddVerifiedIndex((long)value - 1, cleanRowText, candidates, verifiedIds);
            }
        }

        if (verifiedIds.Count == 1)
        {
            method = "verified-index";
            return verifiedIds.First();
        }

        if (verifiedIds.Count > 1)
        {
            ambiguous = true;
            return 0;
        }

        if (!names.TryGetValue(cleanRowText, out var exactIds) || exactIds.Count == 0)
            return 0;

        if (exactIds.Count != 1)
        {
            ambiguous = true;
            return 0;
        }

        method = "exact-name";
        return exactIds.First();
    }

    private static void TryAddVerifiedIndex(
        long index,
        string cleanRowText,
        IReadOnlyList<Candidate> candidates,
        HashSet<uint> verifiedIds)
    {
        if (index < 0 || index >= candidates.Count)
            return;

        var candidate = candidates[(int)index];
        if (candidate.ItemId != 0
            && string.Equals(candidate.CleanName, cleanRowText, StringComparison.Ordinal))
        {
            verifiedIds.Add(candidate.ItemId);
        }
    }

    private void ClearArmoire()
        => Volatile.Write(
            ref this.armoireSnapshot,
            ScannedWindow.Empty(StorageWindowKind.Armoire, ArmoireAddonName, Interlocked.Increment(ref this.snapshotVersion)));

    private void ClearDresser()
        => Volatile.Write(
            ref this.dresserSnapshot,
            ScannedWindow.Empty(StorageWindowKind.DresserPicker, DresserPickerAddonName, Interlocked.Increment(ref this.snapshotVersion)));

    private static ScannedWindow InvalidSnapshot(
        StorageWindowKind kind,
        string addonName,
        long version,
        string note,
        ScreenRect windowRect = default,
        float windowScale = 1f)
        => new()
        {
            Kind = kind,
            AddonName = addonName,
            Version = version,
            UpdatedAtTick = Environment.TickCount64,
            WindowRect = windowRect,
            WindowScale = windowScale,
            Note = note,
            Summary = note,
            Diagnostics = new[] { note },
        };

    private static bool ValidateList(AtkComponentList* list, int maximumCount)
        => list != null
           && list->ListLength is >= 0
           && list->ListLength <= maximumCount
           && list->FirstVisibleItemIndex is >= -1
           && list->FirstVisibleItemIndex <= maximumCount
           && list->ItemHeight is > 0 and < 200
           && list->ItemWidth is > 0 and < 2000
           && list->ScrollOffset >= 0;

    private static bool TryGetContentRect(AtkComponentList* list, ScreenRect listRect, float scale, out ScreenRect rect)
    {
        float? scrollBarLeft = null;
        if (list->IsScrollBarVisible)
        {
            var bar = list->ScrollBarComponent;
            if (bar == null || bar->OwnerNode == null)
            {
                rect = default;
                return false;
            }
            // 固定的滚动条组件在 PostDraw 内读取；不访问回收复用的行对象。
            scrollBarLeft = bar->OwnerNode->ScreenX;
        }
        rect = CollectionGuardLogic.GetRowContentRect(listRect, list->ItemWidth, scale, scrollBarLeft);
        return rect.IsValid;
    }

    private static bool TryGetTreeContentRect(AtkComponentList* list, ScreenRect listRect, float scale, out ScreenRect rect)
    {
        // 树列表的继承字段 ItemWidth/ItemHeight 在国服实测为 1，不能作为装备行尺寸。
        // 该界面固定的滚动条组件给出内容右界，即使无需滚动也保留轨道空间。
        var bar = list->ScrollBarComponent;
        if (bar == null || bar->OwnerNode == null)
        {
            rect = default;
            return false;
        }
        rect = CollectionGuardLogic.GetTreeContentRect(listRect, scale, bar->OwnerNode->ScreenX);
        return rect.IsValid;
    }

    private static float ResolveRowHeight(AtkComponentList* list)
    {
        if (list->RowStepY is > 1 and < 200)
            return list->RowStepY;
        if (list->ItemHeight is > 1 and < 200)
            return list->ItemHeight;
        return 24f;
    }

    private static bool TryGetComponentRect(AtkComponentList* list, float uiScale, out ScreenRect rect)
    {
        rect = default;
        if (list == null || list->OwnerNode == null)
            return false;

        var node = list->OwnerNode;
        var width = node->GetWidth() * uiScale;
        var height = node->GetHeight() * uiScale;
        if (!float.IsFinite(node->ScreenX)
            || !float.IsFinite(node->ScreenY)
            || width is <= 1 or > 8192
            || height is <= 1 or > 8192)
        {
            return false;
        }

        rect = new ScreenRect(node->ScreenX, node->ScreenY, node->ScreenX + width, node->ScreenY + height);
        return rect.IsValid;
    }

    private static float ResolveUiScale(AddonArgs args)
    {
        var scale = args.Addon.Scale;
        return float.IsFinite(scale) ? Math.Clamp(scale, 0.5f, 3f) : 1f;
    }

    private static bool TryGetWindowRect(AddonArgs args, out ScreenRect rect)
    {
        rect = default;
        if (args.Addon.IsNull)
            return false;

        var position = args.Addon.Position;
        var size = args.Addon.ScaledSize;
        if (!float.IsFinite(position.X)
            || !float.IsFinite(position.Y)
            || !float.IsFinite(size.X)
            || !float.IsFinite(size.Y))
        {
            return false;
        }

        rect = new ScreenRect(position.X, position.Y, position.X + size.X, position.Y + size.Y);
        return rect.IsValid;
    }

    private static string ReadUtf8(in Utf8String value)
    {
        if (!value.StringPtr.HasValue)
            return string.Empty;

        var length = value.Length;
        if (length is <= 0 or > 512)
            return string.Empty;

        try
        {
            return MemoryHelper.ReadSeString((nint)value.StringPtr.Value, length).TextValue;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static string ReadTreeText(AtkComponentTreeListItem* item)
    {
        var values = item->StringValues;
        if (!CollectionGuardLogic.TryGetVectorCount((ulong)values.First, (ulong)values.Last, (ulong)values.End,
                sizeof(nint), 32, out var count) || count == 0)
            return string.Empty;

        return ReadBoundedString(values[0].Value, 512);
    }

    private static string ReadBoundedString(byte* pointer, int maximumBytes)
    {
        if (pointer == null)
            return string.Empty;

        var length = 0;
        while (length < maximumBytes && pointer[length] != 0)
            length++;

        if (length == 0 || length == maximumBytes)
            return string.Empty;

        try
        {
            return MemoryHelper.ReadSeString((nint)pointer, length).TextValue;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private readonly record struct Candidate(uint ItemId, string Name, string CleanName);
}
