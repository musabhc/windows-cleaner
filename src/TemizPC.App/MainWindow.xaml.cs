using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using TemizPC.App.ViewModels;

namespace TemizPC.App;

public partial class MainWindow : Window
{
    private static readonly DependencyPropertyKey IsCompactLayoutPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsCompactLayout), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));
    private static readonly DependencyPropertyKey IsWideLayoutPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsWideLayout), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    private readonly MainWindowViewModel _viewModel;

    public bool IsCompactLayout => (bool)GetValue(IsCompactLayoutPropertyKey.DependencyProperty);
    public bool IsWideLayout => (bool)GetValue(IsWideLayoutPropertyKey.DependencyProperty);

    public MainWindow(MainWindowViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        _viewModel.PropertyChanged += ViewModel_OnPropertyChanged;
        SystemParameters.StaticPropertyChanged += SystemParameters_OnPropertyChanged;
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.PropertyChanged -= ViewModel_OnPropertyChanged;
        SystemParameters.StaticPropertyChanged -= SystemParameters_OnPropertyChanged;
        base.OnClosed(e);
    }

    private void ViewModel_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.ActivePage))
        {
            TasksScroll.ScrollToTop();
            SummaryScroll.ScrollToTop();
            UtilityScroll.ScrollToTop();
        }
    }

    private void WindowContent_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 1000;
        var wide = e.NewSize.Width >= 1460;
        SetValue(IsCompactLayoutPropertyKey, compact);
        SetValue(IsWideLayoutPropertyKey, wide);
        SidebarColumn.Width = new GridLength(compact ? 172 : 194);
        SummaryColumn.Width = new GridLength(wide ? 370 : compact ? 252 : 290);
        SummaryPreviewArea.Visibility = e.NewSize.Height < 680 ? Visibility.Collapsed : Visibility.Visible;
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        UpdateMaximizedInsets();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        UpdateMaximizedInsets();
    }

    private void SystemParameters_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.WorkArea) && WindowState == WindowState.Maximized)
        {
            Dispatcher.InvokeAsync(UpdateMaximizedInsets, DispatcherPriority.Loaded);
        }
    }

    private void UpdateMaximizedInsets()
    {
        if (WindowContent is null || PresentationSource.FromVisual(this) is not HwndSource source)
        {
            return;
        }

        if (WindowState != WindowState.Maximized)
        {
            WindowContent.Margin = default;
            return;
        }

        const uint monitorDefaultToNearest = 2;
        var monitor = MonitorFromWindow(source.Handle, monitorDefaultToNearest);
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            return;
        }

        // WindowChrome can clip the HWND to the work area while WPF still lays out the larger client surface.
        var topLeft = PointFromScreen(new Point(info.WorkArea.Left, info.WorkArea.Top));
        var bottomRight = PointFromScreen(new Point(info.WorkArea.Right, info.WorkArea.Bottom));
        WindowContent.Margin = new Thickness(
            Math.Max(0, topLeft.X),
            Math.Max(0, topLeft.Y),
            Math.Max(0, ActualWidth - bottomRight.X),
            Math.Max(0, ActualHeight - bottomRight.Y));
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

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public NativeRectangle MonitorArea;
        public NativeRectangle WorkArea;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
