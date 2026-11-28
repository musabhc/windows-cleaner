using CommunityToolkit.Mvvm.ComponentModel;
using TemizPC.App.Services;
using TemizPC.Core.Models;
using TemizPC.Core.Utilities;

namespace TemizPC.App.ViewModels;

public partial class CleanupTaskItemViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private bool _hasEstimate;

    public CleanupTaskItemViewModel(CleanupTaskDefinition definition, LocalizationService localization)
    {
        Definition = definition;
        _localization = localization;
        IsSelected = definition.IsDefaultSelected;
    }

    public event EventHandler? SelectionChanged;

    public CleanupTaskDefinition Definition { get; }
    public bool IsRecommended => Definition.IsDefaultSelected;
    public bool HasWarning => Definition.WarningResourceKey is not null;
    public long? EstimatedBytes { get; private set; }

    [ObservableProperty] private bool isSelected;

    public string Title => _localization.Get(Definition.NameResourceKey);
    public string Description => _localization.Get(Definition.DescriptionResourceKey);
    public string Warning => Definition.WarningResourceKey is { } key ? _localization.Get(key) : string.Empty;
    public string RowSubtitle => HasWarning ? _localization.Get(Definition.NameResourceKey + "_Effect") : Description;
    public string DetailsLabel => _localization.Get("Task_Details");
    public string SizeText => EstimatedBytes is { } bytes
        ? ByteSizeFormatter.Format(bytes, _localization.CurrentCulture)
        : _hasEstimate ? _localization.Get("Size_Unmeasured") : "—";

    public string Glyph => Definition.Id switch
    {
        CleanupTaskId.LocalTemp => "\uECAA",
        CleanupTaskId.RecentFiles => "\uE718",
        CleanupTaskId.RecycleBin => "\uE74D",
        CleanupTaskId.ThumbnailCache => "\uEB9F",
        CleanupTaskId.WindowsErrorReports => "\uE9F9",
        CleanupTaskId.DeliveryOptimizationCache or CleanupTaskId.WindowsUpdateDownloadCache => "\uE896",
        CleanupTaskId.Prefetch => "\uE945",
        CleanupTaskId.CrashDumps => "\uE9D9",
        CleanupTaskId.DismStartComponentCleanup => "\uE7B8",
        _ => "\uE8B7"
    };

    public void SetEstimate(long? bytes)
    {
        _hasEstimate = true;
        EstimatedBytes = bytes;
        OnPropertyChanged(nameof(SizeText));
    }

    public void ResetEstimate()
    {
        _hasEstimate = false;
        EstimatedBytes = null;
        OnPropertyChanged(nameof(SizeText));
    }

    public void RefreshText() => OnPropertyChanged(string.Empty);

    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke(this, EventArgs.Empty);
}
