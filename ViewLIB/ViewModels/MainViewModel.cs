using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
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
    public partial class MainViewModel : ObservableObject, IDisposable
    {
        private bool _disposed;
        // ─── Serviços ────────────────────────────────────────────────────────
        private readonly FolderScanService _folderScan = new();
        private readonly RvtOfflineConverterService _rvtOfflineConverter = new();
        private readonly ModelLoaderService _modelLoader;
        private readonly ThumbnailService _thumbnailService = new();
        private readonly RevitMetadataService _revitMetadataService = new();
        private readonly FavoritesService _favoritesService = new();
        private readonly TagsService _tagsService = new();
        private readonly FileSystemService _fileSystem = new();
        private readonly RevitConversionService _conversionService = new();
        private CancellationTokenSource? _hydrationCts;
        private CancellationTokenSource? _rvtConversionCts;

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
        [NotifyPropertyChangedFor(nameof(ShowUnsupportedOverlay))]
        private bool _is3DMode = true;

        public bool IsPhotoMode => !Is3DMode;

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
        private bool _isTagFilterMenuOpen = false;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsShowingFavorites))]
        private bool _showFavoritesOnly = false;

        public bool IsShowingFavorites => ShowFavoritesOnly;

        // ─── Arquivo selecionado ──────────────────────────────────────────
        [ObservableProperty]
        private FileItem? _selectedFile;

        partial void OnSelectedFileChanged(FileItem? value)
        {
            CanRenderSelectedNow = value != null && value.CanRenderNow && _conversionService.IsRevitAvailable && !IsConvertingOnDemand;
        }

        [ObservableProperty]
        private string _statusMessage = "Abra uma pasta para começar.";

        [ObservableProperty]
        private bool _isLoading = false;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowUnsupportedOverlay))]
        private bool _isUnsupportedFile = false;

        public bool ShowUnsupportedOverlay => IsUnsupportedFile && Is3DMode;

        /// <summary>
        /// Indica se há uma conversão sob demanda em andamento.
        /// </summary>
        [ObservableProperty]
        private bool _isConvertingOnDemand = false;

        /// <summary>
        /// Nome do arquivo sendo convertido no momento.
        /// </summary>
        [ObservableProperty]
        private string? _convertingFileName;

        /// <summary>
        /// Indica se o botão 'Renderizar Agora' deve ser exibido para o arquivo selecionado.
        /// </summary>
        [ObservableProperty]
        private bool _canRenderSelectedNow = false;

        /// <summary>
        /// Indica se o Revit está disponível na máquina.
        /// </summary>
        public bool IsRevitAvailable => _conversionService.IsRevitAvailable;

        // ─── Imagem do Modo Foto ──────────────────────────────────────────
        [ObservableProperty]
        private System.Windows.Media.ImageSource? _photoImage;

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

        [RelayCommand]
        private void ResetCamera()
        {
            // Restaura exatamente os valores iniciais da câmera
            Camera.Position = new System.Windows.Media.Media3D.Point3D(5, 5, 5);
            Camera.LookDirection = new System.Windows.Media.Media3D.Vector3D(-5, -5, -5);
            Camera.UpDirection = new System.Windows.Media.Media3D.Vector3D(0, 1, 0);
            Camera.FieldOfView = 60;
        }

        // ─── Temas ────────────────────────────────────────────────────────
        public string[] AvailableThemes => ThemeManager.AvailableThemes;

        private string _selectedTheme = ThemeManager.ThemeSystem;
        public string SelectedTheme
        {
            get => _selectedTheme;
            set
            {
                if (SetProperty(ref _selectedTheme, value))
                {
                    ThemeManager.ApplyTheme(value);
                }
            }
        }

        [RelayCommand]
        private void ChangeTheme(string themeName)
        {
            SelectedTheme = themeName;
        }

        public MainViewModel()
        {
            _modelLoader = new ModelLoaderService(_rvtOfflineConverter);
            ThemeManager.Initialize();
            ThemeManager.ApplyTheme(SelectedTheme);

            // Subscrever eventos do serviço de conversão
            _conversionService.ConversionCompleted += OnConversionCompleted;
            _conversionService.IsConvertingChanged += OnIsConvertingChanged;

            // Tenta carregar a última pasta aberta do cache
            string lastFolder = AppSettings.GetLastOpenedFolder();
            if (!string.IsNullOrEmpty(lastFolder) && System.IO.Directory.Exists(lastFolder))
            {
                LoadFolder(lastFolder);
            }
        }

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
        private void BeginCreateRootFolder()
        {
            if (string.IsNullOrEmpty(RootFolderPath)) return;
            _contextItem = null;
            _isCreatingFolder = true;
            RenameModalTitle = "Nova Pasta na Raiz";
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

            if (_isCreatingFolder)
            {
                string? targetPath = _contextItem is FolderItem parentFolder ? parentFolder.FullPath : RootFolderPath;
                if (string.IsNullOrEmpty(targetPath))
                {
                    StatusMessage = "Erro ao criar pasta: caminho de destino inválido.";
                    return;
                }

                if (_fileSystem.CreateFolder(targetPath, RenameInputText, out string newPath, out string err))
                {
                    StatusMessage = $"Pasta '{RenameInputText}' criada com sucesso.";
                    if (_contextItem is FolderItem pf)
                    {
                        pf.LoadChildren(true);
                        ApplyMetadataToItems(pf.Children);
                    }
                    else
                    {
                        LoadFolder(RootFolderPath!);
                    }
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
                    UpdateCachesAfterRename(currentPath, newPath);
                    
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
        private void BeginMove(object item)
        {
            var dialog = new OpenFolderDialog
            {
                Title = "Selecione a pasta de destino"
            };

            if (dialog.ShowDialog() == true)
            {
                string sourcePath = item is FileItem f ? f.FullPath : ((FolderItem)item).FullPath;
                ProcessDragDropMove(sourcePath, dialog.FolderName);
            }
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
            var newTag = NewTagInput.Trim();
            _tagsService.AddTag(_contextFileItemForTags.FullPath, newTag);
            _contextFileItemForTags.Tags = _tagsService.GetTags(_contextFileItemForTags.FullPath);
            NewTagInput = string.Empty;
            UpdateSelectedFileTags(_contextFileItemForTags);
            
            // Atualiza available tags
            if (!AvailableTags.Contains(newTag))
                AvailableTags.Add(newTag);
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

            _contextFileItemForTags.Tags = _tagsService.GetTags(_contextFileItemForTags.FullPath);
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
                UpdateCachesAfterRename(sourcePath, newPath);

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

        private void UpdateCachesAfterRename(string oldPath, string newPath)
        {
            RenameItemCaches(oldPath, newPath);

            if (Directory.Exists(newPath))
            {
                try
                {
                    var allFiles = Directory.GetFiles(newPath, "*.*", SearchOption.AllDirectories);
                    foreach (var newFilePath in allFiles)
                    {
                        var relativePath = newFilePath.Substring(newPath.Length);
                        var oldFilePath = oldPath + relativePath;
                        RenameItemCaches(oldFilePath, newFilePath);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro ao atualizar caches recursivos: {ex.Message}");
                }
            }
        }

        private void RenameItemCaches(string oldPath, string newPath)
        {
            _tagsService.RenameKey(oldPath, newPath);
            _favoritesService.RenameKey(oldPath, newPath);
            _thumbnailService.RenameCache(oldPath, newPath);
            _revitMetadataService.RenameCache(oldPath, newPath);
            _modelLoader.RenameCache(oldPath, newPath);
        }

        [RelayCommand]
        private async Task ToggleMode()
        {
            if (Is3DMode)
            {
                // Do 3D, vai pra foto
                Is3DMode = false;
                _preferPhotoMode = true;
                if (SelectedFile != null) LoadPhotoForCurrentFile();
            }
            else
            {
                // Do foto, volta pro 3D
                _preferPhotoMode = false;

                if (SelectedFile != null && SelectedFile.IsRfa && !_modelLoader.HasCachedModel(SelectedFile.FullPath))
                {
                    if (_modelLoader.IsOfflineRfaConverterAvailable)
                    {
                        await LoadRvtOfflineAsync(SelectedFile);
                        return;
                    }

                    Is3DMode = true;
                    IsUnsupportedFile = true;
                    CanRenderSelectedNow = SelectedFile.CanRenderNow && _conversionService.IsRevitAvailable;
                    StatusMessage = $"'{SelectedFile.Name}' — motor 3D offline (viewlib_rvt.dll) não encontrado para famílias (.rfa).";
                    return;
                }

                if (SelectedFile != null && SelectedFile.IsRvt && !_modelLoader.HasCachedModel(SelectedFile.FullPath) && _modelLoader.IsOfflineRvtConverterAvailable)
                {
                    await LoadRvtOfflineAsync(SelectedFile);
                    return;
                }

                Is3DMode = true;

                // Carregar malhas 3D sob demanda caso tenham sido puladas no modo foto
                if (SelectedFile != null && SceneModels.Count == 0 && SelectedFile.IsViewable)
                {
                    await Load3DMeshesAsync(SelectedFile);
                }
            }
        }

        [RelayCommand]
        private void RenderNow()
        {
            if (SelectedFile == null || !SelectedFile.CanRenderNow || IsConvertingOnDemand)
                return;

            if (!_conversionService.IsRevitAvailable)
            {
                StatusMessage = "Revit não encontrado. Instale o Revit para usar a conversão sob demanda.";
                return;
            }

            SelectedFile.ConversionStatus = Models.ConversionStatus.Converting;
            SelectedFile.ConversionErrorMessage = null;
            CanRenderSelectedNow = false;
            ConvertingFileName = SelectedFile.Name;
            StatusMessage = $"Iniciando conversão de {SelectedFile.Name}... O Revit será aberto automaticamente.";

            _conversionService.EnqueueConversion(SelectedFile.FullPath);
        }

        [RelayCommand]
        private void CancelConversion()
        {
            _rvtConversionCts?.Cancel();
            _conversionService.CancelCurrent();
            IsConvertingOnDemand = false;
            ConvertingFileName = null;
            StatusMessage = "Conversão cancelada.";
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

            // Cancelar conversão offline em andamento se o usuário trocar de arquivo (RNF04)
            // O Dispose do CTS é feito no finally de LoadRvtOfflineAsync para evitar ObjectDisposedException
            _rvtConversionCts?.Cancel();
            _rvtConversionCts = null;

            SelectedFile = item;
            PhotoImage = null;

            // Atualizar tags do arquivo selecionado
            UpdateSelectedFileTags();

            // Se for imagem, mostrar diretamente no modo foto
            if (item.IsImage)
            {
                IsUnsupportedFile = false;
                LoadImageFile(item);
                return;
            }

            if (!item.IsViewable)
            {
                Is3DMode = false;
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
                    StatusMessage = $"'{item.Extension}' não é suportado pelo visualizador.";
                }
                return;
            }

            // Garantir extração nativa de thumbnail e metadados para arquivos Revit (RF01, RF02)
            if (item.IsConvertible)
            {
                await EnsureRevitMetadataLoadedAsync(item);
                if (!ReferenceEquals(SelectedFile, item))
                    return;
            }

            // Se preferir modo foto, não perca tempo carregando 3D! Pule direto.
            if (_preferPhotoMode)
            {
                IsUnsupportedFile = false;
                Is3DMode = false;
                StatusMessage = string.IsNullOrEmpty(item.MetadataSummary)
                    ? $"'{item.Name}' — modo foto."
                    : $"{item.Name} ({item.MetadataSummary}) — modo foto.";
                LoadPhotoForCurrentFile();
                return;
            }

            // RF04: Para .rfa sem malha em cache, converter via motor nativo B-Rep (viewlib_rvt.dll) quando disponível
            if (item.IsRfa && !_modelLoader.HasCachedModel(item.FullPath))
            {
                if (_modelLoader.IsOfflineRfaConverterAvailable)
                {
                    await LoadRvtOfflineAsync(item);
                    return;
                }

                IsUnsupportedFile = false;
                Is3DMode = false;
                LoadPhotoForCurrentFile();

                string metaSuffix = string.IsNullOrEmpty(item.MetadataSummary) ? string.Empty : $" ({item.MetadataSummary})";
                StatusMessage = PhotoImage != null
                    ? $"{item.Name}{metaSuffix} — miniatura nativa. Motor 3D offline (viewlib_rvt.dll) não encontrado."
                    : $"{item.Name}{metaSuffix} — sem prévia embutida. Motor 3D offline (viewlib_rvt.dll) não encontrado.";
                return;
            }

            // RF03: Para .rvt sem malha em cache, tentar conversão offline via rvt-gltf.exe
            if (item.IsRvt && !_modelLoader.HasCachedModel(item.FullPath))
            {
                if (_modelLoader.IsOfflineRvtConverterAvailable)
                {
                    await LoadRvtOfflineAsync(item);
                    return;
                }

                // Fallback sem motor offline (viewlib_rvt.dll / rvt-gltf.exe): mostra miniatura nativa + metadados sem travar
                if (!string.IsNullOrEmpty(item.ThumbnailPath) && File.Exists(item.ThumbnailPath))
                {
                    IsUnsupportedFile = false;
                    Is3DMode = false;
                    LoadPhotoForCurrentFile();
                    StatusMessage = $"{item.Name} — miniatura nativa exibida. Motor 3D offline (viewlib_rvt.dll) não encontrado.";
                    return;
                }
            }

            // Se prefere modo 3D, carregamos as malhas 3D agora
            await Load3DMeshesAsync(item);
        }

        private async Task LoadRvtOfflineAsync(FileItem item)
        {
            var cts = new CancellationTokenSource();
            _rvtConversionCts = cts;

            IsUnsupportedFile = false;
            IsConvertingOnDemand = true;
            ConvertingFileName = item.Name;
            item.ConversionStatus = Models.ConversionStatus.Converting;
            StatusMessage = $"Convertendo {item.Name} para 3D offline...";

            try
            {
                var (meshes, errorMessage, wasCanceled) = await _modelLoader.LoadRvtOfflineAsync(item.FullPath, cts.Token);
                if (wasCanceled || cts.IsCancellationRequested)
                    return;

                if (meshes == null || meshes.Count == 0)
                {
                    item.ConversionStatus = Models.ConversionStatus.Error;
                    item.ConversionErrorMessage = errorMessage;

                    if (!string.IsNullOrEmpty(item.ThumbnailPath) && File.Exists(item.ThumbnailPath))
                    {
                        Is3DMode = false;
                        LoadPhotoForCurrentFile();
                        StatusMessage = $"Falha na conversão 3D ({errorMessage}) — exibindo miniatura nativa.";
                    }
                    else
                    {
                        IsUnsupportedFile = true;
                        StatusMessage = errorMessage ?? $"Não foi possível converter '{item.Name}'.";
                    }
                    return;
                }

                ClearSceneModels();
                PopulateSceneModels(meshes);
                item.ConversionStatus = Models.ConversionStatus.Converted;
                item.ConversionErrorMessage = null;
                Is3DMode = true;
                StatusMessage = $"{item.Name} — {meshes.Count} mesh(es) carregado(s) via {_modelLoader.OfflineConverterEngineName}.";
            }
            finally
            {
                if (ReferenceEquals(_rvtConversionCts, cts))
                {
                    _rvtConversionCts = null;
                    IsConvertingOnDemand = false;
                    ConvertingFileName = null;
                }
                cts.Dispose();
            }
        }

        private void ClearSceneModels()
        {
            if (SceneModels.Count == 0) return;

            foreach (var model in SceneModels)
            {
                model.Geometry = null;
                model.Material = null;
            }
            SceneModels.Clear();
        }

        private void PopulateSceneModels(IReadOnlyList<RawMeshData> rawMeshes)
        {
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
        }

        private async Task Load3DMeshesAsync(FileItem item)
        {
            IsUnsupportedFile = false;
            IsLoading = true;
            StatusMessage = $"Carregando {item.Name}...";

            ClearSceneModels();

            try
            {
                var rawMeshes = await Task.Run(() => _modelLoader.Load(item.FullPath));

                if (rawMeshes == null || rawMeshes.Count == 0)
                {
                    if (item.Extension.Equals(".rfa", StringComparison.OrdinalIgnoreCase) || item.Extension.Equals(".rvt", StringComparison.OrdinalIgnoreCase))
                    {
                        if (item.ConversionStatus == Models.ConversionStatus.Converted)
                        {
                            item.ConversionStatus = Models.ConversionStatus.Error;
                            item.ConversionErrorMessage = "Cache corrompido ou falha no carregamento. Tente converter novamente.";
                        }
                        StatusMessage = $"O modelo {item.Name} ainda não foi convertido ou teve falha.";
                        CanRenderSelectedNow = item.CanRenderNow && _conversionService.IsRevitAvailable;
                        // Mantém Is3DMode = true para arquivos RFA pendentes
                    }
                    else
                    {
                        StatusMessage = $"Não foi possível carregar '{item.Name}'.";
                        Is3DMode = false;
                    }
                    
                    IsUnsupportedFile = true;
                    return;
                }

                PopulateSceneModels(rawMeshes);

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
        private void ToggleTagFilterMenu()
        {
            IsTagFilterMenuOpen = !IsTagFilterMenuOpen;
        }

        [RelayCommand]
        private void SetSearchText(string tag)
        {
            SearchText = tag;
            IsTagFilterMenuOpen = false;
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
            SelectedFile.Tags = _tagsService.GetTags(SelectedFile.FullPath);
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

            // 1) Prioriza a miniatura já associada ao FileItem (ex: extraída nativamente de RevitPreview4.0)
            if (!string.IsNullOrEmpty(SelectedFile.ThumbnailPath) && File.Exists(SelectedFile.ThumbnailPath))
            {
                if (TryLoadBitmapFromFile(SelectedFile.ThumbnailPath, out var nativeBitmap))
                {
                    PhotoImage = nativeBitmap;
                    return;
                }
            }

            // 2) Tentar obter thumbnail nativa do Windows Shell (IShellItemImageFactory)
            var shellThumb = ViewLIB.Services.WindowsThumbnailProvider.GetThumbnail(SelectedFile.FullPath, 256, 256);
            if (shellThumb != null)
            {
                PhotoImage = shellThumb;
                return;
            }

            // 3) Fallback: Tentar carregar do cache gerado pelo viewport 3D
            var cachedPath = _thumbnailService.GetCachedThumbnailPath(SelectedFile.FullPath);
            if (cachedPath != null && TryLoadBitmapFromFile(cachedPath, out var cachedBitmap))
            {
                PhotoImage = cachedBitmap;
            }
            else
            {
                PhotoImage = null;
            }
        }

        private static bool TryLoadBitmapFromFile(string path, out BitmapImage? bitmap)
        {
            try
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.UriSource = new Uri(path);
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.EndInit();
                img.Freeze();
                bitmap = img;
                return true;
            }
            catch
            {
                bitmap = null;
                return false;
            }
        }

        // ─── Conversão Sob Demanda ────────────────────────────────────────

        private void OnConversionCompleted(string filePath, bool success, string? errorMessage)
        {
            // Precisa rodar no thread da UI
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                // Encontrar o FileItem correspondente
                var fileItem = FindFileItem(TreeItems, filePath) ?? FindFileItem(_allTreeItems, filePath);

                if (fileItem != null)
                {
                    if (success)
                    {
                        fileItem.ConversionStatus = Models.ConversionStatus.Converted;
                        fileItem.ConversionErrorMessage = null;
                        StatusMessage = $"✅ {fileItem.Name} convertido com sucesso!";

                        // Se é o arquivo selecionado, carregar automaticamente
                        if (SelectedFile != null && SelectedFile.FullPath.Equals(filePath, StringComparison.OrdinalIgnoreCase))
                        {
                            _ = Load3DMeshesAsync(fileItem);
                            CanRenderSelectedNow = false;
                        }
                    }
                    else
                    {
                        fileItem.ConversionStatus = Models.ConversionStatus.Error;
                        fileItem.ConversionErrorMessage = errorMessage;
                        StatusMessage = $"❌ Falha ao converter {fileItem.Name}: {errorMessage}";
                        CanRenderSelectedNow = true;
                    }
                }

                ConvertingFileName = null;
            });
        }

        private void OnIsConvertingChanged(bool isConverting)
        {
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                IsConvertingOnDemand = isConverting;
            });
        }

        private FileItem? FindFileItem(System.Collections.IEnumerable items, string targetPath)
        {
            foreach (var item in items)
            {
                if (item is FileItem fileItem && fileItem.FullPath.Equals(targetPath, StringComparison.OrdinalIgnoreCase))
                    return fileItem;
                if (item is Models.FolderItem folder && folder.IsLoaded)
                {
                    var found = FindFileItem(folder.Children, targetPath);
                    if (found != null) return found;
                }
            }
            return null;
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
            _hydrationCts?.Cancel();
            _hydrationCts?.Dispose();
            _hydrationCts = new CancellationTokenSource();

            RootFolderPath = path;
            AppSettings.SetLastOpenedFolder(path);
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

                    // Definir status de conversão para arquivos Revit
                    if (fileItem.IsConvertible)
                    {
                        fileItem.ConversionStatus = _modelLoader.HasCachedModel(fileItem.FullPath)
                            ? Models.ConversionStatus.Converted
                            : Models.ConversionStatus.Pending;
                    }
                }
                else if (item is FolderItem folder && folder.IsLoaded)
                {
                    ApplyMetadataToItems(folder.Children);
                }
            }

            // Hidratação assíncrona nativa de thumbnails e metadados OLE (.rfa / .rvt) sem bloquear a UI (RNF02)
            var ct = _hydrationCts?.Token ?? CancellationToken.None;
            _ = _folderScan.HydrateRevitMetadataAsync(
                items,
                _revitMetadataService,
                _tagsService,
                ApplyExtractedMetadataToItem,
                ct);
        }

        private async Task EnsureRevitMetadataLoadedAsync(FileItem fileItem)
        {
            if (!fileItem.IsConvertible)
                return;

            if (!string.IsNullOrEmpty(fileItem.RevitVersion) && !string.IsNullOrEmpty(fileItem.ThumbnailPath))
                return;

            try
            {
                var metadata = await _revitMetadataService.GetOrExtractMetadataAsync(fileItem.FullPath);
                if (metadata != null)
                {
                    if (metadata.SuggestedTags.Count > 0)
                        _tagsService.AddTags(fileItem.FullPath, metadata.SuggestedTags);

                    ApplyExtractedMetadataToItem(fileItem, metadata);
                    if (SelectedFile == fileItem)
                        UpdateSelectedFileTags();
                }
            }
            catch
            {
                // Resiliência (RNF03)
            }
        }

        private void ApplyExtractedMetadataToItem(FileItem fileItem, RevitFileMetadata metadata)
        {
            void Update()
            {
                if (!string.IsNullOrEmpty(metadata.ThumbnailCachePath) && File.Exists(metadata.ThumbnailCachePath))
                    fileItem.ThumbnailPath = metadata.ThumbnailCachePath;

                fileItem.RevitVersion = metadata.RevitVersion;
                fileItem.RevitCategory = metadata.Category;
                fileItem.FamilyName = metadata.FamilyName;
                fileItem.FamilyTypes = metadata.FamilyTypes;
                fileItem.Tags = _tagsService.GetTags(fileItem.FullPath);

                if (SelectedFile == fileItem)
                {
                    UpdateSelectedFileTags();
                    if (IsPhotoMode && PhotoImage == null && !string.IsNullOrEmpty(fileItem.ThumbnailPath))
                        LoadPhotoForCurrentFile();
                }
            }

                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                if (dispatcher == null || dispatcher.CheckAccess())
                    Update();
                else
                    dispatcher.Invoke(Update);
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;

                _conversionService.ConversionCompleted -= OnConversionCompleted;
                _conversionService.IsConvertingChanged -= OnIsConvertingChanged;

                _hydrationCts?.Cancel();
                _hydrationCts?.Dispose();
                _hydrationCts = null;

                _rvtConversionCts?.Cancel();
                _rvtConversionCts?.Dispose();
                _rvtConversionCts = null;

                _conversionService.Dispose();
                ClearSceneModels();
                (EffectsManager as IDisposable)?.Dispose();
            }
        }
}
