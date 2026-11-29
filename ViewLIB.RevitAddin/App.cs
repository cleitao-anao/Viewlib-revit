using System;
using System.IO;
using System.Reflection;
using Autodesk.Revit.UI;

namespace ViewLIB.RevitAddin
{
    public class App : IExternalApplication
    {
        public static void Log(string message)
        {
            try
            {
                string logFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB", "debug_log.txt");
                File.AppendAllText(logFile, $"[{DateTime.Now:HH:mm:ss}] [Revit Addin] {message}\n");
            }
            catch { }
        }

        public Result OnStartup(UIControlledApplication application)
        {
            // Criar a aba e o painel no Revit
            string tabName = "ViewLIB";
            string panelName = "Exportação";

            try
            {
                application.CreateRibbonTab(tabName);
            }
            catch (Exception)
            {
                // A aba já pode existir
            }

            var ribbonPanel = application.CreateRibbonPanel(tabName, panelName);

            // Adicionar o botão
            string thisAssemblyPath = Assembly.GetExecutingAssembly().Location;
            var buttonData = new PushButtonData(
                "cmdBatchExportGltf",
                "Exportar GLB",
                thisAssemblyPath,
                "ViewLIB.RevitAddin.BatchExportCommand");

            buttonData.ToolTip = "Exporta famílias (RFA) e projetos (RVT) em lote para GLB para uso no ViewLIB.";
            
            // Generate icon
            buttonData.LargeImage = CreateIcon();
            
            var button = ribbonPanel.AddItem(buttonData) as PushButton;

            // Registrar evento para conversão sob demanda
            string pendingFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB", "pending_export.json");
            if (File.Exists(pendingFile))
            {
                Log($"Found pending_export.json at startup. Hooking Idling event.");
                application.Idling += Application_Idling;
            }

            return Result.Succeeded;
        }

        private void Application_Idling(object? sender, Autodesk.Revit.UI.Events.IdlingEventArgs e)
        {
            if (sender is not UIApplication uiapp) return;
            uiapp.Idling -= Application_Idling; // Rodar apenas uma vez
            
            Log("Application_Idling triggered.");

            string pendingFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB", "pending_export.json");
            if (File.Exists(pendingFile))
            {
                try
                {
                    Log("Executing ExecuteSingleExport...");
                    var cmd = new BatchExportCommand();
                    cmd.ExecuteSingleExport(uiapp, pendingFile);
                    Log("ExecuteSingleExport finished.");
                }
                catch (Exception ex)
                {
                    Log($"Erro no OnStartup/Idling: {ex.Message}\n{ex.StackTrace}");
                }
                finally
                {
                    Log("Attempting to close Revit...");
                    // Remove o arquivo de pending para evitar loop
                    try { File.Delete(pendingFile); } catch { }

                    // Força o encerramento limpo
                    var commandId = RevitCommandId.LookupPostableCommandId(PostableCommand.ExitRevit);
                    if (commandId != null && uiapp.CanPostCommand(commandId))
                    {
                        Log("Posting ExitRevit command.");
                        uiapp.PostCommand(commandId);
                    }
                    else
                    {
                        Log("Cannot post ExitRevit command. Forcing Kill().");
                        System.Diagnostics.Process.GetCurrentProcess().Kill();
                    }
                }
            }
        }

        private System.Windows.Media.ImageSource CreateIcon()
        {
            var geometry = new System.Windows.Media.GeometryGroup();
            
            // Um quadrado (caixa de saída)
            var rect = new System.Windows.Media.RectangleGeometry(new System.Windows.Rect(4, 12, 24, 16));
            rect.RadiusX = 2;
            rect.RadiusY = 2;
            geometry.Children.Add(rect);
            
            // Uma seta para cima
            var path = new System.Windows.Media.PathGeometry();
            var figure = new System.Windows.Media.PathFigure();
            figure.StartPoint = new System.Windows.Point(16, 22);
            figure.Segments.Add(new System.Windows.Media.LineSegment(new System.Windows.Point(16, 4), true));
            figure.Segments.Add(new System.Windows.Media.LineSegment(new System.Windows.Point(10, 10), true));
            figure.Segments.Add(new System.Windows.Media.LineSegment(new System.Windows.Point(16, 4), false));
            figure.Segments.Add(new System.Windows.Media.LineSegment(new System.Windows.Point(22, 10), true));
            path.Figures.Add(figure);
            
            geometry.Children.Add(path);

            var drawing = new System.Windows.Media.GeometryDrawing();
            drawing.Geometry = geometry;
            drawing.Pen = new System.Windows.Media.Pen(System.Windows.Media.Brushes.MediumSeaGreen, 3);
            drawing.Pen.StartLineCap = System.Windows.Media.PenLineCap.Round;
            drawing.Pen.EndLineCap = System.Windows.Media.PenLineCap.Round;
            drawing.Pen.LineJoin = System.Windows.Media.PenLineJoin.Round;

            var dImage = new System.Windows.Media.DrawingImage(drawing);
            dImage.Freeze();
            return dImage;
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }
    }
}
