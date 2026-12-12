using CollectionGuard.Models;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace CollectionGuard.Services;

/// <summary>由可见柜子列表按需刷新，最多每 250ms 复制一次原生数据。</summary>
public sealed unsafe class StorageStateService
{
    private const int DresserSlotCount = 800;
    private const long RefreshIntervalMs = 250;

    private readonly CollectionSheetService sheets;
    private readonly IPluginLog log;
    private StorageSnapshot current = StorageSnapshot.Empty;
    private long? lastRefreshTick;
    private long version;
    private bool armoireDisabled;
    private bool dresserDisabled;

    public StorageStateService(CollectionSheetService sheets, IPluginLog log)
    {
        this.sheets = sheets;
        this.log = log;
    }

    public StorageSnapshot Current => Volatile.Read(ref this.current);

    public bool ArmoireKnown => this.Current.ArmoireKnown;

    public bool DresserKnown => this.Current.DresserKnown;

    public int DresserOccupiedSlots => this.Current.DresserOccupiedSlots;

    public int DresserSetCount => this.Current.DresserSetCount;

    public int CabinetBitVectorBytes => this.Current.ArmoireBits.Length;

    public int CabinetStateValue => this.Current.ArmoireKnown ? 2 : -1;

    public IReadOnlyList<DresserSlotSample> DresserSample => this.Current.DresserSamples;

    public IReadOnlyDictionary<uint, ushort> OutfitMissingMasks => this.Current.OutfitMissingMasks;

    public string DisabledNote
    {
        get
        {
            if (this.armoireDisabled && this.dresserDisabled)
                return "收藏柜与幻化柜状态模块已因托管异常停用";
            if (this.armoireDisabled)
                return "收藏柜状态模块已因托管异常停用";
            if (this.dresserDisabled)
                return "幻化柜状态模块已因托管异常停用";
            return string.Empty;
        }
    }

    public void ClearSnapshot()
    {
        this.lastRefreshTick = null;
        Volatile.Write(ref this.current, StorageSnapshot.Empty);
    }

    public void Refresh()
    {
        var now = Environment.TickCount64;
        if (this.lastRefreshTick is { } lastRefresh && now - lastRefresh < RefreshIntervalMs)
            return;

        this.lastRefreshTick = now;
        var previous = this.Current;
        var armoireKnown = false;
        var armoireBits = Array.Empty<byte>();
        var dresserKnown = false;
        var directItems = new HashSet<uint>();
        var outfitPieces = new Dictionary<uint, OutfitMembership>();
        var outfitMasks = new Dictionary<uint, ushort>();
        var samples = new List<DresserSlotSample>(8);
        var occupied = 0;
        var setCount = 0;
        var checksum = 2166136261u;

        if (!this.armoireDisabled)
        {
            try
            {
                (armoireKnown, armoireBits) = CopyArmoireBits();
                checksum = Hash(checksum, armoireKnown ? 1u : 0u);
                foreach (var value in armoireBits)
                    checksum = Hash(checksum, value);
            }
            catch (Exception ex)
            {
                this.armoireDisabled = true;
                this.log.Error(ex, "[CollectionGuard] 收藏柜状态复制失败，本次登录内已停用该模块。");
            }
        }

        if (!this.dresserDisabled)
        {
            try
            {
                CopyDresser(
                    directItems,
                    outfitPieces,
                    outfitMasks,
                    samples,
                    ref occupied,
                    ref setCount,
                    ref dresserKnown,
                    ref checksum);
            }
            catch (Exception ex)
            {
                this.dresserDisabled = true;
                dresserKnown = false;
                directItems.Clear();
                outfitPieces.Clear();
                outfitMasks.Clear();
                samples.Clear();
                occupied = 0;
                setCount = 0;
                this.log.Error(ex, "[CollectionGuard] 幻化柜状态复制失败，本次登录内已停用该模块。");
            }
        }

        if (checksum == previous.Checksum
            && armoireKnown == previous.ArmoireKnown
            && dresserKnown == previous.DresserKnown)
        {
            return;
        }

        var snapshot = new StorageSnapshot
        {
            Version = Interlocked.Increment(ref this.version),
            UpdatedAtTick = now,
            ArmoireKnown = armoireKnown,
            DresserKnown = dresserKnown,
            ArmoireBits = armoireBits,
            DirectDresserItems = directItems,
            OutfitPieces = outfitPieces,
            DresserOccupiedSlots = occupied,
            DresserSetCount = setCount,
            Checksum = checksum,
            OutfitMissingMasks = outfitMasks,
            DresserSamples = samples.ToArray(),
        };

        Volatile.Write(ref this.current, snapshot);
        this.log.Debug(
            "[CollectionGuard] 状态快照 v{0}：收藏位图 {1} 字节，幻化柜 {2} 格，套装 {3}。",
            snapshot.Version,
            snapshot.ArmoireBits.Length,
            occupied,
            setCount);
    }

    public StorageStatus BuildStatus(uint rawItemId, string itemName)
    {
        var itemId = CollectionSheetService.NormalizeItemId(rawItemId);
        var snapshot = this.Current;
        var inArmoire = this.IsItemInArmoire(itemId, snapshot);

        var directStored = snapshot.DresserKnown && snapshot.DirectDresserItems.Contains(itemId);
        var membership = default(OutfitMembership);
        var outfitStored = snapshot.DresserKnown && snapshot.OutfitPieces.TryGetValue(itemId, out membership);
        var presence = CollectionGuardLogic.ChooseDresserPresence(directStored, outfitStored);
        if (presence == DresserPresence.DirectItem)
            return new StorageStatus(itemId, itemName, inArmoire, presence);

        if (presence == DresserPresence.OutfitPiece)
        {
            return new StorageStatus(
                itemId,
                itemName,
                inArmoire,
                presence,
                membership.SetItemId,
                membership.SlotIndex);
        }

        return new StorageStatus(itemId, itemName, inArmoire, DresserPresence.None);
    }

    public bool IsItemInArmoire(uint rawItemId)
        => this.IsItemInArmoire(CollectionSheetService.NormalizeItemId(rawItemId), this.Current);

    public bool IsCabinetRowStored(uint cabinetRowId)
        => IsCabinetRowStored(this.Current, cabinetRowId);

    public int CountStoredArmoireEntries()
    {
        var snapshot = this.Current;
        if (!snapshot.ArmoireKnown)
            return 0;

        var count = 0;
        foreach (var cabinetRowId in this.sheets.CabinetRows.Values)
        {
            if (IsCabinetRowStored(snapshot, cabinetRowId))
                count++;
        }

        return count;
    }

    public static ushort ComposeMissingMask(byte stain0, byte stain1)
        => CollectionGuardLogic.ComposeMissingMask(stain0, stain1);

    public static bool IsOutfitSlotPresent(ushort missingMask, int slotIndex)
        => CollectionGuardLogic.IsOutfitSlotPresent(missingMask, slotIndex);

    private static (bool Known, byte[] Bits) CopyArmoireBits()
    {
        var uiState = UIState.Instance();
        if (uiState == null || (int)uiState->Cabinet.State != 2)
            return (false, Array.Empty<byte>());

        var source = uiState->Cabinet.UnlockedItems;
        if (!CollectionGuardLogic.TryGetVectorCount((ulong)source.First, (ulong)source.Last, (ulong)source.End,
                sizeof(byte), 0x4000, out var count) || count == 0)
            return (false, Array.Empty<byte>());

        var copy = new byte[count];
        for (var i = 0; i < count; i++)
            copy[i] = source[i];

        return (true, copy);
    }

    private void CopyDresser(
        HashSet<uint> directItems,
        Dictionary<uint, OutfitMembership> outfitPieces,
        Dictionary<uint, ushort> outfitMasks,
        List<DresserSlotSample> samples,
        ref int occupied,
        ref int setCount,
        ref bool known,
        ref uint checksum)
    {
        var manager = MirageManager.Instance();
        if (manager == null || !manager->PrismBoxLoaded)
        {
            checksum = Hash(checksum, 0);
            return;
        }

        var itemIds = manager->PrismBoxItemIds;
        var stain0 = manager->PrismBoxStain0Ids;
        var stain1 = manager->PrismBoxStain1Ids;
        if (itemIds.Length < DresserSlotCount
            || stain0.Length < DresserSlotCount
            || stain1.Length < DresserSlotCount)
        {
            checksum = Hash(checksum, 0xBADu);
            return;
        }

        known = true;
        checksum = Hash(checksum, 1);
        for (var slot = 0; slot < DresserSlotCount; slot++)
        {
            var itemId = CollectionSheetService.NormalizeItemId(itemIds[slot]);
            var firstMaskByte = stain0[slot];
            var secondMaskByte = stain1[slot];
            checksum = Hash(checksum, itemId);
            checksum = Hash(checksum, firstMaskByte);
            checksum = Hash(checksum, secondMaskByte);

            if (itemId == 0)
                continue;

            occupied++;
            if (samples.Count < 8)
                samples.Add(new DresserSlotSample(slot, itemId));

            if (!this.sheets.IsSetItemId(itemId))
            {
                directItems.Add(itemId);
                continue;
            }

            setCount++;
            var missingMask = ComposeMissingMask(firstMaskByte, secondMaskByte);
            outfitMasks[itemId] = missingMask;
            CollectionGuardLogic.AddPresentOutfitPieces(
                itemId,
                missingMask,
                this.sheets.GetOutfitPieces(itemId),
                outfitPieces);
        }
    }

    private bool IsItemInArmoire(uint itemId, StorageSnapshot snapshot)
        => snapshot.ArmoireKnown
           && this.sheets.TryGetCabinetRow(itemId, out var cabinetRowId)
           && IsCabinetRowStored(snapshot, cabinetRowId);

    private static bool IsCabinetRowStored(StorageSnapshot snapshot, uint cabinetRowId)
    {
        if (!snapshot.ArmoireKnown || cabinetRowId == 0)
            return false;

        var byteIndex = (int)(cabinetRowId >> 3);
        return byteIndex >= 0
               && byteIndex < snapshot.ArmoireBits.Length
               && (snapshot.ArmoireBits[byteIndex] & (1 << (int)(cabinetRowId & 7))) != 0;
    }

    private static uint Hash(uint hash, uint value) => unchecked((hash ^ value) * 16777619u);
}
