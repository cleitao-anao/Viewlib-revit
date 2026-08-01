using System.Collections.ObjectModel;
using System.IO;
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
    }
}
