using System.Windows;
using TemizPC.App.ViewModels;

namespace TemizPC.App;

public partial class CleanupReviewWindow : Window
{
    private readonly MainWindowViewModel _viewModel;

    public CleanupReviewWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    private void Confirm_OnClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.RequiresAcknowledgment || Acknowledgment.IsChecked == true)
        {
            DialogResult = true;
        }
    }
}
