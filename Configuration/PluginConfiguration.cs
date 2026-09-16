using CollectionGuard.Localization;
using Dalamud.Configuration;
using Dalamud.Plugin;

namespace CollectionGuard.Configuration;

[Serializable]
public sealed class PluginConfiguration : IPluginConfiguration
{
    public int Version { get; set; } = 2;

    public UiLanguage Language { get; set; } = UiLanguage.Chinese;

    public bool MarkArmoire { get; set; } = true;

    public bool MarkDresserPicker { get; set; } = true;

    public bool ShowHoverHint { get; set; } = true;

    public bool MarkArmoireInDresser { get; set; } = true;

    /// <summary>行右缘非交互色条宽度。</summary>
    public float MarkerThickness { get; set; } = 3f;

    public bool DebugPanel { get; set; }

    public bool StatusPanel { get; set; } = true;

    public bool NotifyOnLoad { get; set; } = true;

    public bool ScanningPaused { get; set; }

    public bool VerboseLogging { get; set; }

    public void Normalize()
    {
        this.Version = 2;
        this.MarkerThickness = Math.Clamp(this.MarkerThickness <= 0 ? 3f : this.MarkerThickness, 2f, 6f);
        if (!Enum.IsDefined(this.Language))
            this.Language = UiLanguage.Chinese;
    }

    public void Save(IDalamudPluginInterface pluginInterface)
    {
        this.Normalize();
        pluginInterface.SavePluginConfig(this);
    }
}
