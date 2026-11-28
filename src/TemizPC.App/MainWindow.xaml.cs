using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using TemizPC.App.ViewModels;

namespace TemizPC.App;

public partial class MainWindow : Window
{
    private static readonly DependencyPropertyKey IsCompactLayoutPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsCompactLayout), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    private readonly MainWindowViewModel _viewModel;

    public bool IsCompactLayout => (bool)GetValue(IsCompactLayoutPropertyKey.DependencyProperty);

    public MainWindow(MainWindowViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        _viewModel.PropertyChanged += ViewModel_OnPropertyChanged;
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.PropertyChanged -= ViewModel_OnPropertyChanged;
        base.OnClosed(e);
    }

    private void ViewModel_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.ActivePage))
        {
            WorkspaceScroll.ScrollToTop();
        }
    }

    private void Workspace_OnScrollChanged(object sender, ScrollChangedEventArgs e) => PositionSummary();

    private void SummaryLayout_OnSizeChanged(object sender, SizeChangedEventArgs e) => PositionSummary();

    private void Window_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (SidebarColumn is null || SummaryPreviewArea is null)
        {
            return;
        }

        var compact = e.NewSize.Width < 1000;
        SetValue(IsCompactLayoutPropertyKey, compact);
        SidebarColumn.Width = new GridLength(compact ? 172 : 194);
        SummaryPreviewArea.Visibility = e.NewSize.Height < 680 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void PositionSummary()
    {
        if (SummaryOffset is null || !_viewModel.IsCleanupPage)
        {
            return;
        }

        // Shift only the rendering of the card so scrolling never reflows the task list.
        var introHeight = WorkspaceContent.Margin.Top + CleanupIntro.ActualHeight;
        var availableTravel = Math.Max(0, OptionsLayout.ActualHeight - SummaryCard.ActualHeight);
        var fitsViewport = SummaryCard.ActualHeight + 32 <= WorkspaceScroll.ViewportHeight;
        SummaryOffset.Y = fitsViewport
            ? Math.Clamp(WorkspaceScroll.VerticalOffset - introHeight + 16, 0, availableTravel)
            : 0;
    }

    private async void Review_OnClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanReview)
        {
            return;
        }

        var review = new CleanupReviewWindow(_viewModel)
        {
            Owner = this,
            MaxHeight = Math.Max(300, ActualHeight - 36)
        };
        ReviewBackdrop.Visibility = Visibility.Visible;
        bool confirmed;
        try
        {
            confirmed = review.ShowDialog() == true;
        }
        finally
        {
            ReviewBackdrop.Visibility = Visibility.Collapsed;
        }

        if (confirmed)
        {
            await _viewModel.RunCleanupCommand.ExecuteAsync(null);
        }
    }

    private void Theme_OnClick(object sender, RoutedEventArgs e)
    {
        var nextLightTheme = !_viewModel.IsLightTheme;
        var file = nextLightTheme ? "Light.xaml" : "Dark.xaml";
        Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"/TemizPC.App;component/Themes/{file}", UriKind.Relative)
        };
        _viewModel.IsLightTheme = nextLightTheme;
    }

    private void Minimize_OnClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void Maximize_OnClick(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(this);
        }
        else
        {
            SystemCommands.MaximizeWindow(this);
        }
    }

    private void Close_OnClick(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);
}
