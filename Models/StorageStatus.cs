using CollectionGuard.Localization;

namespace CollectionGuard.Models;

/// <summary>一件装备在幻化柜中的明确存在方式。</summary>
public enum DresserPresence
{
    None = 0,
    DirectItem = 1,
    OutfitPiece = 2,
}

/// <summary>一件装备在收藏柜 / 幻化柜中的最终状态。</summary>
public readonly record struct StorageStatus(
    uint ItemId,
    string ItemName,
    bool InArmoire,
    DresserPresence DresserPresence,
    uint OutfitSetId = 0,
    int OutfitSlot = -1)
{
    public string DescribePlace()
        => this.DresserPresence switch
        {
            DresserPresence.DirectItem when this.InArmoire => UiText.Get("PlaceBoth"),
            DresserPresence.DirectItem => UiText.Get("PlaceDresser"),
            DresserPresence.OutfitPiece when this.InArmoire => UiText.Get("PlaceOutfitAndArmoire"),
            DresserPresence.OutfitPiece => UiText.Get("PlaceOutfit"),
            _ when this.InArmoire => UiText.Get("PlaceArmoire"),
            _ => UiText.Get("PlaceNone"),
        };
}

/// <summary>一行要显示的标记类型，优先级与枚举值无关。</summary>
public enum RowMark
{
    None = 0,
    Armoire = 1,
    DresserDirect = 2,
    DresserOutfitPiece = 3,
}

public enum StorageWindowKind
{
    None = 0,
    Armoire = 1,
    DresserPicker = 2,
}

/// <summary>不含任何原生地址的屏幕矩形。</summary>
public readonly record struct ScreenRect(float Left, float Top, float Right, float Bottom)
{
    public float Width => Math.Max(0, this.Right - this.Left);

    public float Height => Math.Max(0, this.Bottom - this.Top);

    public bool IsValid => this.Width > 1f && this.Height > 1f;

    public bool Contains(Vector2 point)
        => point.X >= this.Left && point.X <= this.Right
           && point.Y >= this.Top && point.Y <= this.Bottom;

    public ScreenRect Intersect(ScreenRect other)
        => new(
            Math.Max(this.Left, other.Left),
            Math.Max(this.Top, other.Top),
            Math.Min(this.Right, other.Right),
            Math.Min(this.Bottom, other.Bottom));
}

/// <summary>扫描完成后可跨帧保存的装备行；只包含不可变托管值。</summary>
public readonly record struct ScannedRow(
    int SourceIndex,
    string RowText,
    StorageStatus Status,
    ScreenRect Rect,
    RowMark Mark,
    string ResolutionMethod,
    bool GameDisabled)
{
    public bool Marked => this.Mark != RowMark.None;
}

/// <summary>一次 Addon Lifecycle 回调得到的不可变窗口快照。</summary>
public sealed record ScannedWindow
{
    public static ScannedWindow Empty(StorageWindowKind kind, string addonName, long version = 0)
        => new()
        {
            Kind = kind,
            AddonName = addonName,
            Version = version,
            UpdatedAtTick = Environment.TickCount64,
        };

    public StorageWindowKind Kind { get; init; }

    public string AddonName { get; init; } = string.Empty;

    public long Version { get; init; }

    public long StateVersion { get; init; }

    public long UpdatedAtTick { get; init; }

    public ScreenRect WindowRect { get; init; }

    public float WindowScale { get; init; } = 1f;

    public ScreenRect ListRect { get; init; }

    public IReadOnlyList<ScannedRow> Rows { get; init; } = Array.Empty<ScannedRow>();

    public IReadOnlyList<string> Diagnostics { get; init; } = Array.Empty<string>();

    public string Note { get; init; } = string.Empty;

    public string Summary { get; init; } = string.Empty;

    public int AmbiguousCount { get; init; }

    public int SkippedCount { get; init; }

    public int DisabledCount { get; init; }

    public int MarkedCount => this.Rows.Count(static row => row.Marked);

    public bool IsEmpty => this.Rows.Count == 0;

    public bool IsFresh(long now, long maximumAgeMs = 750)
    {
        var age = now - this.UpdatedAtTick;
        return this.UpdatedAtTick > 0 && age >= 0 && age <= maximumAgeMs;
    }
}

/// <summary>一件装备在某套装中的部位归属。</summary>
public readonly record struct OutfitMembership(uint SetItemId, int SlotIndex);

public readonly record struct OutfitPieceDefinition(uint ItemId, int SlotIndex);

/// <summary>由 800 格幻化柜数据构建的不可变状态快照。</summary>
public sealed record StorageSnapshot
{
    public static StorageSnapshot Empty { get; } = new();

    public long Version { get; init; }

    public long UpdatedAtTick { get; init; }

    public bool ArmoireKnown { get; init; }

    public bool DresserKnown { get; init; }

    public byte[] ArmoireBits { get; init; } = Array.Empty<byte>();

    public IReadOnlySet<uint> DirectDresserItems { get; init; } = new HashSet<uint>();

    public IReadOnlyDictionary<uint, OutfitMembership> OutfitPieces { get; init; }
        = new Dictionary<uint, OutfitMembership>();

    public int DresserOccupiedSlots { get; init; }

    public int DresserSetCount { get; init; }

    public uint Checksum { get; init; }

    public IReadOnlyDictionary<uint, ushort> OutfitMissingMasks { get; init; }
        = new Dictionary<uint, ushort>();

    public IReadOnlyList<DresserSlotSample> DresserSamples { get; init; }
        = Array.Empty<DresserSlotSample>();
}

public readonly record struct DresserSlotSample(int Slot, uint ItemId);
