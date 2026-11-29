using System;
using System.Configuration;
using System.Data;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using ViewLIB.Services;
using ViewLIB.Views;

namespace ViewLIB;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Dispara a verificação de atualizações em segundo plano após a inicialização
        Dispatcher.InvokeAsync(CheckAndNotifyUpdateAsync, DispatcherPriority.Background);
    }

    private async void CheckAndNotifyUpdateAsync()
    {
        try
        {
            var updateInfo = await UpdateService.CheckForUpdatesAsync();

            if (updateInfo != null)
            {
                // Exibe a janela de notificação se houver atualização disponível
                var updateWindow = new UpdateWindow(updateInfo);
                if (MainWindow is { IsVisible: true })
                    updateWindow.Owner = MainWindow;
                updateWindow.ShowDialog();
            }
        }
        catch (Exception ex)
        {
            // Ignora os erros silenciosamente para que não impactem o uso do aplicativo
            Debug.WriteLine($"Erro durante a verificação de atualizações: {ex.Message}");
        }
    }
}