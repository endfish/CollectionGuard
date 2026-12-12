using CollectionGuard.Configuration;
using CollectionGuard.Localization;
using CollectionGuard.Models;
using Dalamud.Bindings.ImGui;

namespace CollectionGuard.Services;

/// <summary>绘制非交互色条、悬停说明与收藏状态提示。</summary>
public sealed class HintRenderer
{
    private static readonly Vector4 DirectColor = new(1.00f, 0.82f, 0.35f, 1.00f);
    private static readonly Vector4 OutfitColor = new(1.00f, 0.36f, 0.25f, 1.00f);
    private static readonly Vector4 ArmoireColor = new(0.55f, 0.78f, 1.00f, 1.00f);
    private static readonly Vector4 NoticeColor = new(1.00f, 0.86f, 0.52f, 1.00f);
    private static readonly Vector4 TooltipBackground = new(0.04f, 0.04f, 0.06f, 0.96f);
    private static readonly Vector4 TooltipBorder = new(1f, 1f, 1f, 0.25f);

    private readonly PluginConfiguration configuration;
    private readonly StorageStateService state;
    private HoverHint? pendingHint;

    public HintRenderer(PluginConfiguration configuration, StorageStateService state)
    {
        this.configuration = configuration;
        this.state = state;
    }

    public void BeginFrame() => this.pendingHint = null;

    public void Draw(ScannedWindow window)
    {
        var enabled = window.Kind switch
        {
            StorageWindowKind.Armoire => this.configuration.MarkArmoire,
            StorageWindowKind.DresserPicker => this.configuration.MarkDresserPicker,
            _ => false,
        };

        var now = Environment.TickCount64;
        if (!enabled || !window.IsFresh(now) || !window.WindowRect.IsValid)
            return;

        var currentState = this.state.Current;
        if (window.Kind == StorageWindowKind.DresserPicker
            && this.configuration.MarkArmoireInDresser
            && !currentState.ArmoireKnown)
        {
            DrawArmoireRefreshNotice(window);
        }

        if (window.IsEmpty
            || window.StateVersion != currentState.Version
            || !window.ListRect.IsValid)
        {
            return;
        }

        var drawList = ImGui.GetForegroundDrawList();
        var thickness = Math.Clamp(this.configuration.MarkerThickness, 2f, 6f);
        var mouse = ImGui.GetMousePos();
        ScannedRow? hovered = null;
        var bestDistance = float.MaxValue;

        foreach (var row in window.Rows)
        {
            if (!row.Marked || !row.Rect.IsValid)
                continue;

            var color = GetColor(row.Mark);
            var verticalInset = Math.Min(2f, row.Rect.Height * 0.2f);
            var barMin = new Vector2(Math.Max(row.Rect.Left, row.Rect.Right - thickness), row.Rect.Top + verticalInset);
            var barMax = new Vector2(row.Rect.Right, row.Rect.Bottom - verticalInset);
            drawList.AddRectFilled(barMin, barMax, ImGui.GetColorU32(color));

            if (!this.configuration.ShowHoverHint || !row.Rect.Contains(mouse))
                continue;

            var distance = Math.Abs(mouse.Y - ((row.Rect.Top + row.Rect.Bottom) * 0.5f));
            if (distance < bestDistance)
            {
                bestDistance = distance;
                hovered = row;
            }
        }

        if (hovered is not { } hit)
            return;

        var candidate = new HoverHint(window.WindowRect, hit.Rect, hit.Status.ItemName, BuildLines(hit));
        if (this.pendingHint is null || bestDistance < this.pendingHint.Value.Distance)
            this.pendingHint = candidate with { Distance = bestDistance };
    }

    public void EndFrame()
    {
        if (this.pendingHint is not { } hint)
            return;

        DrawTooltip(hint);
    }

    private static void DrawArmoireRefreshNotice(ScannedWindow window)
    {
        var rect = window.WindowRect;
        var scale = window.WindowScale;
        // 标题栏两侧为原生标题和窗口按钮留出空间。
        var left = rect.Left + 124f * scale;
        var right = rect.Right - 68f * scale;
        if (right <= left)
            return;

        var text = UiText.Get("ArmoireRefreshNotice");
        var fontSize = ImGui.GetFontSize();
        var textWidth = ImGui.CalcTextSize(text).X;
        if (textWidth <= 0f || fontSize <= 0f)
            return;

        var textScale = Math.Min(14f * scale / fontSize, (right - left) / textWidth);
        var size = fontSize * textScale;
        var position = new Vector2(right - textWidth * textScale, rect.Top + (34f * scale - size) * 0.5f);
        var drawList = ImGui.GetForegroundDrawList();
        drawList.AddText(ImGui.GetFont(), size, position + Vector2.One, ImGui.GetColorU32(TooltipBackground), text);
        drawList.AddText(ImGui.GetFont(), size, position, ImGui.GetColorU32(NoticeColor), text);
    }

    private static IReadOnlyList<HintLine> BuildLines(ScannedRow row)
    {
        var lines = new List<HintLine>(3);
        switch (row.Mark)
        {
            case RowMark.DresserDirect:
                lines.Add(new HintLine(UiText.Get("HintDirectStored"), DirectColor));
                break;
            case RowMark.DresserOutfitPiece:
                lines.Add(new HintLine(UiText.Get("HintOutfitPieceStored"), OutfitColor));
                break;
            case RowMark.Armoire:
                lines.Add(new HintLine(UiText.Get("HintArmoireStored"), ArmoireColor));
                break;
        }

        return lines;
    }

    private static Vector4 GetColor(RowMark mark)
        => mark switch
        {
            RowMark.DresserDirect => DirectColor,
            RowMark.DresserOutfitPiece => OutfitColor,
            RowMark.Armoire => ArmoireColor,
            _ => Vector4.Zero,
        };

    private static void DrawTooltip(HoverHint hint)
    {
        var drawList = ImGui.GetForegroundDrawList();
        var font = ImGui.GetFont();
        var fontSize = ImGui.GetFontSize();
        var padding = new Vector2(10f, 8f);
        var width = ImGui.CalcTextSize(hint.Title).X;
        foreach (var line in hint.Lines)
            width = Math.Max(width, ImGui.CalcTextSize(line.Text).X);

        var size = new Vector2(
            width + (padding.X * 2f),
            padding.Y * 2f + fontSize + 6f + ((fontSize + 4f) * hint.Lines.Count));
        var display = ImGui.GetIO().DisplaySize;
        const float gap = 8f;

        var x = hint.WindowRect.Right + gap;
        if (x + size.X > display.X - 4f)
            x = hint.WindowRect.Left - gap - size.X;

        x = Math.Clamp(x, 4f, Math.Max(4f, display.X - size.X - 4f));
        var y = Math.Clamp(
            hint.RowRect.Top,
            4f,
            Math.Max(4f, display.Y - size.Y - 4f));
        var min = new Vector2(x, y);
        var max = min + size;

        drawList.AddRectFilled(min, max, ImGui.GetColorU32(TooltipBackground), 4f);
        drawList.AddRect(min, max, ImGui.GetColorU32(TooltipBorder), 4f);

        var cursor = min + padding;
        drawList.AddText(font, fontSize, cursor, ImGui.GetColorU32(Vector4.One), hint.Title);
        cursor.Y += fontSize + 6f;
        foreach (var line in hint.Lines)
        {
            drawList.AddText(font, fontSize, cursor, ImGui.GetColorU32(line.Color), line.Text);
            cursor.Y += fontSize + 4f;
        }
    }

    private readonly record struct HintLine(string Text, Vector4 Color);

    private readonly record struct HoverHint(
        ScreenRect WindowRect,
        ScreenRect RowRect,
        string Title,
        IReadOnlyList<HintLine> Lines,
        float Distance = float.MaxValue);
}
