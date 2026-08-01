using System.Collections.ObjectModel;
using System.IO;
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

        // ─── HelixToolkit ─────────────────────────────────────────────────
        public IEffectsManager EffectsManager { get; } = new DefaultEffectsManager();

        // ─── Modo de visualização ─────────────────────────────────────────
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsPhotoMode))]
        private bool _is3DMode = true;

        public bool IsPhotoMode => !Is3DMode;

        // ─── Geometria carregada ──────────────────────────────────────────
        [ObservableProperty]
        private ObservableCollection<MeshGeometryModel3D> _sceneModels = new();

        // ─── Explorador de pastas ─────────────────────────────────────────
        [ObservableProperty]
        private ObservableCollection<object> _treeItems = new();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasRootFolder))]
        private string? _rootFolderPath;

        public bool HasRootFolder => !string.IsNullOrEmpty(RootFolderPath);

        // ─── Arquivo selecionado ──────────────────────────────────────────
        [ObservableProperty]
        private FileItem? _selectedFile;

        [ObservableProperty]
        private string _statusMessage = "Abra uma pasta para começar.";

        [ObservableProperty]
        private bool _isLoading = false;

        [ObservableProperty]
        private bool _isUnsupportedFile = false;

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
            // WPF não tem FolderBrowserDialog moderno nativo — usamos o hack via OpenFileDialog
            var dialog = new OpenFolderDialog
            {
                Title = "Selecione a pasta da biblioteca de componentes"
            };

            if (dialog.ShowDialog() == true)
            {
                LoadFolder(dialog.FolderName);
            }
        }

        [RelayCommand]
        private void ToggleMode()
        {
            Is3DMode = !Is3DMode;
        }

        [RelayCommand]
        private async Task OpenFile(FileItem? item)
        {
            if (item == null) return;
            SelectedFile = item;

            if (!item.IsViewable)
            {
                IsUnsupportedFile = true;
                StatusMessage = $"'{item.Extension}' não pode ser visualizado diretamente. Converta para .glb primeiro.";
                return;
            }

            IsUnsupportedFile = false;
            IsLoading = true;
            StatusMessage = $"Carregando {item.Name}...";
            SceneModels.Clear();

            try
            {
                var rawMeshes = await Task.Run(() => _modelLoader.Load(item.FullPath));

                if (rawMeshes == null || rawMeshes.Count == 0)
                {
                    StatusMessage = $"Não foi possível carregar '{item.Name}'.";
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
            folder?.LoadChildren();
        }

        // ─── Lógica interna ───────────────────────────────────────────────

        private void LoadFolder(string path)
        {
            RootFolderPath = path;
            StatusMessage = $"Escaneando {Path.GetFileName(path)}...";
            TreeItems = _folderScan.ScanRoot(path);

            var count = TreeItems.Count;
            StatusMessage = count == 0
                ? "Pasta vazia ou sem arquivos suportados."
                : $"{count} item(ns) encontrado(s) em '{Path.GetFileName(path)}'.";

            SceneModels.Clear();
            SelectedFile = null;
        }
    }
}
