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
            
            var button = ribbonPanel.AddItem(buttonData) as PushButton;

            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }
    }
}
