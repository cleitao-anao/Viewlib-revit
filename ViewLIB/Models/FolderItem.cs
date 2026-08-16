using System.Collections.ObjectModel;
using System.IO;

namespace ViewLIB.Models
{
    /// <summary>
    /// Representa uma pasta na árvore lateral. Suporta carregamento lazy dos filhos.
    /// </summary>
    public class FolderItem
    {
        public string Name { get; }
        public string FullPath { get; }

        /// <summary>
        /// Filhos do nó (pastas e arquivos). Populado ao expandir.
        /// </summary>
        public ObservableCollection<object> Children { get; } = new();

        private bool _isLoaded = false;

        // Sentinela: mantém um filho "dummy" para que a seta de expansão apareça
        // no TreeView antes do carregamento real.
        private static readonly object DummyChild = new();

        public FolderItem(string fullPath, bool preloadChildren = false)
        {
            FullPath = fullPath;
            Name = Path.GetFileName(fullPath);
            if (string.IsNullOrEmpty(Name))
                Name = fullPath; // raiz de drive (ex: "C:\")

            if (preloadChildren)
                LoadChildren();
            else
                Children.Add(DummyChild); // força seta de expansão
        }

        public bool IsLoaded => _isLoaded;

        /// <summary>
        /// Carrega subpastas e arquivos suportados. Chamado ao expandir o nó.
        /// </summary>
        public void LoadChildren(bool forceReload = false)
        {
            if (_isLoaded && !forceReload) return;
            _isLoaded = true;
            Children.Clear();

            try
            {
                // Subpastas primeiro
                foreach (var dir in Directory.GetDirectories(FullPath)
                             .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
                {
                    Children.Add(new FolderItem(dir));
                }

                // Arquivos suportados
                foreach (var file in Directory.GetFiles(FullPath)
                             .Where(FileItem.IsSupported)
                             .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
                {
                    Children.Add(new FileItem(file));
                }
            }
            catch (UnauthorizedAccessException) { /* Ignora pastas sem permissão */ }
            catch (IOException) { /* Ignora erros de I/O */ }
        }

        public override string ToString() => Name;
    }
}
