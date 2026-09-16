using System.Text;
using CollectionGuard.Models;

namespace CollectionGuard;

/// <summary>不依赖 Dalamud 或游戏内存的核心规则，供运行时和回归套件共同使用。</summary>
public static class CollectionGuardLogic
{
    public const uint ItemIdModulus = 500_000;

    public static uint NormalizeItemId(uint rawItemId) => rawItemId % ItemIdModulus;

    public static ushort ComposeMissingMask(byte stain0, byte stain1)
        => (ushort)(stain0 | (stain1 << 8));

    public static bool IsOutfitSlotPresent(ushort missingMask, int slotIndex)
        => slotIndex is >= 0 and < 11 && (missingMask & (1 << slotIndex)) == 0;

    public static DresserPresence ChooseDresserPresence(bool directItemStored, bool outfitPieceStored)
        => directItemStored
            ? DresserPresence.DirectItem
            : outfitPieceStored ? DresserPresence.OutfitPiece : DresserPresence.None;

    public static void AddPresentOutfitPieces(
        uint setItemId,
        ushort missingMask,
        IReadOnlyList<OutfitPieceDefinition> pieces,
        IDictionary<uint, OutfitMembership> destination)
    {
        foreach (var piece in pieces)
        {
            if (piece.ItemId == 0
                || !IsOutfitSlotPresent(missingMask, piece.SlotIndex)
                || destination.ContainsKey(piece.ItemId))
            {
                continue;
            }

            destination[piece.ItemId] = new OutfitMembership(setItemId, piece.SlotIndex);
        }
    }

    /// <summary>完整名称命中多个不同物品 ID 时拒绝；同一 ID 的重复候选允许。</summary>
    public static uint ResolveUniqueExact(
        string rowText,
        IEnumerable<(uint ItemId, string ItemName)> candidates,
        out bool ambiguous)
    {
        ambiguous = false;
        var cleanText = Compact(rowText);
        if (cleanText.Length == 0)
            return 0;

        var result = 0u;
        foreach (var (rawItemId, itemName) in candidates)
        {
            var itemId = NormalizeItemId(rawItemId);
            if (itemId == 0 || !string.Equals(Compact(itemName), cleanText, StringComparison.Ordinal))
                continue;

            if (result == 0 || result == itemId)
            {
                result = itemId;
                continue;
            }

            ambiguous = true;
            return 0;
        }

        return result;
    }

    public static string Compact(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
            return string.Empty;

        var builder = new StringBuilder(raw.Length);
        foreach (var rune in raw.EnumerateRunes())
        {
            var value = rune.Value;
            if (value == 0xFFFD || value == 0xFEFF || value is >= 0xE000 and <= 0xF8FF)
                continue;

            var category = Rune.GetUnicodeCategory(rune);
            if (category is System.Globalization.UnicodeCategory.Control
                or System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.SpaceSeparator
                or System.Globalization.UnicodeCategory.LineSeparator
                or System.Globalization.UnicodeCategory.ParagraphSeparator)
            {
                continue;
            }

            builder.Append(rune.ToString());
        }

        return builder.ToString();
    }

    /// <summary>
    /// 树列表从全部条目的起点减去总滚动像素。它不使用普通列表的首行索引/行内余量。
    /// 标题占高度，折叠项不占高度；展开动画期间由调用方暂停绘制。
    /// </summary>
    public static IReadOnlyList<LogicalRowGeometry> BuildTreeRowGeometry(
        IReadOnlyList<LogicalRowMetric> metrics,
        float listTop,
        float listBottom,
        float scrollOffset,
        float scale = 1f)
    {
        var result = new List<LogicalRowGeometry>();
        if (metrics.Count == 0 || !float.IsFinite(listTop) || !float.IsFinite(listBottom)
            || listBottom <= listTop || !float.IsFinite(scrollOffset) || scrollOffset < 0
            || !float.IsFinite(scale) || scale <= 0)
            return result;

        // 在游戏原始像素空间累计，避免 120% 缩放的逐行舍入把已离屏行留下一条细线。
        var contentY = 0f;
        for (var index = 0; index < metrics.Count; index++)
        {
            var metric = metrics[index];
            if (metric.Hidden)
                continue;

            if (!float.IsFinite(metric.Height) || metric.Height is <= 1 or >= 200)
                return Array.Empty<LogicalRowGeometry>();
            var relativeTop = contentY - scrollOffset;
            contentY += metric.Height;
            var relativeBottom = contentY - scrollOffset;
            if (relativeBottom <= 0)
                continue;
            var top = listTop + relativeTop * scale;
            if (top >= listBottom)
                break;
            if (metric.Heading)
                continue;

            var clippedTop = Math.Max(listTop, top);
            var clippedBottom = Math.Min(listBottom, listTop + relativeBottom * scale);
            if (clippedBottom > clippedTop)
                result.Add(new LogicalRowGeometry(index, clippedTop, clippedBottom));
        }

        return result;
    }

    public static float GetListRowTop(float listTop, int visibleRow, float rowStep, float scrollRemainder, float scale)
        => listTop + (visibleRow * rowStep - scrollRemainder) * scale;

    /// <summary>行宽不包含滚动条；额外留出间隔，悬停范围也不会覆盖滚动条。</summary>
    public static ScreenRect GetRowContentRect(ScreenRect list, float itemWidth, float scale, float? scrollBarLeft)
    {
        if (!list.IsValid || !float.IsFinite(itemWidth) || itemWidth <= 0
            || !float.IsFinite(scale) || scale <= 0)
            return default;
        var right = Math.Min(list.Right, list.Left + itemWidth * scale);
        if (scrollBarLeft is { } left)
        {
            if (!float.IsFinite(left) || left <= list.Left || left > list.Right)
                return default;
            right = Math.Min(right, left);
        }
        return new ScreenRect(list.Left, list.Top, right - 2f * scale, list.Bottom);
    }

    /// <summary>树列表的内容边界由固定滚动条决定，不接受继承自普通列表的占位尺寸。</summary>
    public static ScreenRect GetTreeContentRect(ScreenRect list, float scale, float scrollBarLeft)
        => GetRowContentRect(list, list.Width / scale, scale, scrollBarLeft);

    // 先验证字节区间和整除，再计算元素数量；不靠截断后的 Count 掩盖损坏的向量。
    public static bool TryGetVectorCount(ulong first, ulong last, ulong end, int elementSize, int maximum, out int count)
    {
        count = 0;
        if (elementSize <= 0 || maximum < 0) return false;
        if (first == 0) return last == 0 && end == 0;
        if (last < first || end < last) return false;
        var size = (ulong)elementSize;
        if ((last - first) % size != 0 || (end - first) % size != 0
            || (last - first) / size > (ulong)maximum) return false;
        count = (int)((last - first) / size);
        return true;
    }
}

public readonly record struct LogicalRowMetric(float Height, bool Hidden, bool Heading);

public readonly record struct LogicalRowGeometry(int SourceIndex, float Top, float Bottom);
