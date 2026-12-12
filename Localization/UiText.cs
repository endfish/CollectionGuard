namespace CollectionGuard.Localization;

public static class UiText
{
    private static readonly IReadOnlyDictionary<string, (string Chinese, string English)> Texts =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Title"] = ("已收藏提示", "Collection Guard"),

            ["MarkArmoireInDresser"] = ("幻化柜窗口里也标注“已在收藏柜”的装备", "Also mark armoire-stored items in the dresser window"),
            ["ArmoireRefreshNotice"] = ("收藏柜数据未载入 · 请先打开收藏柜", "Open the armoire to show armoire markers."),

            // 悬停提示
            ["HintArmoireStored"] = ("该装备已在收藏柜中，无需重复存放。", "This item is already in your armoire."),
            ["HintDirectStored"] = ("同一物品已作为独立装备存入幻化柜。", "The same item is already stored directly in the glamour dresser."),
            ["HintOutfitPieceStored"] = ("该装备部位已存在于一个已存套装中，请勿重复存入。", "This equipment piece is already present in a stored outfit."),

            // 配置窗口
            ["SectionGeneral"] = ("通用", "General"),
            ["Language"] = ("语言", "Language"),
            ["Chinese"] = ("中文", "Chinese"),
            ["English"] = ("English", "English"),
            ["MarkerThickness"] = ("状态色条宽度", "Status bar width"),
            ["MarkerHint"] = ("金色：同物品已存入；橙红：部位已在套装中；浅蓝：收藏柜已有。", "Gold: direct item; orange-red: outfit piece; blue: in armoire."),
            ["ShowHoverHint"] = ("悬停时显示文字提示", "Show text hint on hover"),
            ["SectionWindows"] = ("生效界面", "Affected windows"),
            ["MarkArmoire"] = ("收藏柜窗口标记已收藏装备", "Mark stored items in the armoire window"),
            ["MarkDresserPicker"] = ("幻化柜存入列表标记已存入装备", "Mark stored items in the dresser deposit list"),
            ["SectionDebug"] = ("诊断", "Diagnostics"),
            ["DebugPanel"] = ("显示诊断窗口", "Show diagnostics window"),
            ["VerboseLogging"] = ("输出详细日志", "Verbose logging"),
            ["Save"] = ("保存", "Save"),
            ["Close"] = ("关闭", "Close"),

            // 诊断窗口
            ["DebugTitle"] = ("已收藏提示 · 诊断", "Collection Guard · Diagnostics"),
            ["DebugSheets"] = ("数据表", "Data sheets"),
            ["DebugCabinetRows"] = ("收藏柜条目", "Armoire entries"),
            ["DebugCabinetNames"] = ("名称索引", "Name index"),
            ["DebugSetItems"] = ("套装映射", "Set item lookup"),
            ["DebugArmoireLoaded"] = ("收藏柜数据已载入", "Armoire data loaded"),
            ["DebugArmoireStored"] = ("收藏柜已存放条目数", "Stored armoire entries"),
            ["DebugDresserLoaded"] = ("幻化柜数据已载入", "Dresser data loaded"),
            ["DebugDresserSlots"] = ("幻化柜占用格数", "Occupied dresser slots"),
            ["DebugDresserSets"] = ("幻化柜中的套装", "Outfits in dresser"),
            ["DebugAddon"] = ("当前窗口", "Current window"),
            ["DebugRowIndex"] = ("#", "#"),
            ["DebugRowText"] = ("界面文字", "Row text"),
            ["DebugRowItem"] = ("物品 ID", "Item ID"),
            ["DebugRowPlace"] = ("存放位置", "Stored in"),
            ["DebugNoWindow"] = ("当前没有打开相关窗口。", "No relevant window is open."),
            ["DebugUnresolved"] = ("未能解析的界面行", "Unresolved rows"),
            ["PlaceNone"] = ("未存放", "Not stored"),
            ["PlaceArmoire"] = ("收藏柜", "Armoire"),
            ["PlaceDresser"] = ("幻化柜", "Dresser"),
            ["PlaceBoth"] = ("收藏柜 + 幻化柜", "Armoire + Dresser"),
            ["PlaceOutfit"] = ("幻化柜套装部位", "Dresser outfit piece"),
            ["PlaceOutfitAndArmoire"] = ("收藏柜 + 幻化柜套装部位", "Armoire + dresser outfit piece"),

            // 其它
            ["CommandHelp"] = ("打开已收藏提示设置窗口。", "Open the Collection Guard settings window."),
            ["Initialized"] = ("已收藏提示已载入。", "Collection Guard loaded."),

            // 状态面板
            ["StatusPanelTitle"] = ("状态面板", "Status panel"),
            ["StatusPanel"] = ("显示状态面板", "Show status panel"),
            ["NotifyOnLoad"] = ("载入时在聊天框提示", "Notify in chat when loaded"),
            ["DumpAddons"] = ("把已打开界面名写入日志", "Log open UI names"),
            ["OpenDiagnostics"] = ("诊断窗口", "Diagnostics"),
            ["OpenSettings"] = ("设置", "Settings"),
            ["WindowArmoire"] = ("收藏柜窗口", "Armoire window"),
            ["WindowDresserPicker"] = ("幻化柜存入列表", "Dresser deposit list"),
            ["DataArmoire"] = ("收藏柜数据", "Armoire data"),
            ["DataDresser"] = ("幻化柜数据", "Dresser data"),
            ["DresserSlots"] = ("占用格数", "slots used"),
            ["DresserSets"] = ("套装", "outfits"),
            ["DataLoaded"] = ("已载入", "loaded"),
            ["DataNotLoaded"] = ("尚未载入", "not loaded"),
            ["NotFound"] = ("未找到", "not found"),
            ["FoundHidden"] = ("已打开但不可见", "open, hidden"),
            ["FoundVisible"] = ("已打开", "open"),
            ["Rows"] = ("行", "rows"),
            ["Unresolved"] = ("异常行", "unparsed"),
            ["StatusHint"] = (
                "若显示“未找到”，请先打开对应界面。仍为未找到时，请点“把已打开界面名写入日志”，并把日志里的 [CollectionGuard] 行发给维护者。",
                "If a window shows as not found, open it first. If it is still not found, click \"Log open UI names\" and send the [CollectionGuard] lines from the log."),
            ["DumpAddonsDone"] = ("已把 {0} 个已打开界面名写入日志。", "Logged {0} open UI names."),
            ["ScanPausedOn"] = ("已暂停界面扫描（/cg pause 可恢复）。", "UI scanning paused (/cg pause to resume)."),
            ["ScanPausedOff"] = ("已恢复界面扫描。", "UI scanning resumed."),
            ["OverlayBlocked"] = (
                "游戏自带的弹窗/菜单打开中：为避免挡住它，暂时不叠加标记与提示。",
                "A game dialog or context menu is open; overlay marks and hints are hidden so they do not cover it."),
            ["ScanPaused"] = ("暂停扫描（止血用）", "Pause scanning"),
            ["ChatLoaded"] = ("已收藏提示已载入：/collectionguard 打开设置，/cg addons 导出已打开界面名。", "Collection Guard loaded: /collectionguard for settings, /cg addons to log open UI names."),
        };

    private static UiLanguage language = UiLanguage.Chinese;

    public static UiLanguage Language
    {
        get => language;
        set => language = value;
    }

    public static string Get(string key)
    {
        if (!Texts.TryGetValue(key, out var pair))
            return key;

        return language == UiLanguage.English ? pair.English : pair.Chinese;
    }

    public static string Format(string key, params object[] args)
        => string.Format(Get(key), args);
}
