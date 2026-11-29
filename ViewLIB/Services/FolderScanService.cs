using System.Collections.ObjectModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ViewLIB.Models;

namespace ViewLIB.Services
{
    /// <summary>
    /// Serviço responsável por escanear uma pasta raiz e retornar
    /// a árvore de FolderItem/FileItem para o TreeView.
    /// </summary>
    public class FolderScanService
    {
        /// <summary>
        /// Retorna os itens de primeiro nível da pasta raiz.
        /// As subpastas usam lazy loading (expandem sob demanda).
        /// </summary>
        public ObservableCollection<object> ScanRoot(string rootPath)
        {
            var result = new ObservableCollection<object>();

            if (!Directory.Exists(rootPath))
                return result;

            try
            {
                // Subpastas no nível raiz
                foreach (var dir in Directory.GetDirectories(rootPath)
                             .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
                {
                    result.Add(new FolderItem(dir));
                }

                // Arquivos suportados no nível raiz
                foreach (var file in Directory.GetFiles(rootPath)
                             .Where(FileItem.IsSupported)
                             .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
                {
                    result.Add(new FileItem(file));
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }

            return result;
        }

        /// <summary>
        /// Extrai assincronamente miniaturas e metadados nativos (OLE/CFB) para itens <c>.rfa</c> e <c>.rvt</c>
        /// sem bloquear a thread de UI.
        /// </summary>
        public async Task HydrateRevitMetadataAsync(
            IEnumerable<object> items,
            RevitMetadataService metadataService,
            TagsService? tagsService = null,
            Action<FileItem, RevitFileMetadata>? onItemHydrated = null,
            CancellationToken cancellationToken = default)
        {
            var revitFiles = items.OfType<FileItem>().Where(f => f.IsConvertible).ToList();
            if (revitFiles.Count == 0)
                return;

            using var throttle = new SemaphoreSlim(4, 4);
            var tasks = revitFiles.Select(async fileItem =>
            {
                bool acquired = false;
                try
                {
                    await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
                    acquired = true;

                    var metadata = await metadataService
                        .GetOrExtractMetadataAsync(fileItem.FullPath, cancellationToken)
                        .ConfigureAwait(false);

                    if (metadata == null)
                        return;

                    if (tagsService != null && metadata.SuggestedTags.Count > 0)
                    {
                        foreach (var tag in metadata.SuggestedTags)
                            tagsService.AddTag(fileItem.FullPath, tag);
                    }

                    onItemHydrated?.Invoke(fileItem, metadata);
                }
                catch (OperationCanceledException)
                {
                    // Cancelamento esperado ao trocar de pasta
                }
                catch
                {
                    // Resiliência: nunca propagar erro de leitura de arquivo individual
                }
                finally
                {
                    if (acquired)
                        throttle.Release();
                }
            });

            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
    }
}
