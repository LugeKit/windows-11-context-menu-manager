using Avalonia.Controls;
using Windows11ContextMenuManager.ViewModels;

namespace Windows11ContextMenuManager.Views;

public partial class AddExtensionWindow : Window
{
    public AddExtensionWindow()
    {
        InitializeComponent();
    }

    public AddExtensionWindow(ExtensionsTabViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }
}
