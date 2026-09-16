using Dalamud.Game.NativeWrapper;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace CollectionGuard.Services;

/// <summary>当前打开的界面（addon）信息。</summary>
public readonly record struct OpenAddonInfo(string Name, ushort Id, bool IsVisible, bool IsReady);

/// <summary>
/// 运行时探测：列出当前打开的界面、记录与收藏/幻化相关的界面名。
/// </summary>
/// <remarks>
/// 无法通过游戏数据离线确认界面名（sqpack 只按路径哈希存储，且界面注册名与文件名的对应关系不稳定），
/// 因此界面名一律以运行时实际观测为准。
/// </remarks>
public sealed unsafe class AddonDiagnostics
{
    private static readonly string[] CandidatePatterns =
    [
        "Cabinet",
        "Prism",
        "Mirage",
        "Armour",
        "Dresser",
        "Crystall",
    ];

    private readonly IPluginLog log;
    private readonly HashSet<string> seenCandidates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> firstSeen = new(StringComparer.Ordinal);
    private readonly HashSet<string> loggedStable = new(StringComparer.Ordinal);
    private bool firstScanDone;

    public AddonDiagnostics(IPluginLog log)
    {
        this.log = log;
    }

    /// <summary>当前打开的全部界面。</summary>
    public List<OpenAddonInfo> GetOpenAddons()
    {
        var result = new List<OpenAddonInfo>();

        var manager = RaptureAtkUnitManager.Instance();
        if (manager == null)
            return result;

        var list = &manager->AllLoadedUnitsList;
        var entries = list->Entries;
        var count = Math.Min((int)list->Count, entries.Length);

        for (var i = 0; i < count; i++)
        {
            var unit = entries[i].Value;
            if (unit == null)
                continue;

            var addon = new AtkUnitBasePtr((nint)unit);
            var name = addon.Name;
            if (string.IsNullOrEmpty(name))
                continue;

            result.Add(new OpenAddonInfo(name, addon.Id, addon.IsVisible, addon.IsReady));
        }

        result.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));
        return result;
    }

    /// <summary>把当前打开的界面名写入日志。</summary>
    public int LogOpenAddons(string reason)
    {
        var addons = this.GetOpenAddons();
        this.log.Information("[CollectionGuard] 已打开界面（{0}），共 {1} 个：", reason, addons.Count);

        foreach (var addon in addons)
        {
            this.log.Information(
                "[CollectionGuard]   {0}  id={1} visible={2} ready={3}",
                addon.Name,
                addon.Id,
                addon.IsVisible,
                addon.IsReady);
        }

        return addons.Count;
    }

    /// <summary>
    /// 每帧调用：发现名字与收藏/幻化相关的**新**界面时记录一条日志；
    /// 开启详细日志时，还会把持续存在 1 秒以上的界面名也记录下来，
    /// 这样只要把相关窗口打开就能在日志里看到真实界面名。
    /// </summary>
    public void TrackCandidates(bool verbose)
    {
        var now = Environment.TickCount64;
        var addons = this.GetOpenAddons();
        var current = new HashSet<string>(StringComparer.Ordinal);

        foreach (var addon in addons)
        {
            current.Add(addon.Name);

            if (!this.firstSeen.TryGetValue(addon.Name, out var seenAt))
            {
                seenAt = now;
                this.firstSeen[addon.Name] = now;
            }

            if (CandidatePatterns.Any(p => addon.Name.Contains(p, StringComparison.OrdinalIgnoreCase))
                && this.seenCandidates.Add(addon.Name))
            {
                this.log.Information(
                    "[CollectionGuard] 发现候选界面：{0}  id={1} visible={2} ready={3}",
                    addon.Name,
                    addon.Id,
                    addon.IsVisible,
                    addon.IsReady);
            }

            if (verbose
                && now - seenAt >= 1000
                && !this.seenCandidates.Contains(addon.Name)
                && this.loggedStable.Add(addon.Name))
            {
                this.log.Information("[CollectionGuard] 稳定界面：{0}  id={1}", addon.Name, addon.Id);
            }
        }

        if (this.firstSeen.Count > addons.Count)
        {
            foreach (var name in this.firstSeen.Keys.Where(name => !current.Contains(name)).ToList())
                this.firstSeen.Remove(name);
        }

        if (this.firstScanDone)
            return;

        this.firstScanDone = true;
        this.log.Information("[CollectionGuard] 首次界面扫描完成，当前共 {0} 个界面。", addons.Count);
    }
}
