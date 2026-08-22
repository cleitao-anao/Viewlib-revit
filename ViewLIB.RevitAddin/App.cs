using System;
using System.IO;
using System.Reflection;
using Autodesk.Revit.UI;

namespace ViewLIB.RevitAddin
{
    public class App : IExternalApplication
    {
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

            return Result.Succeeded;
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
