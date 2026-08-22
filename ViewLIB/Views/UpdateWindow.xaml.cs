using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using ViewLIB.Services;

namespace ViewLIB.Views;

public partial class UpdateWindow : Window
{
    private readonly UpdateInfo _updateInfo;

    public UpdateWindow(UpdateInfo updateInfo)
    {
        InitializeComponent();
        _updateInfo = updateInfo;

        // Atribuindo os dados da atualização para a interface
        TxtCurrentVersion.Text = $"Versão atual: {_updateInfo.CurrentVersion}";
        TxtNewVersion.Text = $"Nova versão: {_updateInfo.NewVersion}";
        TxtReleaseNotes.Text = _updateInfo.ReleaseNotes;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Permite arrastar a janela usando a barra de título customizada
        if (e.ChangedButton == MouseButton.Left)
        {
            DragMove();
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void BtnLater_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void BtnUpdate_Click(object sender, RoutedEventArgs e)
    {
        // Desabilita botões e mostra progresso
        BtnUpdate.IsEnabled = false;
        BtnLater.IsEnabled = false;
        ProgressBarUpdate.Visibility = Visibility.Visible;
        TxtStatus.Visibility = Visibility.Visible;
        TxtStatus.Text = "Baixando atualização...";

        var progress = new Progress<double>(percent =>
        {
            ProgressBarUpdate.Value = percent;
        });

        // Inicia download
        var filePath = await UpdateService.DownloadUpdateAsync(_updateInfo.DownloadUrl, progress);

        if (!string.IsNullOrEmpty(filePath))
        {
            TxtStatus.Text = "Pronto! Iniciando instalador...";
            
            try
            {
                // Inicia o instalador baixado
                Process.Start(new ProcessStartInfo
                {
                    FileName = filePath,
                    UseShellExecute = true
                });

                // Encerra a aplicação principal para permitir que o instalador prossiga
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"Erro ao iniciar instalador: {ex.Message}";
                BtnUpdate.IsEnabled = true;
                BtnLater.IsEnabled = true;
            }
        }
        else
        {
            TxtStatus.Text = "Erro ao baixar a atualização.";
            BtnUpdate.IsEnabled = true;
            BtnLater.IsEnabled = true;
        }
    }
}
