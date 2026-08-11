using System.Windows;
using ViewLIB.ViewModels;

namespace ViewLIB;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Passa a referência do Viewport3DX para o ViewModel
        // para permitir a captura de thumbnails offscreen
        if (DataContext is MainViewModel vm)
        {
            vm.SetViewport(Viewport);
        }
    }

    private void FileTree_Expanded(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Controls.TreeViewItem tvi && 
            tvi.DataContext is ViewLIB.Models.FolderItem folder)
        {
            if (DataContext is MainViewModel vm)
            {
                vm.ExpandFolderCommand.Execute(folder);
            }
        }
    }
}