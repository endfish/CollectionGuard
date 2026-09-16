using CollectionGuard;
using CollectionGuard.Models;

static void Equal<T>(T expected, T actual, string name)
    where T : notnull
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{name}: expected {expected}, got {actual}");
}

static void True(bool value, string name)
{
    if (!value)
        throw new InvalidOperationException($"{name}: expected true");
}

static void Near(float expected, float actual, string name)
{
    if (Math.Abs(expected - actual) > 0.001f)
        throw new InvalidOperationException($"{name}: expected {expected}, got {actual}");
}

Equal(123u, CollectionGuardLogic.NormalizeItemId(500_123), "HQ/variant ID normalization");
Equal(0u, CollectionGuardLogic.NormalizeItemId(500_000), "modulus normalization");

var mask = CollectionGuardLogic.ComposeMissingMask(0b0000_0010, 0b0000_0100);
True(CollectionGuardLogic.IsOutfitSlotPresent(mask, 0), "present slot bit 0");
True(!CollectionGuardLogic.IsOutfitSlotPresent(mask, 1), "missing slot bit 1");
True(!CollectionGuardLogic.IsOutfitSlotPresent(mask, 10), "missing slot bit 10");
True(!CollectionGuardLogic.IsOutfitSlotPresent(mask, 11), "reject slot outside 11 bits");
for (var slot = 0; slot < 11; slot++)
{
    var oneMissingPiece = (ushort)(1 << slot);
    True(!CollectionGuardLogic.IsOutfitSlotPresent(oneMissingPiece, slot), $"11-bit mask rejects missing slot {slot}");
    True(
        CollectionGuardLogic.IsOutfitSlotPresent(oneMissingPiece, (slot + 1) % 11),
        $"11-bit mask preserves another slot {slot}");
}

var outfitPieces = new Dictionary<uint, OutfitMembership>();
CollectionGuardLogic.AddPresentOutfitPieces(
    900u,
    0b0000_0010,
    [new OutfitPieceDefinition(10, 0), new OutfitPieceDefinition(11, 1)],
    outfitPieces);
True(outfitPieces.ContainsKey(10), "complete outfit piece is added");
True(!outfitPieces.ContainsKey(11), "partial outfit missing piece is rejected");
CollectionGuardLogic.AddPresentOutfitPieces(
    901u,
    0,
    [new OutfitPieceDefinition(11, 1)],
    outfitPieces);
Equal(901u, outfitPieces[11].SetItemId, "piece may be present through another outfit");

Equal(DresserPresence.DirectItem, CollectionGuardLogic.ChooseDresserPresence(true, true), "direct item priority");
Equal(DresserPresence.OutfitPiece, CollectionGuardLogic.ChooseDresserPresence(false, true), "outfit priority");
Equal(DresserPresence.None, CollectionGuardLogic.ChooseDresserPresence(false, false), "empty priority");

Equal("星光长袍", CollectionGuardLogic.Compact("\uE012 星\0光\uFFFD\u200B长袍 "), "garbled text cleaning");
var resolved = CollectionGuardLogic.ResolveUniqueExact(
    "星光长袍",
    [(500_123u, "星光长袍"), (123u, "星光长袍")],
    out var ambiguous);
Equal(123u, resolved, "duplicate variants normalize to one ID");
True(!ambiguous, "same normalized ID is not ambiguous");
resolved = CollectionGuardLogic.ResolveUniqueExact(
    "同名装备",
    [(1u, "同名装备"), (2u, "同名装备")],
    out ambiguous);
Equal(0u, resolved, "different IDs with same name are rejected");
True(ambiguous, "different IDs report ambiguity");

Near(440.4f, CollectionGuardLogic.GetListRowTop(440.4f, 0, 24, 0, 1.2f), "cabinet origin has no base padding");
Near(584.4f, CollectionGuardLogic.GetListRowTop(440.4f, 5, 24, 0, 1.2f), "cabinet sixth row");
Near(431.4f, CollectionGuardLogic.GetListRowTop(440.4f, 0, 24, 6, 1.5f), "ordinary list remainder");
var geometry = CollectionGuardLogic.BuildTreeRowGeometry(
    [
        new LogicalRowMetric(18, false, true),
        new LogicalRowMetric(24, false, false),
        new LogicalRowMetric(24, true, false),
        new LogicalRowMetric(24, false, false),
    ],
    100,
    160,
    6);
Equal(2, geometry.Count, "headings accumulate and hidden rows do not draw");
Equal(112f, geometry[0].Top, "first leaf follows heading and absolute scroll");
Equal(136f, geometry[1].Top, "hidden row does not consume height");
Equal(160f, geometry[1].Bottom, "last row is clipped to list bottom");
Equal(3, geometry[1].SourceIndex, "hidden row preserves item identity");

var scaledGeometry = CollectionGuardLogic.BuildTreeRowGeometry(
    [new LogicalRowMetric(24, false, false), new LogicalRowMetric(24, false, false)],
    50,
    120,
    0,
    1.2f);
Near(50f, scaledGeometry[0].Top, "tree origin has no base offset");
Near(78.8f, scaledGeometry[1].Top, "UI scale applies to cumulative row height");

// Recorded native layout: 57 entries x 24, viewport 296, maximum scroll 1072.
var metrics = Enumerable.Range(0, 57).Select(i => new LogicalRowMetric(24, false, i == 0 || i == 7 || i == 14)).ToArray();
foreach (var scale in new[] { 0.8f, 1f, 1.2f, 1.5f, 2f })
foreach (var scroll in new[] { 0, 1, 23, 24, 168, 399, 400, 401, 800, 1072 })
{
    var bottom = 100 + 296 * scale;
    var actual = CollectionGuardLogic.BuildTreeRowGeometry(metrics, 100, bottom, scroll, scale);
    // Independent interval oracle: intersect source item intervals with the scroll viewport.
    var expectedIds = Enumerable.Range(0, 57)
        .Where(i => !metrics[i].Heading && (i + 1) * 24 > scroll && i * 24 < scroll + 296);
    Equal(string.Join(",", expectedIds), string.Join(",", actual.Select(r => r.SourceIndex)), $"scroll {scroll} scale {scale}");
    foreach (var row in actual)
    {
        Near(100 + Math.Max(0, row.SourceIndex * 24 - scroll) * scale, row.Top, "item interval top");
        True(row.Bottom <= bottom && row.Top >= 100, "clipped to viewport");
    }
}
var endRows = CollectionGuardLogic.BuildTreeRowGeometry(metrics, 100, 396, 1072);
Equal(44, endRows[0].SourceIndex, "deep scroll starts at partial item 44");
Equal(56, endRows[^1].SourceIndex, "deep scroll reaches last item");
Near(396, endRows[^1].Bottom, "last item at viewport bottom");
var collapsed = CollectionGuardLogic.BuildTreeRowGeometry(
    [new(24, false, true), new(24, true, false), new(24, true, false), new(18, false, true), new(30, false, false)],
    100, 160, 30);
Equal(1, collapsed.Count, "collapsed children consume no height");
Equal(4, collapsed[0].SourceIndex, "scroll past collapsed group preserves identity");
Near(112, collapsed[0].Top, "variable heights after collapsed group");
Equal(0, CollectionGuardLogic.BuildTreeRowGeometry(metrics, 0, 100, float.NaN).Count, "reject invalid scroll");

var listRect = new ScreenRect(100, 200, 703.6f, 555.2f);
var content = CollectionGuardLogic.GetRowContentRect(listRect, 494, 1.2f, 694);
Near(690.4f, content.Right, "item width excludes scrollbar plus spacing");
True(!content.Contains(new Vector2(700, 220)), "scrollbar hover does not show item hint");
content = CollectionGuardLogic.GetRowContentRect(listRect, 494, 1.2f, 680);
Near(677.6f, content.Right, "runtime scrollbar bounds markers");
True(!CollectionGuardLogic.GetRowContentRect(listRect, 494, 1.2f, float.NaN).IsValid, "invalid scrollbar suppresses drawing");
// Runtime tree ItemWidth/ItemHeight are both 1. They must never bound tree content.
True(!CollectionGuardLogic.GetRowContentRect(listRect, 1, 1.2f, 694).IsValid, "reproduce legacy tree width rejection");
var treeContent = CollectionGuardLogic.GetTreeContentRect(listRect, 1.2f, 694);
True(treeContent.IsValid, "tree accepts real container despite placeholder inherited width");
Near(691.6f, treeContent.Right, "tree marker ends before actual scrollbar");
True(!treeContent.Contains(new Vector2(695, 220)), "tree scrollbar excluded from hover");
True(!CollectionGuardLogic.GetTreeContentRect(listRect, 0, 694).IsValid, "tree rejects invalid scale");

True(CollectionGuardLogic.TryGetVectorCount(0, 0, 0, 8, 800, out var count) && count == 0, "empty vector");
True(CollectionGuardLogic.TryGetVectorCount(4096, 4096 + 57 * 8, 8192, 8, 800, out count) && count == 57, "valid tree vector");
True(!CollectionGuardLogic.TryGetVectorCount(4096, 4105, 8192, 8, 800, out _), "reject partial element");
True(!CollectionGuardLogic.TryGetVectorCount(4096, 4088, 8192, 8, 800, out _), "reject reversed vector");
True(!CollectionGuardLogic.TryGetVectorCount(4096, 8192, 4096, 8, 800, out _), "reject past capacity");
True(!CollectionGuardLogic.TryGetVectorCount(0, 8, 16, 8, 800, out _), "reject null start");
True(!CollectionGuardLogic.TryGetVectorCount(4096, 4096 + 801 * 8, 16384, 8, 800, out _), "reject excessive count");

Console.WriteLine("CollectionGuard pure logic tests passed (including 50 scroll/scale scenarios).");
