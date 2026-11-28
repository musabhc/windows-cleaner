using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TemizPC.App.Services;
using TemizPC.Core.Models;
using TemizPC.Core.Services;
using TemizPC.Core.Utilities;

namespace TemizPC.App.ViewModels;

public enum DashboardPage { Cleanup, History, Settings }

public enum CleanupFilter { All, Recommended, Review }

public sealed record CleanupHistoryItem(
    string Title,
    string Timestamp,
    string Summary,
    string Details,
    IReadOnlyList<string> Tasks);

public partial class MainWindowViewModel : ObservableObject
{
    private readonly ICleanupExecutor _cleanupExecutor;
    private readonly CleanupSizeEstimator _sizeEstimator = new();
    private readonly IUpdateService _updateService;
    private readonly LocalizationService _localization;
    private readonly IAppLogger _logger;
    private readonly Dictionary<CleanupTaskId, CleanupTaskItemViewModel> _taskLookup;
    private readonly List<RunRecord> _runs = [];

    private UpdateStatus? _lastUpdateStatus;
    private CleanupTaskId? _currentTaskId;
    private bool _changingPreset;
    private bool _hasScan;
    private bool _scanFailed;

    public MainWindowViewModel(
        IEnumerable<CleanupTaskDefinition> taskDefinitions,
        ICleanupExecutor cleanupExecutor,
        IUpdateService updateService,
        LocalizationService localizationService,
        IAppLogger logger,
        string currentVersion,
        bool isAdministrator)
    {
        _cleanupExecutor = cleanupExecutor;
        _updateService = updateService;
        _localization = localizationService;
        _logger = logger;
        CurrentVersion = currentVersion;
        IsAdministrator = isAdministrator;

        AllTasks = taskDefinitions.Select(definition => new CleanupTaskItemViewModel(definition, _localization)).ToArray();
        _taskLookup = AllTasks.ToDictionary(item => item.Definition.Id);
        foreach (var item in AllTasks)
        {
            item.SelectionChanged += OnTaskSelectionChanged;
        }

        visibleTasks = AllTasks;
        updateStatusMessage = this["Update_NotConfigured"];
        _localization.LanguageChanged += OnLanguageChanged;
        RefreshSelection();
    }

    public string this[string resourceKey] => _localization.Get(resourceKey);

    public IReadOnlyList<CleanupTaskItemViewModel> AllTasks { get; }
    public string CurrentVersion { get; }
    public bool IsAdministrator { get; }

    [ObservableProperty] private DashboardPage activePage;
    [ObservableProperty] private CleanupFilter activeFilter;
    [ObservableProperty] private IReadOnlyList<CleanupTaskItemViewModel> visibleTasks;
    [ObservableProperty] private bool isLightTheme;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private bool isCleaning;
    [ObservableProperty] private bool isScanning;
    [ObservableProperty] private bool isCheckingForUpdates;
    [ObservableProperty] private bool isUpdateAvailable;
    [ObservableProperty] private string updateStatusMessage;
    [ObservableProperty] private double progressValue;
    [ObservableProperty] private IReadOnlyList<CleanupTaskItemViewModel> selectedTasks = [];
    [ObservableProperty] private IReadOnlyList<CleanupHistoryItem> history = [];

    public bool IsCleanupPage => ActivePage == DashboardPage.Cleanup;
    public bool IsHistoryPage => ActivePage == DashboardPage.History;
    public bool IsSettingsPage => ActivePage == DashboardPage.Settings;
    public bool IsAllFilter => ActiveFilter == CleanupFilter.All;
    public bool IsRecommendedFilter => ActiveFilter == CleanupFilter.Recommended;
    public bool IsReviewFilter => ActiveFilter == CleanupFilter.Review;

    public string AllFilterText => _localization.Format("Filter_All", AllTasks.Count);
    public string RecommendedFilterText => _localization.Format("Filter_Recommended", AllTasks.Count(item => item.IsRecommended));
    public string ReviewFilterText => _localization.Format("Filter_Review", AllTasks.Count(item => item.HasWarning));

    public string VersionText => _localization.Format("Version_Format", CurrentVersion);
    public bool IsTurkishSelected => _localization.IsTurkish;
    public bool IsEnglishSelected => !IsTurkishSelected;
    public string ThemeToggleText => this[IsLightTheme ? "Theme_Dark" : "Theme_Light"];
    public string ThemeToggleGlyph => IsLightTheme ? "\uE708" : "\uE706";

    public bool IsSelectionEditable => !IsBusy;
    public bool CanReview => CanRunCleanup();
    public bool HasSelection => SelectedTasks.Count > 0;
    public bool HasHistory => History.Count > 0;
    public string ProgressText => _currentTaskId is { } id && _taskLookup.TryGetValue(id, out var task)
        ? _localization.Format("Progress_RunningTask", task.Title)
        : this["Progress_Working"];

    public IReadOnlyList<CleanupTaskItemViewModel> SelectedWarnings => SelectedTasks.Where(item => item.HasWarning).ToArray();
    public bool RequiresAcknowledgment => SelectedTasks.Any(item => item.HasWarning);
    public IReadOnlyList<CleanupTaskItemViewModel> SelectionPreview => SelectedTasks.Take(3).ToArray();
    public string RemainingSelectionText => SelectedTasks.Count > 3
        ? _localization.Format("Summary_More", SelectedTasks.Count - 3)
        : string.Empty;

    public string SelectionCountText => HasSelection
        ? _localization.Format("Summary_SelectedCount", SelectedTasks.Count)
        : this["Summary_NoneSelected"];
    public string SelectionWarningText => _localization.Format("Summary_AcknowledgmentCount", SelectedWarnings.Count);

    private long TotalEstimatedBytes => AllTasks.Sum(item => item.EstimatedBytes ?? 0);
    private long SelectedEstimatedBytes => SelectedTasks.Sum(item => item.EstimatedBytes ?? 0);
    private bool HasMeasuredSelection => SelectedTasks.Any(item => item.EstimatedBytes.HasValue);

    public bool HasMeasuredTotal => AllTasks.Any(item => item.EstimatedBytes.HasValue);
    public double SelectedAreaFraction => TotalEstimatedBytes > 0 ? (double)SelectedEstimatedBytes / TotalEstimatedBytes : 0;
    public string SelectedAreaPercent => TotalEstimatedBytes > 0
        ? SelectedAreaFraction.ToString("P0", _localization.CurrentCulture)
        : "—";

    private string[] TotalAmountParts => FormatBytes(TotalEstimatedBytes).Split(' ', 2);
    public string TotalAmount => HasMeasuredTotal ? TotalAmountParts[0] : "—";
    public string TotalUnit => HasMeasuredTotal ? TotalAmountParts[1] : string.Empty;

    public string ScanStatusText => IsScanning
        ? this["Scan_Running"]
        : _scanFailed
            ? this["Scan_Failed"]
            : _hasScan
                ? _localization.Format("Scan_Result", AllTasks.Count(item => item.EstimatedBytes.HasValue), AllTasks.Count(item => !item.EstimatedBytes.HasValue))
                : this["Scan_Ready"];

    public string SelectionAmount => HasMeasuredSelection || !HasSelection
        ? FormatBytes(SelectedEstimatedBytes)
        : _hasScan ? this["Size_Unmeasured"] : "—";
    public bool HasUnmeasuredSelection => _hasScan && HasMeasuredSelection && SelectedTasks.Any(item => !item.EstimatedBytes.HasValue);
    public string UnmeasuredSelectionText => _localization.Format("Summary_Unmeasured", SelectedTasks.Count(item => !item.EstimatedBytes.HasValue));

    public async Task InitializeAsync()
    {
        await Task.WhenAll(ScanAsync(), CheckForUpdatesCoreAsync());
    }

    [RelayCommand]
    private void Navigate(DashboardPage page) => ActivePage = page;

    [RelayCommand]
    private void FilterTasks(CleanupFilter filter) => ActiveFilter = filter;

    [RelayCommand]
    private void ApplyRecommendedPreset()
    {
        ActiveFilter = CleanupFilter.All;
        SetSelection(task => task.IsRecommended);
    }

    [RelayCommand]
    private void ApplyAdvancedPreset()
    {
        ActiveFilter = CleanupFilter.All;
        SetSelection(_ => true);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ClearSelection() => SetSelection(_ => false);

    private void SetSelection(Func<CleanupTaskItemViewModel, bool> isSelected)
    {
        _changingPreset = true;
        try
        {
            foreach (var item in AllTasks)
            {
                item.IsSelected = isSelected(item);
            }
        }
        finally
        {
            _changingPreset = false;
        }

        RefreshSelection();
    }

    private bool CanScan() => !IsBusy && !IsScanning;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanAsync()
    {
        IsScanning = true;
        _scanFailed = false;
        try
        {
            var definitions = AllTasks.Select(task => task.Definition).ToArray();
            var sizes = await _sizeEstimator.EstimateAsync(definitions);
            _hasScan = true;
            foreach (var item in AllTasks)
            {
                item.SetEstimate(sizes[item.Definition.Id]);
            }
        }
        catch (Exception exception)
        {
            _logger.Error("cleanup.scan.failed", exception);
            _scanFailed = true;
            _hasScan = false;
            foreach (var item in AllTasks)
            {
                item.ResetEstimate();
            }
        }
        finally
        {
            IsScanning = false;
            RefreshEstimates();
        }
    }

    private bool CanRunCleanup() => !IsBusy && !IsScanning && HasSelection;

    [RelayCommand(CanExecute = nameof(CanRunCleanup))]
    private async Task RunCleanupAsync()
    {
        var definitions = SelectedTasks.Select(task => task.Definition).ToArray();
        if (definitions.Length == 0)
        {
            return;
        }

        IsBusy = true;
        IsCleaning = true;
        ActivePage = DashboardPage.History;
        try
        {
            var progress = new Progress<CleanupExecutionProgress>(HandleCleanupProgress);
            var result = await Task.Run(() => _cleanupExecutor.ExecuteAsync(definitions, progress));
            _runs.Insert(0, new RunRecord(DateTimeOffset.Now, result, null));
        }
        catch (Exception exception)
        {
            _logger.Error("cleanup.run.failed", exception);
            _runs.Insert(0, new RunRecord(DateTimeOffset.Now, null, exception.Message));
        }
        finally
        {
            IsCleaning = false;
            IsBusy = false;
            _currentTaskId = null;
            ProgressValue = 0;
            RefreshHistory();
        }

        await ScanAsync();
    }

    private void HandleCleanupProgress(CleanupExecutionProgress progress)
    {
        if (!IsCleaning)
        {
            return;
        }

        _currentTaskId = progress.CurrentTaskId;
        ProgressValue = progress.TotalTasks == 0 ? 0 : (double)progress.CompletedTasks / progress.TotalTasks;
        OnPropertyChanged(nameof(ProgressText));
    }

    private void RefreshHistory()
    {
        History = _runs.Select(run =>
        {
            var timestamp = run.Time.ToString("g", _localization.CurrentCulture);
            if (run.Result is not { } result)
            {
                return new CleanupHistoryItem(this["Result_Failed"], timestamp, run.Error ?? string.Empty, string.Empty, []);
            }

            var summary = _localization.Format("Result_Summary", FormatBytes(result.FreedBytes), result.DeletedCount, result.SkippedCount);
            var details = result.Errors.Count > 0 ? _localization.Format("Result_ErrorCount", result.Errors.Count) : this["Result_NoErrors"];
            var taskLines = result.TaskResults.Select(task =>
            {
                var title = _taskLookup.TryGetValue(task.TaskId, out var item) ? item.Title : task.TaskId.ToString();
                return _localization.Format("History_Task", title, FormatBytes(task.FreedBytes), task.DeletedCount, task.SkippedCount);
            }).ToArray();
            return new CleanupHistoryItem(this["Result_Completed"], timestamp, summary, details, taskLines);
        }).ToArray();
        OnPropertyChanged(nameof(HasHistory));
    }

    private bool CanCheckForUpdates() => !IsBusy && !IsCheckingForUpdates;

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private Task CheckForUpdatesAsync() => CheckForUpdatesCoreAsync();

    private bool CanInstallUpdate() => !IsBusy && !IsScanning && IsUpdateAvailable;

    [RelayCommand(CanExecute = nameof(CanInstallUpdate))]
    private async Task InstallUpdateAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _updateService.DownloadAndApplyAsync();
            UpdateStatusMessage = result.Started
                ? this["Update_InstallStarted"]
                : _localization.Format("Update_Error", result.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task CheckForUpdatesCoreAsync()
    {
        IsCheckingForUpdates = true;
        try
        {
            _lastUpdateStatus = await _updateService.CheckForUpdatesAsync();
            IsUpdateAvailable = _lastUpdateStatus.IsUpdateAvailable;
        }
        finally
        {
            IsCheckingForUpdates = false;
            RefreshUpdateMessage();
        }
    }

    private void RefreshUpdateMessage()
    {
        UpdateStatusMessage = _lastUpdateStatus switch
        {
            _ when IsCheckingForUpdates => this["Update_Checking"],
            null or { IsConfigured: false } => this["Update_NotConfigured"],
            { IsInstalled: false } => this["Update_NotInstalled"],
            { IsUpdateAvailable: true } status => _localization.Format("Update_Available", status.AvailableVersion ?? "?"),
            { Message.Length: > 0 } status => _localization.Format("Update_Error", status.Message),
            _ => this["Update_UpToDate"]
        };
    }

    [RelayCommand]
    private void OpenLogs()
    {
        Process.Start(new ProcessStartInfo { FileName = _logger.LogDirectoryPath, UseShellExecute = true, Verb = "open" });
    }

    [RelayCommand]
    private void UseTurkish() => _localization.SetCulture("tr-TR");

    [RelayCommand]
    private void UseEnglish() => _localization.SetCulture("en-US");

    partial void OnActivePageChanged(DashboardPage value)
    {
        OnPropertyChanged(nameof(IsCleanupPage));
        OnPropertyChanged(nameof(IsHistoryPage));
        OnPropertyChanged(nameof(IsSettingsPage));
    }

    partial void OnActiveFilterChanged(CleanupFilter value)
    {
        VisibleTasks = value switch
        {
            CleanupFilter.Recommended => AllTasks.Where(item => item.IsRecommended).ToArray(),
            CleanupFilter.Review => AllTasks.Where(item => item.HasWarning).ToArray(),
            _ => AllTasks
        };
        OnPropertyChanged(nameof(IsAllFilter));
        OnPropertyChanged(nameof(IsRecommendedFilter));
        OnPropertyChanged(nameof(IsReviewFilter));
    }

    partial void OnIsLightThemeChanged(bool value)
    {
        OnPropertyChanged(nameof(ThemeToggleText));
        OnPropertyChanged(nameof(ThemeToggleGlyph));
    }

    partial void OnIsBusyChanged(bool value)
    {
        RefreshCommands();
        OnPropertyChanged(nameof(IsSelectionEditable));
        CheckForUpdatesCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsScanningChanged(bool value)
    {
        RefreshCommands();
        OnPropertyChanged(nameof(ScanStatusText));
    }

    partial void OnIsCheckingForUpdatesChanged(bool value)
    {
        CheckForUpdatesCommand.NotifyCanExecuteChanged();
        RefreshUpdateMessage();
    }

    partial void OnIsUpdateAvailableChanged(bool value) => InstallUpdateCommand.NotifyCanExecuteChanged();

    private void OnTaskSelectionChanged(object? sender, EventArgs e)
    {
        if (!_changingPreset)
        {
            RefreshSelection();
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        foreach (var task in AllTasks)
        {
            task.RefreshText();
        }
        RefreshHistory();
        RefreshUpdateMessage();
        OnPropertyChanged(string.Empty);
    }

    private void RefreshSelection()
    {
        SelectedTasks = AllTasks.Where(item => item.IsSelected).ToArray();
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionCountText));
        OnPropertyChanged(nameof(SelectionPreview));
        OnPropertyChanged(nameof(RemainingSelectionText));
        OnPropertyChanged(nameof(SelectedWarnings));
        OnPropertyChanged(nameof(RequiresAcknowledgment));
        OnPropertyChanged(nameof(SelectionWarningText));
        RefreshSelectionEstimates();
        RunCleanupCommand.NotifyCanExecuteChanged();
        ClearSelectionCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanReview));
    }

    private void RefreshEstimates()
    {
        OnPropertyChanged(nameof(HasMeasuredTotal));
        OnPropertyChanged(nameof(TotalAmount));
        OnPropertyChanged(nameof(TotalUnit));
        OnPropertyChanged(nameof(ScanStatusText));
        RefreshSelectionEstimates();
    }

    private void RefreshSelectionEstimates()
    {
        OnPropertyChanged(nameof(SelectionAmount));
        OnPropertyChanged(nameof(HasUnmeasuredSelection));
        OnPropertyChanged(nameof(UnmeasuredSelectionText));
        OnPropertyChanged(nameof(SelectedAreaFraction));
        OnPropertyChanged(nameof(SelectedAreaPercent));
    }

    private void RefreshCommands()
    {
        RunCleanupCommand.NotifyCanExecuteChanged();
        ScanCommand.NotifyCanExecuteChanged();
        InstallUpdateCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanReview));
    }

    private string FormatBytes(long bytes) => ByteSizeFormatter.Format(bytes, _localization.CurrentCulture);

    private sealed record RunRecord(DateTimeOffset Time, CleanupResult? Result, string? Error);
}
