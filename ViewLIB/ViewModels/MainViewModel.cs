using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HelixToolkit;
using HelixToolkit.Maths;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using Microsoft.Win32;
using ViewLIB.Models;
using ViewLIB.Services;

namespace ViewLIB.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        // ─── Serviços ────────────────────────────────────────────────────────
        private readonly FolderScanService _folderScan = new();
        private readonly ModelLoaderService _modelLoader = new();
        private readonly ThumbnailService _thumbnailService = new();
        private readonly FavoritesService _favoritesService = new();
        private readonly TagsService _tagsService = new();
        private readonly DwgConversionService _dwgConversion = new();
        private readonly DxfRenderService _dxfRenderer = new();
        private readonly FileSystemService _fileSystem = new();

        // ─── Modais (UI State) ───────────────────────────────────────────
        [ObservableProperty]
        private bool _isRenameModalOpen;
        [ObservableProperty]
        private string _renameModalTitle = string.Empty;
        [ObservableProperty]
        private string _renameInputText = string.Empty;
        private object? _contextItem;
        private bool _isCreatingFolder;

        [ObservableProperty]
        private bool _isTagsModalOpen;
        private FileItem? _contextFileItemForTags;
        [ObservableProperty]
        private string _newTagInput = string.Empty;

        [ObservableProperty]
        private bool _isDeleteModalOpen;
        [ObservableProperty]
        private string _deleteModalTitle = string.Empty;
        [ObservableProperty]
        private string _deleteModalMessage = string.Empty;

        // ─── HelixToolkit ─────────────────────────────────────────────────
        public IEffectsManager EffectsManager { get; } = new DefaultEffectsManager();

        // ─── Modo de visualização ─────────────────────────────────────────
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsPhotoMode))]
        [NotifyPropertyChangedFor(nameof(Is2DMode))]
        private bool _is3DMode = true;

        public bool IsPhotoMode => !Is3DMode && !Is2DMode;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsPhotoMode))]
        private bool _is2DMode = false;

        /// <summary>
        /// Indica se o usuário prefere o modo foto ao abrir novos arquivos.
        /// </summary>
        private bool _preferPhotoMode = false;

        // ─── Geometria carregada ──────────────────────────────────────────
        [ObservableProperty]
        private ObservableCollection<MeshGeometryModel3D> _sceneModels = new();

        // ─── Explorador de pastas ─────────────────────────────────────────
        private ObservableCollection<object> _allTreeItems = new();

        [ObservableProperty]
        private ObservableCollection<object> _treeItems = new();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasRootFolder))]
        private string? _rootFolderPath;

        public bool HasRootFolder => !string.IsNullOrEmpty(RootFolderPath);

        // ─── Busca ────────────────────────────────────────────────────────
        [ObservableProperty]
        private string _searchText = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsShowingFavorites))]
        private bool _showFavoritesOnly = false;

        public bool IsShowingFavorites => ShowFavoritesOnly;

        // ─── Arquivo selecionado ──────────────────────────────────────────
        [ObservableProperty]
        private FileItem? _selectedFile;

        [ObservableProperty]
        private string _statusMessage = "Abra uma pasta para começar.";

        [ObservableProperty]
        private bool _isLoading = false;

        [ObservableProperty]
        private bool _isUnsupportedFile = false;

        // ─── Imagem do Modo Foto ──────────────────────────────────────────
        [ObservableProperty]
        private System.Windows.Media.ImageSource? _photoImage;

        // ─── Imagem do Modo 2D (DXF renderizado) ──────────────────────────
        [ObservableProperty]
        private ImageSource? _dxfImage;

        // ─── Tags ─────────────────────────────────────────────────────────
        [ObservableProperty]
        private ObservableCollection<string> _availableTags = new(TagsService.PredefinedTags);

        [ObservableProperty]
        private ObservableCollection<string> _selectedFileTags = new();

        // ─── Referência ao Viewport (definida pelo code-behind) ───────────
        private Viewport3DX? _viewport;

        public void SetViewport(Viewport3DX viewport)
        {
            _viewport = viewport;
        }

        // ─── Câmera ───────────────────────────────────────────────────────
        [ObservableProperty]
        private PerspectiveCamera _camera = new PerspectiveCamera
        {
            Position = new System.Windows.Media.Media3D.Point3D(5, 5, 5),
            LookDirection = new System.Windows.Media.Media3D.Vector3D(-5, -5, -5),
            UpDirection = new System.Windows.Media.Media3D.Vector3D(0, 1, 0),
            FieldOfView = 60
        };

        // ─── Comandos ─────────────────────────────────────────────────────

        [RelayCommand]
        private void OpenFolder()
        {
            var dialog = new OpenFolderDialog
            {
                Title = "Selecione a pasta da biblioteca de componentes"
            };

            if (dialog.ShowDialog() == true)
            {
                LoadFolder(dialog.FolderName);
            }
        }

        // ─── Comandos de Contexto (Gerenciador de Arquivos) ────────────────
        [RelayCommand]
        private void BeginRename(object item)
        {
            _contextItem = item;
            _isCreatingFolder = false;
            if (item is FileItem file)
            {
                RenameModalTitle = $"Renomear: {file.Name}";
                RenameInputText = file.Name;
                IsRenameModalOpen = true;
            }
            else if (item is FolderItem folder)
            {
                RenameModalTitle = $"Renomear: {folder.Name}";
                RenameInputText = folder.Name;
                IsRenameModalOpen = true;
            }
        }

        [RelayCommand]
        private void BeginCreateFolder(object item)
        {
            _contextItem = item;
            _isCreatingFolder = true;
            RenameModalTitle = "Nova Pasta";
            RenameInputText = "Nova Pasta";
            IsRenameModalOpen = true;
        }

        [RelayCommand]
        private void ConfirmRenameOrCreate()
        {
            if (string.IsNullOrWhiteSpace(RenameInputText))
            {
                StatusMessage = "Nome não pode ser vazio.";
                return;
            }

            if (_isCreatingFolder && _contextItem is FolderItem parentFolder)
            {
                if (_fileSystem.CreateFolder(parentFolder.FullPath, RenameInputText, out string newPath, out string err))
                {
                    StatusMessage = $"Pasta '{RenameInputText}' criada com sucesso.";
                    // Reload the specific folder to show new child
                    parentFolder.LoadChildren(true);
                    ApplyMetadataToItems(parentFolder.Children);
                }
                else
                {
                    StatusMessage = $"Erro ao criar pasta: {err}";
                }
            }
            else if (!_isCreatingFolder)
            {
                string currentPath = _contextItem is FileItem f ? f.FullPath : ((FolderItem)_contextItem!).FullPath;
                if (_fileSystem.RenameFileOrFolder(currentPath, RenameInputText, out string newPath, out string err))
                {
                    StatusMessage = $"Renomeado para '{RenameInputText}'.";
                    _tagsService.RenameKey(currentPath, newPath);
                    _favoritesService.RenameKey(currentPath, newPath);
                    _thumbnailService.RenameCache(currentPath, newPath);
                    _modelLoader.RenameCache(currentPath, newPath);
                    _dwgConversion.RenameCache(currentPath, newPath);
                    
                    // Para simplificar, recarregamos a pasta pai da árvore
                    ReloadParentFolder(currentPath);
                }
                else
                {
                    StatusMessage = $"Erro ao renomear: {err}";
                }
            }

            IsRenameModalOpen = false;
        }

        [RelayCommand]
        private void CancelRename()
        {
            IsRenameModalOpen = false;
        }

        [RelayCommand]
        private void BeginDelete(object item)
        {
            _contextItem = item;
            string name = item is FileItem f ? f.Name : ((FolderItem)item).Name;
            DeleteModalTitle = "Confirmar Exclusão";
            DeleteModalMessage = $"Tem certeza que deseja excluir '{name}' permanentemente?";
            IsDeleteModalOpen = true;
        }

        [RelayCommand]
        private void CancelDelete()
        {
            IsDeleteModalOpen = false;
        }

        [RelayCommand]
        private void ConfirmDelete()
        {
            if (_contextItem == null) return;

            string path = _contextItem is FileItem f ? f.FullPath : ((FolderItem)_contextItem).FullPath;
            if (_fileSystem.DeleteItem(path, out string err))
            {
                StatusMessage = $"Item excluído com sucesso.";
                ReloadParentFolder(path);
                if (SelectedFile != null && SelectedFile.FullPath == path)
                {
                    SelectedFile = null;
                }
            }
            else
            {
                StatusMessage = $"Erro ao excluir: {err}";
            }
            IsDeleteModalOpen = false;
        }

        [RelayCommand]
        private void OpenTagsModal(FileItem item)
        {
            _contextFileItemForTags = item;
            // Atualiza tags disponíveis
            var usedTags = _tagsService.GetAllUsedTags();
            AvailableTags.Clear();
            foreach (var tag in TagsService.PredefinedTags) AvailableTags.Add(tag);
            foreach (var tag in usedTags)
                if (!AvailableTags.Contains(tag)) AvailableTags.Add(tag);

            UpdateSelectedFileTags(item);
            IsTagsModalOpen = true;
        }

        [RelayCommand]
        private void CloseTagsModal()
        {
            IsTagsModalOpen = false;
            // Garante que o arquivo atualmente selecionado reflete as mudanças
            if (SelectedFile != null && _contextFileItemForTags != null && SelectedFile.FullPath == _contextFileItemForTags.FullPath)
            {
                UpdateSelectedFileTags();
            }
        }

        [RelayCommand]
        private void AddNewTag()
        {
            if (string.IsNullOrWhiteSpace(NewTagInput) || _contextFileItemForTags == null) return;
            _tagsService.AddTag(_contextFileItemForTags.FullPath, NewTagInput.Trim());
            NewTagInput = string.Empty;
            UpdateSelectedFileTags(_contextFileItemForTags);
            
            // Atualiza available tags
            if (!AvailableTags.Contains(NewTagInput.Trim()))
                AvailableTags.Add(NewTagInput.Trim());
        }

        // Add a helper for the modal to use
        [RelayCommand]
        private void ToggleTagForContextFile(string tag)
        {
            if (_contextFileItemForTags == null) return;
            if (_tagsService.HasTag(_contextFileItemForTags.FullPath, tag))
                _tagsService.RemoveTag(_contextFileItemForTags.FullPath, tag);
            else
                _tagsService.AddTag(_contextFileItemForTags.FullPath, tag);
            
            UpdateSelectedFileTags(_contextFileItemForTags);
        }

        private void ReloadParentFolder(string childPath)
        {
            var parentPath = Path.GetDirectoryName(childPath);
            if (string.IsNullOrEmpty(parentPath)) return;

            if (RootFolderPath != null && parentPath.Equals(RootFolderPath, StringComparison.OrdinalIgnoreCase))
            {
                LoadFolder(RootFolderPath);
                return;
            }

            var parentFolder = FindFolderItem(TreeItems, parentPath);
            if (parentFolder != null)
            {
                parentFolder.LoadChildren(true);
                ApplyMetadataToItems(parentFolder.Children);
            }
            else
            {
                // Fallback recarrega tudo
                if (RootFolderPath != null) LoadFolder(RootFolderPath);
            }
        }

        private FolderItem? FindFolderItem(System.Collections.IEnumerable items, string targetPath)
        {
            foreach (var item in items)
            {
                if (item is FolderItem folder)
                {
                    if (folder.FullPath.Equals(targetPath, StringComparison.OrdinalIgnoreCase))
                        return folder;
                    
                    var found = FindFolderItem(folder.Children, targetPath);
                    if (found != null) return found;
                }
            }
            return null;
        }

        public void ProcessDragDropMove(string sourcePath, string targetDirectoryPath)
        {
            if (_fileSystem.MoveItem(sourcePath, targetDirectoryPath, out string newPath, out string err))
            {
                StatusMessage = "Item movido com sucesso.";
                _tagsService.RenameKey(sourcePath, newPath);
                _favoritesService.RenameKey(sourcePath, newPath);
                _thumbnailService.RenameCache(sourcePath, newPath);
                _modelLoader.RenameCache(sourcePath, newPath);
                _dwgConversion.RenameCache(sourcePath, newPath);

                // Recarrega a pasta antiga
                ReloadParentFolder(sourcePath);
                // Recarrega a pasta nova
                var targetFolder = FindFolderItem(TreeItems, targetDirectoryPath);
                if (targetFolder != null)
                {
                    targetFolder.LoadChildren(true);
                    ApplyMetadataToItems(targetFolder.Children);
                }
            }
            else
            {
                StatusMessage = $"Falha ao mover: {err}";
            }
        }

        [RelayCommand]
        private async Task ToggleMode()
        {
            if (Is2DMode)
            {
                // Do 2D, volta pra foto
                Is2DMode = false;
                Is3DMode = false;
                _preferPhotoMode = true;
                if (SelectedFile != null) LoadPhotoForCurrentFile();
            }
            else if (Is3DMode)
            {
                // Do 3D, vai pra foto
                Is3DMode = false;
                _preferPhotoMode = true;
                if (SelectedFile != null) LoadPhotoForCurrentFile();
            }
            else
            {
                // Do foto, volta pro 3D
                Is3DMode = true;
                _preferPhotoMode = false;

                // Carregar malhas 3D sob demanda caso tenham sido puladas no modo foto
                if (SelectedFile != null && SceneModels.Count == 0 && SelectedFile.IsViewable)
                {
                    await Load3DMeshesAsync(SelectedFile);
                }
            }
        }

        [RelayCommand]
        private async Task OpenFile(object? selectedItem)
        {
            // Se for uma pasta, expandir e sair
            if (selectedItem is FolderItem folder)
            {
                folder.LoadChildren();
                // Aplicar favoritos e tags aos novos filhos carregados
                ApplyMetadataToItems(folder.Children);
                return;
            }

            if (selectedItem is not FileItem item) return;
            SelectedFile = item;
            PhotoImage = null;
            DxfImage = null;

            // Atualizar tags do arquivo selecionado
            UpdateSelectedFileTags();

            // Se for imagem, mostrar diretamente no modo foto
            if (item.IsImage)
            {
                IsUnsupportedFile = false;
                Is2DMode = false;
                LoadImageFile(item);
                return;
            }

            // Se for arquivo CAD 2D (DWG/DXF)
            if (item.Is2DFile)
            {
                IsUnsupportedFile = false;
                await LoadDwgDxfAsync(item);
                return;
            }

            if (!item.IsViewable)
            {
                Is3DMode = false;
                Is2DMode = false;
                IsUnsupportedFile = true;
                // Se tem thumbnail no cache, mostra mesmo assim
                var cachedPath = _thumbnailService.GetCachedThumbnailPath(item.FullPath);
                if (cachedPath != null)
                {
                    item.ThumbnailPath = cachedPath;
                    LoadPhotoForCurrentFile();
                    StatusMessage = $"'{item.Name}' — visualizando thumbnail em cache.";
                }
                else
                {
                    StatusMessage = $"'{item.Extension}' não pode ser visualizado diretamente. Converta para .glb primeiro.";
                }
                return;
            }

            // Se preferir modo foto, não perca tempo carregando 3D! Pule direto.
            if (_preferPhotoMode)
            {
                IsUnsupportedFile = false;
                Is3DMode = false;
                Is2DMode = false;
                StatusMessage = $"'{item.Name}' — modo foto.";
                LoadPhotoForCurrentFile();
                return;
            }

            // Se prefere modo 3D, carregamos as malhas 3D agora
            await Load3DMeshesAsync(item);
        }

        private async Task Load3DMeshesAsync(FileItem item)
        {
            IsUnsupportedFile = false;
            IsLoading = true;
            StatusMessage = $"Carregando {item.Name}...";
            SceneModels.Clear();

            try
            {
                var rawMeshes = await Task.Run(() => _modelLoader.Load(item.FullPath));

                if (rawMeshes == null || rawMeshes.Count == 0)
                {
                    if (item.Extension.Equals(".rfa", StringComparison.OrdinalIgnoreCase) || item.Extension.Equals(".rvt", StringComparison.OrdinalIgnoreCase))
                    {
                        StatusMessage = $"O modelo {item.Name} ainda não foi exportado pelo Add-in do Revit.";
                    }
                    else
                    {
                        StatusMessage = $"Não foi possível carregar '{item.Name}'.";
                    }
                    
                    Is3DMode = false;
                    IsUnsupportedFile = true;
                    return;
                }

                foreach (var raw in rawMeshes)
                {
                    var geo = BuildGeometry(raw);
                    var mat = new PhongMaterial
                    {
                        DiffuseColor = new HelixToolkit.Maths.Color4(raw.R, raw.G, raw.B, raw.A)
                    };

                    SceneModels.Add(new MeshGeometryModel3D
                    {
                        Geometry = geo,
                        Material = mat
                    });
                }

                // Geração automática de thumbnail (aguarda a renderização completar) se não existir cache
                if (!_thumbnailService.HasCachedThumbnail(item.FullPath))
                {
                    _ = GenerateThumbnailAsync(item);
                }

                Is3DMode = true;
                StatusMessage = $"{item.Name} — {rawMeshes.Count} mesh(es) carregado(s).";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Erro: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }

        // ─── Busca ────────────────────────────────────────────────────────

        partial void OnSearchTextChanged(string value)
        {
            ApplyFilter();
        }

        [RelayCommand]
        private void ClearSearch()
        {
            SearchText = string.Empty;
        }

        [RelayCommand]
        private void ToggleFavorites()
        {
            ShowFavoritesOnly = !ShowFavoritesOnly;
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            if (string.IsNullOrWhiteSpace(SearchText) && !ShowFavoritesOnly)
            {
                TreeItems = _allTreeItems;
                return;
            }

            var filtered = new ObservableCollection<object>();
            FilterItems(_allTreeItems, filtered, SearchText.Trim(), ShowFavoritesOnly);
            TreeItems = filtered;
        }

        private void FilterItems(ObservableCollection<object> source, ObservableCollection<object> target, string query, bool favOnly)
        {
            foreach (var item in source)
            {
                if (item is FileItem fileItem)
                {
                    bool matchesQuery = string.IsNullOrEmpty(query) || 
                                        fileItem.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                        fileItem.Tags.Any(t => t.Contains(query, StringComparison.OrdinalIgnoreCase));
                                        
                    bool matchesFav = !favOnly || fileItem.IsFavorite;
                    if (matchesQuery && matchesFav)
                        target.Add(fileItem);
                }
                else if (item is FolderItem folder)
                {
                    bool hasFilter = !string.IsNullOrWhiteSpace(query) || favOnly;

                    // Se estamos buscando ou filtrando favoritos, força o carregamento da pasta para encontrar os filhos
                    if (!folder.IsLoaded && hasFilter)
                    {
                        folder.LoadChildren();
                        ApplyMetadataToItems(folder.Children);
                    }

                    // Verificar os filhos recursivamente
                    if (folder.IsLoaded)
                    {
                        var childResults = new ObservableCollection<object>();
                        FilterItems(folder.Children, childResults, query, favOnly);
                        if (childResults.Count > 0)
                        {
                            // Adicionar os resultados diretamente (flat search results)
                            foreach (var child in childResults)
                                target.Add(child);
                        }
                    }
                    else if (!hasFilter)
                    {
                        target.Add(folder);
                    }
                }
            }
        }

        // ─── Favoritos ────────────────────────────────────────────────────

        [RelayCommand]
        private void ToggleFavorite(FileItem? item)
        {
            if (item == null) return;
            _favoritesService.ToggleFavorite(item.FullPath);
            item.IsFavorite = _favoritesService.IsFavorite(item.FullPath);
        }

        // ─── Tags ─────────────────────────────────────────────────────────

        [RelayCommand]
        private void UpdateSelectedFileTags(FileItem? specificItem = null)
        {
            var itemToUpdate = specificItem ?? SelectedFile;
            SelectedFileTags.Clear();
            if (itemToUpdate == null) return;

            var tags = _tagsService.GetTags(itemToUpdate.FullPath);
            foreach (var tag in tags)
            {
                SelectedFileTags.Add(tag);
            }
        }

        [RelayCommand]
        private void AddTag(string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag) || SelectedFile == null) return;
            _tagsService.AddTag(SelectedFile.FullPath, tag);
            UpdateSelectedFileTags();
        }

        [RelayCommand]
        private void RemoveTag(string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag) || SelectedFile == null) return;
            _tagsService.RemoveTag(SelectedFile.FullPath, tag);
            SelectedFile.Tags = _tagsService.GetTags(SelectedFile.FullPath);
            UpdateSelectedFileTags();
        }

        private void UpdateSelectedFileTags()
        {
            if (SelectedFile == null)
            {
                SelectedFileTags = new ObservableCollection<string>();
                return;
            }
            SelectedFileTags = new ObservableCollection<string>(_tagsService.GetTags(SelectedFile.FullPath));
        }

        // ─── Pipeline DWG/DXF ─────────────────────────────────────────────

        private async Task LoadDwgDxfAsync(FileItem item)
        {
            IsLoading = true;
            Is3DMode = false;
            Is2DMode = false;
            StatusMessage = $"Carregando {item.Name}...";

            try
            {
                string? dxfPath = null;

                if (item.Extension.Equals(".dwg", StringComparison.OrdinalIgnoreCase))
                {
                    // Verificar se o ODA File Converter está instalado
                    if (!_dwgConversion.IsConverterInstalled())
                    {
                        IsLoading = false;
                        IsUnsupportedFile = true;
                        StatusMessage = "ODA File Converter não encontrado. Instale gratuitamente em: opendesign.com/guestfiles/oda_file_converter";
                        return;
                    }

                    StatusMessage = $"Convertendo {item.Name} para DXF...";
                    dxfPath = await _dwgConversion.ConvertAsync(item.FullPath);

                    if (dxfPath == null)
                    {
                        IsLoading = false;
                        IsUnsupportedFile = true;
                        StatusMessage = $"Falha ao converter '{item.Name}'. Verifique se o ODA File Converter está funcionando.";
                        return;
                    }
                }
                else
                {
                    // Já é DXF, usar diretamente
                    dxfPath = item.FullPath;
                }

                StatusMessage = $"Renderizando {item.Name}...";
                var rendered = await Task.Run(() => _dxfRenderer.RenderDxf(dxfPath));

                if (rendered != null)
                {
                    DxfImage = rendered;
                    Is2DMode = true;
                    StatusMessage = $"{item.Name} — desenho 2D carregado.";
                }
                else
                {
                    IsUnsupportedFile = true;
                    StatusMessage = $"'{item.Name}' não contém entidades de desenho reconhecíveis.";
                }
            }
            catch (Exception ex)
            {
                IsUnsupportedFile = true;
                StatusMessage = $"Erro ao processar '{item.Name}': {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }

        // ─── Troca automática para modo foto ─────────────────────────────

        private async Task SwitchToPhotoAfterRenderAsync(FileItem item)
        {
            // Aguardar a renderização 3D completar e o thumbnail ser gerado
            await Task.Delay(1200);

            // Tentar gerar thumbnail se não existir
            if (_viewport != null && !_thumbnailService.HasCachedThumbnail(item.FullPath))
            {
                try
                {
                    var renderBitmap = _viewport.RenderBitmap();
                    if (renderBitmap != null)
                    {
                        _thumbnailService.SaveThumbnail(renderBitmap, item.FullPath);
                        var cachedPath = _thumbnailService.GetCachedThumbnailPath(item.FullPath);
                        if (cachedPath != null)
                            item.ThumbnailPath = cachedPath;
                    }
                }
                catch { }
            }

            // Trocar para modo foto
            Is3DMode = false;
            Is2DMode = false;
            LoadPhotoForCurrentFile();
        }

        // ─── Geração automática de Thumbnail ──────────────────────────────

        private async Task GenerateThumbnailAsync(FileItem item)
        {
            if (_viewport == null) return;

            // Aguardar um pouco para o viewport renderizar o frame
            await Task.Delay(800);

            try
            {
                // Capturar bitmap do viewport
                var renderBitmap = _viewport.RenderBitmap();
                if (renderBitmap != null)
                {
                    _thumbnailService.SaveThumbnail(renderBitmap, item.FullPath);
                    var cachedPath = _thumbnailService.GetCachedThumbnailPath(item.FullPath);
                    if (cachedPath != null)
                    {
                        item.ThumbnailPath = cachedPath;
                        StatusMessage = $"{item.Name} — thumbnail gerado automaticamente.";
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ThumbnailService] Erro ao gerar thumbnail: {ex.Message}");
            }
        }

        // ─── Carregamento de imagens ──────────────────────────────────────

        private void LoadImageFile(FileItem item)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(item.FullPath);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();

                PhotoImage = bitmap;
                Is3DMode = false;
                StatusMessage = $"{item.Name} — imagem carregada.";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Erro ao carregar imagem: {ex.Message}";
            }
        }

        private void LoadPhotoForCurrentFile()
        {
            if (SelectedFile == null) return;

            // 1) Tentar obter thumbnail nativa do Windows Shell (IShellItemImageFactory)
            var shellThumb = ViewLIB.Services.WindowsThumbnailProvider.GetThumbnail(SelectedFile.FullPath, 256, 256);
            if (shellThumb != null)
            {
                PhotoImage = shellThumb;
                return;
            }

            // 2) Fallback: Tentar carregar do cache gerado pelo viewport 3D
            var cachedPath = _thumbnailService.GetCachedThumbnailPath(SelectedFile.FullPath);
            if (cachedPath != null)
            {
                try
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.UriSource = new Uri(cachedPath);
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.EndInit();
                    bitmap.Freeze();

                    PhotoImage = bitmap;
                }
                catch
                {
                    PhotoImage = null;
                }
            }
            else
            {
                PhotoImage = null;
            }
        }

        // ─── Geometria ────────────────────────────────────────────────────

        private static MeshGeometry3D BuildGeometry(ViewLIB.Services.RawMeshData raw)
        {
            // Posições
            var positions = new Vector3Collection();
            for (int i = 0; i < raw.Positions.Length; i += 3)
                positions.Add(new System.Numerics.Vector3(raw.Positions[i], raw.Positions[i + 1], raw.Positions[i + 2]));

            // Índices
            var indices = new IntCollection(raw.Indices);

            // Normais
            Vector3Collection normals;
            if (raw.Normals != null)
            {
                normals = new Vector3Collection();
                for (int i = 0; i < raw.Normals.Length; i += 3)
                    normals.Add(new System.Numerics.Vector3(raw.Normals[i], raw.Normals[i + 1], raw.Normals[i + 2]));
            }
            else
            {
                // Calcular normais simples por face
                var n = new System.Numerics.Vector3[positions.Count];
                for (int i = 0; i < indices.Count; i += 3)
                {
                    int i0 = indices[i], i1 = indices[i + 1], i2 = indices[i + 2];
                    var v0 = positions[i0];
                    var cross = System.Numerics.Vector3.Cross(positions[i1] - v0, positions[i2] - v0);
                    cross = System.Numerics.Vector3.Normalize(cross);
                    n[i0] += cross; n[i1] += cross; n[i2] += cross;
                }
                normals = new Vector3Collection();
                foreach (var v in n) { normals.Add(System.Numerics.Vector3.Normalize(v)); }
            }

            return new MeshGeometry3D { Positions = positions, Indices = indices, Normals = normals };
        }

        // ─── Expansão de pasta no TreeView ────────────────────────────────

        [RelayCommand]
        private void ExpandFolder(FolderItem? folder)
        {
            if (folder == null) return;
            folder.LoadChildren();
            ApplyMetadataToItems(folder.Children);
        }

        // ─── Lógica interna ───────────────────────────────────────────────

        private void LoadFolder(string path)
        {
            RootFolderPath = path;
            StatusMessage = $"Escaneando {Path.GetFileName(path)}...";
            _allTreeItems = _folderScan.ScanRoot(path);

            // Atribuir thumbnails, favoritos e tags aos FileItems carregados
            ApplyMetadataToItems(_allTreeItems);

            TreeItems = _allTreeItems;

            var count = TreeItems.Count;
            StatusMessage = count == 0
                ? "Pasta vazia ou sem arquivos suportados."
                : $"{count} item(ns) encontrado(s) em '{Path.GetFileName(path)}'.";

            SceneModels.Clear();
            SelectedFile = null;
            PhotoImage = null;
            SearchText = string.Empty;
            ShowFavoritesOnly = false;
        }

        private void ApplyMetadataToItems(ObservableCollection<object> items)
        {
            foreach (var item in items)
            {
                if (item is FileItem fileItem)
                {
                    var cached = _thumbnailService.GetCachedThumbnailPath(fileItem.FullPath);
                    if (cached != null)
                        fileItem.ThumbnailPath = cached;

                    fileItem.IsFavorite = _favoritesService.IsFavorite(fileItem.FullPath);
                    fileItem.Tags = _tagsService.GetTags(fileItem.FullPath);
                }
                else if (item is FolderItem folder && folder.IsLoaded)
                {
                    ApplyMetadataToItems(folder.Children);
                }
            }
        }
    }
}
