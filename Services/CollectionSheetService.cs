using System.Text;
using CollectionGuard.Models;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using LuminaCabinet = Lumina.Excel.Sheets.Cabinet;
using LuminaOutfit = Lumina.Excel.Sheets.MirageStoreSetItem;

namespace CollectionGuard.Services;

/// <summary>一次性建立收藏柜条目和完整幻化套装成员映射。</summary>
public sealed class CollectionSheetService
{
    public const uint ItemIdModulus = 500_000;

    private static readonly Dictionary<uint, uint> EmptyCabinetRows = [];
    private static readonly OutfitMembership[] EmptyMemberships = [];
    private static readonly OutfitPieceDefinition[] EmptyOutfitPieces = [];

    private readonly IDataManager dataManager;
    private readonly IPluginLog log;
    private readonly Dictionary<uint, string> itemNameCache = [];

    private ExcelSheet<Item>? itemSheet;
    private Dictionary<uint, uint>? itemToCabinetRow;
    private Dictionary<uint, uint>? cabinetRowToItem;
    private Dictionary<string, uint>? cabinetNameToItem;
    private Dictionary<uint, OutfitMembership[]>? itemToOutfits;
    private Dictionary<uint, OutfitPieceDefinition[]>? outfitToPieces;
    private HashSet<uint>? outfitIds;

    public CollectionSheetService(IDataManager dataManager, IPluginLog log)
    {
        this.dataManager = dataManager;
        this.log = log;
    }

    public bool Loaded { get; private set; }

    public string? LoadError { get; private set; }

    public int CabinetEntryCount => this.cabinetRowToItem?.Count ?? 0;

    public int CabinetNameCount => this.cabinetNameToItem?.Count ?? 0;

    public int SetLookupCount => this.itemToOutfits?.Count ?? 0;

    public int SetItemCount => this.outfitIds?.Count ?? 0;

    public IReadOnlyDictionary<uint, uint> CabinetRows => this.itemToCabinetRow ?? EmptyCabinetRows;

    public void EnsureLoaded()
    {
        if (this.Loaded || this.LoadError is not null)
            return;

        try
        {
            this.Build();
            this.Loaded = true;
        }
        catch (Exception ex)
        {
            this.LoadError = ex.Message;
            this.log.Error(ex, "[CollectionGuard] 读取游戏数据表失败。");
        }
    }

    public static uint NormalizeItemId(uint rawItemId) => CollectionGuardLogic.NormalizeItemId(rawItemId);

    public bool CabinetRowExists(uint cabinetRowId)
        => this.cabinetRowToItem?.ContainsKey(cabinetRowId) == true;

    public bool TryGetCabinetItem(uint cabinetRowId, out uint itemId)
    {
        itemId = 0;
        return this.cabinetRowToItem?.TryGetValue(cabinetRowId, out itemId) == true && itemId != 0;
    }

    public bool TryGetCabinetRow(uint rawItemId, out uint cabinetRowId)
    {
        cabinetRowId = 0;
        var itemId = NormalizeItemId(rawItemId);
        return itemId != 0
               && this.itemToCabinetRow?.TryGetValue(itemId, out cabinetRowId) == true
               && cabinetRowId != 0;
    }

    /// <summary>只接受清洗后的完整名称等值匹配；同名条目已从索引剔除。</summary>
    public bool TryResolveCabinetByExactName(string rawName, out uint cabinetRowId, out uint itemId)
    {
        cabinetRowId = 0;
        itemId = 0;
        var clean = Compact(rawName);
        return clean.Length > 0
               && this.cabinetNameToItem?.TryGetValue(clean, out itemId) == true
               && this.TryGetCabinetRow(itemId, out cabinetRowId);
    }

    public bool IsSetItemId(uint rawItemId)
        => this.outfitIds?.Contains(NormalizeItemId(rawItemId)) == true;

    public IReadOnlyList<OutfitMembership> GetOutfitMemberships(uint rawItemId)
        => this.itemToOutfits?.TryGetValue(NormalizeItemId(rawItemId), out var memberships) == true
            ? memberships
            : EmptyMemberships;

    public IReadOnlyList<OutfitPieceDefinition> GetOutfitPieces(uint rawSetItemId)
        => this.outfitToPieces?.TryGetValue(NormalizeItemId(rawSetItemId), out var pieces) == true
            ? pieces
            : EmptyOutfitPieces;

    public string GetItemName(uint rawItemId)
    {
        var itemId = NormalizeItemId(rawItemId);
        if (itemId == 0)
            return string.Empty;

        if (this.itemNameCache.TryGetValue(itemId, out var cached))
            return cached;

        var name = string.Empty;
        try
        {
            var sheet = this.itemSheet ??= this.dataManager.GetExcelSheet<Item>();
            if (sheet.HasRow(itemId))
                name = sheet.GetRow(itemId).Name.ExtractText();
        }
        catch (Exception ex)
        {
            this.log.Debug(ex, "[CollectionGuard] 读取装备名称失败：{0}", itemId);
        }

        this.itemNameCache[itemId] = name;
        return name;
    }

    /// <summary>移除控制符、替换符、私用区图标、格式字符和空白。</summary>
    public static string Compact(string? raw) => CollectionGuardLogic.Compact(raw);

    private void Build()
    {
        var cabinetSheet = this.dataManager.GetExcelSheet<LuminaCabinet>();
        var outfitSheet = this.dataManager.GetExcelSheet<LuminaOutfit>();
        this.itemSheet ??= this.dataManager.GetExcelSheet<Item>();

        this.itemToCabinetRow = [];
        this.cabinetRowToItem = [];
        this.cabinetNameToItem = [];
        this.itemToOutfits = [];
        this.outfitToPieces = [];
        this.outfitIds = [];

        var duplicateCabinetNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in cabinetSheet)
        {
            var itemId = NormalizeItemId(row.Item.RowId);
            if (itemId == 0 || row.RowId == 0 || !this.itemToCabinetRow.TryAdd(itemId, row.RowId))
                continue;

            this.cabinetRowToItem[row.RowId] = itemId;
            var cleanName = Compact(this.GetItemName(itemId));
            if (cleanName.Length == 0)
                continue;

            if (!this.cabinetNameToItem.TryAdd(cleanName, itemId))
                duplicateCabinetNames.Add(cleanName);
        }

        foreach (var duplicate in duplicateCabinetNames)
            this.cabinetNameToItem.Remove(duplicate);

        var memberships = new Dictionary<uint, List<OutfitMembership>>();
        foreach (var row in outfitSheet)
        {
            var setItemId = NormalizeItemId(row.RowId);
            if (setItemId == 0)
                continue;

            var pieces = new List<OutfitPieceDefinition>(11);
            var outfitItems = new[]
            {
                row.MainHand,
                row.OffHand,
                row.Head,
                row.Body,
                row.Hands,
                row.Legs,
                row.Feet,
                row.Earrings,
                row.Necklace,
                row.Bracelets,
                row.Ring,
            };

            for (var slot = 0; slot < outfitItems.Length; slot++)
            {
                var item = outfitItems[slot];
                var itemId = NormalizeItemId(item.RowId);
                if (itemId != 0)
                {
                    var membership = new OutfitMembership(setItemId, slot);
                    pieces.Add(new OutfitPieceDefinition(itemId, slot));
                    if (!memberships.TryGetValue(itemId, out var list))
                    {
                        list = [];
                        memberships[itemId] = list;
                    }

                    list.Add(membership);
                }

            }

            if (pieces.Count == 0)
                continue;

            this.outfitIds.Add(setItemId);
            this.outfitToPieces[setItemId] = pieces.ToArray();
        }

        foreach (var (itemId, values) in memberships)
            this.itemToOutfits[itemId] = values.Distinct().ToArray();

        this.log.Information(
            "[CollectionGuard] 数据表已载入：收藏柜 {0} 条（唯一名称 {1}），套装 {2}，套装装备 {3}。",
            this.CabinetEntryCount,
            this.CabinetNameCount,
            this.SetItemCount,
            this.SetLookupCount);
    }
}
