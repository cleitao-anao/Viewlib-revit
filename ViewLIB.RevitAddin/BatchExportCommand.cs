using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

namespace ViewLIB.RevitAddin
{
    [Transaction(TransactionMode.Manual)]
    public class BatchExportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var uiapp = commandData.Application;

            // 1. Verificar se existe exportação sob demanda pendente
            string pendingFile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ViewLIB", "pending_export.json");

            if (File.Exists(pendingFile))
            {
                return ExecuteSingleExport(uiapp, pendingFile);
            }

            // 2. Fluxo interativo existente (em lote)
            return ExecuteBatchExport(uiapp);
        }

        private Result ExecuteBatchExport(UIApplication uiapp)
        {
            // 1. Escolher pasta
            var dialog = new OpenFolderDialog();
            dialog.Title = "Selecione a pasta raiz com seus arquivos .rfa / .rvt";

            if (dialog.ShowDialog() != true)
                return Result.Cancelled;

            string rootFolder = dialog.FolderName;

            // 2. Encontrar arquivos
            var files = Directory.GetFiles(rootFolder, "*.*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".rfa", StringComparison.OrdinalIgnoreCase) || 
                            f.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (files.Count == 0)
            {
                TaskDialog.Show("ViewLIB", "Nenhum arquivo .rfa ou .rvt encontrado na pasta selecionada.");
                return Result.Cancelled;
            }

            int successCount = 0;
            int errorCount = 0;

            // 3. Preparar diretório de cache
            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB", "ModelCache");
            if (!Directory.Exists(cacheDir))
                Directory.CreateDirectory(cacheDir);

            // Ignorar caixas de diálogo e avisos temporariamente
            uiapp.DialogBoxShowing += Uiapp_DialogBoxShowing;
            uiapp.Application.FailuresProcessing += Application_FailuresProcessing;

            foreach (var file in files)
            {
                Document? doc = null;
                try
                {
                    // Abrir em modo invisível
                    var openOptions = new OpenOptions();
                    
                    ModelPath modelPath = ModelPathUtils.ConvertUserVisiblePathToModelPath(file);
                    doc = uiapp.Application.OpenDocumentFile(modelPath, openOptions);

                    if (doc != null)
                    {
                        ExportToGlb(doc, file, cacheDir);
                        successCount++;
                    }
                }
                catch (Exception ex)
                {
                    errorCount++;
                    System.Diagnostics.Debug.WriteLine($"[ViewLIB] Erro ao exportar {file}: {ex.Message}");
                }
                finally
                {
                    if (doc != null)
                    {
                        doc.Close(false); // Fecha sem salvar
                    }
                }
            }

            uiapp.Application.FailuresProcessing -= Application_FailuresProcessing;
            uiapp.DialogBoxShowing -= Uiapp_DialogBoxShowing;

            TaskDialog.Show("ViewLIB", $"Exportação concluída!\nSucesso: {successCount}\nErros: {errorCount}");
            return Result.Succeeded;
        }

        public Result ExecuteSingleExport(UIApplication uiapp, string pendingFilePath)
        {
            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB", "ModelCache");
            if (!Directory.Exists(cacheDir))
                Directory.CreateDirectory(cacheDir);

            try
            {
                // Ler o arquivo sentinela
                string json = File.ReadAllText(pendingFilePath);
                using var doc = JsonDocument.Parse(json);
                string? sourceFilePath = doc.RootElement.GetProperty("sourceFilePath").GetString();

                if (string.IsNullOrEmpty(sourceFilePath) || !File.Exists(sourceFilePath))
                {
                    App.Log("Arquivo de origem não encontrado no sentinela: " + sourceFilePath);
                    return Result.Failed;
                }

                App.Log($"Starting export for: {sourceFilePath}");

                // Suprimir diálogos e avisos de falha na abertura
                uiapp.DialogBoxShowing += Uiapp_DialogBoxShowing;
                uiapp.Application.FailuresProcessing += Application_FailuresProcessing;

                Document? rvtDoc = null;
                try
                {
                    var openOptions = new OpenOptions();
                    App.Log("Opening document...");
                    ModelPath modelPath = ModelPathUtils.ConvertUserVisiblePathToModelPath(sourceFilePath);
                    rvtDoc = uiapp.Application.OpenDocumentFile(modelPath, openOptions);

                    if (rvtDoc != null)
                    {
                        App.Log("Document opened successfully. Calling ExportToGlb...");
                        ExportToGlb(rvtDoc, sourceFilePath, cacheDir);
                        App.Log("ExportToGlb completed.");
                    }
                    else
                    {
                        App.Log("OpenDocumentFile returned null.");
                    }
                }
                catch (Exception ex)
                {
                    App.Log($"Erro na exportação individual: {ex.Message}\n{ex.StackTrace}");
                    return Result.Failed;
                }
                finally
                {
                    if (rvtDoc != null) rvtDoc.Close(false);
                    uiapp.Application.FailuresProcessing -= Application_FailuresProcessing;
                    uiapp.DialogBoxShowing -= Uiapp_DialogBoxShowing;
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                App.Log($"Erro ao ler pending_export.json: {ex.Message}\n{ex.StackTrace}");
                return Result.Failed;
            }
        }

        private void Application_FailuresProcessing(object? sender, FailuresProcessingEventArgs e)
        {
            var accessor = e.GetFailuresAccessor();
            accessor.DeleteAllWarnings();
        }

        private void Uiapp_DialogBoxShowing(object? sender, DialogBoxShowingEventArgs e)
        {
            // Tenta fechar qualquer aviso ou diálogo que apareça (ex: arquivo foi atualizado)
            if (e is TaskDialogShowingEventArgs)
            {
                e.OverrideResult(1001); // 1001 = IDOK, ou simula o clique padrão
            }
            else
            {
                e.OverrideResult(1); // 1 = IDOK para caixas Win32
            }
        }

        private void ExportToGlb(Document doc, string originalFilePath, string cacheDir)
        {
            // Determinar o nome do cache usando SHA256 do caminho (mesma lógica do ThumbnailService)
            string hash = ComputeHash(originalFilePath);
            string glbPath = Path.Combine(cacheDir, $"{hash}.glb");

            // Pegar a vista 3D padrão do documento
            var view3D = new FilteredElementCollector(doc)
                .OfClass(typeof(View3D))
                .Cast<View3D>()
                .FirstOrDefault(v => !v.IsTemplate && v.IsAssemblyView == false);

            // Se o documento (ex: família .rfa) não tiver View3D salva, cria uma vista 3D isométrica temporária
            if (view3D == null)
            {
                var viewFamilyType = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewFamilyType))
                    .Cast<ViewFamilyType>()
                    .FirstOrDefault(vft => vft.ViewFamily == ViewFamily.ThreeDimensional);

                if (viewFamilyType != null)
                {
                    using var tx = new Transaction(doc, "Create Temp 3D View");
                    if (tx.Start() == TransactionStatus.Started)
                    {
                        view3D = View3D.CreateIsometric(doc, viewFamilyType.Id);
                        tx.Commit();
                    }
                }
            }

            if (view3D == null)
            {
                throw new InvalidOperationException("Nenhuma visualização 3D encontrada.");
            }

            // Iniciar a exportação customizada
            var exportContext = new GltfExportContext(doc, glbPath);
            var exporter = new CustomExporter(doc, exportContext);
            exporter.ShouldStopOnError = false;
            exporter.IncludeGeometricObjects = false; // Queremos meshes renderizados

            exporter.Export(view3D);
        }

        private static string ComputeHash(string input)
        {
            var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(input.ToLowerInvariant()));
            return Convert.ToHexString(hashBytes).ToLowerInvariant();
        }
    }
}
