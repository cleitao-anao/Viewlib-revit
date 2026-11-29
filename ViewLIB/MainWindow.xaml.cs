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

        // Verifica se é a primeira vez que o app está sendo aberto
        if (ViewLIB.Services.AppSettings.IsFirstRun())
        {
            ViewLIB.Services.AppSettings.SetFirstRunCompleted();
            var onboarding = new ViewLIB.Views.OnboardingWindow();
            onboarding.Owner = this;
            onboarding.ShowDialog();
        }
    }

    // ─── Título de Janela Customizado ───────────────────────────────────────
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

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

    private Point _dragStartPoint;

    private void FileTree_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
    }

    private void TreeView_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
        {
            Point mousePos = e.GetPosition(null);
            Vector diff = _dragStartPoint - mousePos;

            if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
            {
                if (sender is FrameworkElement fe && fe.DataContext is ViewLIB.Models.FileItem file)
                {
                    DragDrop.DoDragDrop(fe, file.FullPath, DragDropEffects.Move);
                }
                else if (sender is FrameworkElement fe2 && fe2.DataContext is ViewLIB.Models.FolderItem folder)
                {
                    DragDrop.DoDragDrop(fe2, folder.FullPath, DragDropEffects.Move);
                }
            }
        }
    }

    private void TreeViewItem_DragEnter(object sender, DragEventArgs e)
    {
        if (sender is System.Windows.Controls.TreeViewItem tvi)
        {
            tvi.Background = TryFindResource("HoverBg") as System.Windows.Media.Brush
                ?? new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2A2F2A"));
            e.Handled = true;
        }
    }

    private void TreeViewItem_DragLeave(object sender, DragEventArgs e)
    {
        if (sender is System.Windows.Controls.TreeViewItem tvi)
        {
            tvi.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
            e.Handled = true;
        }
    }

    private void TreeViewItem_Drop(object sender, DragEventArgs e)
    {
        if (sender is System.Windows.Controls.TreeViewItem tvi)
        {
            tvi.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
            
            if (e.Data.GetDataPresent(DataFormats.StringFormat))
            {
                string sourcePath = (string)e.Data.GetData(DataFormats.StringFormat);
                string targetPath = string.Empty;

                if (tvi.DataContext is ViewLIB.Models.FileItem file)
                {
                    targetPath = file.FullPath;
                }
                else if (tvi.DataContext is ViewLIB.Models.FolderItem folder)
                {
                    targetPath = folder.FullPath;
                }

                if (System.IO.File.Exists(targetPath))
                {
                    targetPath = System.IO.Path.GetDirectoryName(targetPath) ?? string.Empty;
                }

                if (!string.IsNullOrEmpty(targetPath) && DataContext is MainViewModel vm)
                {
                    vm.ProcessDragDropMove(sourcePath, targetPath);
                }
            }
            e.Handled = true;
        }
    }

    private void Modal_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Previne que o clique dentro do modal feche ele (evento de clique no fundo escuro)
        e.Handled = true;
    }

    // Reseta o pan/zoom quando seleciona um novo arquivo (mantido placeholder)
    protected override void OnPropertyChanged(System.Windows.DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        (DataContext as IDisposable)?.Dispose();
        base.OnClosed(e);
    }
}