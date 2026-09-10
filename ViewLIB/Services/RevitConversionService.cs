using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ViewLIB.Services
{
    /// <summary>
    /// Gerencia a conversão sob demanda de arquivos Revit (RFA/RVT) para GLB,
    /// disparando o Revit via journal file com processamento em fila FIFO.
    /// </summary>
    public class RevitConversionService : IDisposable
    {
        // ─── Configurações ────────────────────────────────────────────────
        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB");
        private static readonly string CacheDir = Path.Combine(AppDataDir, "ModelCache");
        private static readonly string PendingExportPath = Path.Combine(AppDataDir, "pending_export.json");

        /// <summary>Timeout máximo para uma conversão individual (padrão: 5 minutos).</summary>
        public TimeSpan ConversionTimeout { get; set; } = TimeSpan.FromMinutes(5);

        // ─── Estado público ───────────────────────────────────────────────
        /// <summary>Indica se o Revit foi encontrado na máquina.</summary>
        public bool IsRevitAvailable => !string.IsNullOrEmpty(RevitPath);

        /// <summary>Caminho do executável Revit.exe detectado.</summary>
        public string? RevitPath { get; private set; }

        /// <summary>Indica se há uma conversão em andamento.</summary>
        public bool IsConverting { get; private set; }

        /// <summary>Caminho do arquivo sendo convertido no momento.</summary>
        public string? CurrentConvertingFile { get; private set; }

        /// <summary>Quantidade de itens na fila aguardando conversão.</summary>
        public int QueueCount => _queue.Count;

        // ─── Eventos ──────────────────────────────────────────────────────
        /// <summary>
        /// Disparado quando uma conversão é concluída (sucesso ou falha).
        /// Parâmetros: (filePath, success, errorMessage)
        /// </summary>
        public event Action<string, bool, string?>? ConversionCompleted;

        /// <summary>
        /// Disparado quando o estado de IsConverting muda.
        /// </summary>
        public event Action<bool>? IsConvertingChanged;

        // ─── Internos ─────────────────────────────────────────────────────
        private readonly ConcurrentQueue<string> _queue = new();
        private readonly SemaphoreSlim _processLock = new(1, 1);
        private readonly CancellationTokenSource _disposeCts = new();
        private CancellationTokenSource? _currentCts;
        private Process? _currentProcess;
        private bool _disposed;

        public RevitConversionService()
        {
            RevitPath = FindRevitExecutable();
            if (!Directory.Exists(CacheDir))
                Directory.CreateDirectory(CacheDir);
        }

        // ─── API Pública ──────────────────────────────────────────────────

        /// <summary>
        /// Adiciona um arquivo à fila de conversão e inicia o processamento se não estiver ativo.
        /// Retorna false se o Revit não está disponível ou o arquivo já está na fila/em processamento.
        /// </summary>
        public bool EnqueueConversion(string sourceFilePath)
        {
            if (!IsRevitAvailable || string.IsNullOrEmpty(sourceFilePath))
                return false;

            // Evitar duplicatas na fila
            if (CurrentConvertingFile != null &&
                CurrentConvertingFile.Equals(sourceFilePath, StringComparison.OrdinalIgnoreCase))
                return false;

            foreach (var item in _queue)
            {
                if (item.Equals(sourceFilePath, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            _queue.Enqueue(sourceFilePath);

            // Disparar processamento em background (não bloqueia)
            _ = Task.Run(() => ProcessQueueAsync(_disposeCts.Token));
            return true;
        }

        /// <summary>
        /// Cancela a conversão em andamento (se houver).
        /// </summary>
        public void CancelCurrent()
        {
            _currentCts?.Cancel();
            try
            {
                if (_currentProcess != null && !_currentProcess.HasExited)
                {
                    _currentProcess.Kill(entireProcessTree: true);
                }
            }
            catch { }
        }

        // ─── Processamento da Fila ────────────────────────────────────────

        private async Task ProcessQueueAsync(CancellationToken disposeCt)
        {
            // Garantir que apenas uma thread processa por vez
            if (!await _processLock.WaitAsync(0))
                return;

            try
            {
                while (_queue.TryDequeue(out var filePath) && !disposeCt.IsCancellationRequested)
                {
                    await ConvertSingleFileAsync(filePath, disposeCt);
                }
            }
            finally
            {
                _processLock.Release();
            }
        }

        private void Log(string message)
        {
            try
            {
                string logFile = Path.Combine(AppDataDir, "debug_log.txt");
                File.AppendAllText(logFile, $"[{DateTime.Now:HH:mm:ss}] [RevitService] {message}\n");
            }
            catch { }
        }

        private async Task ConvertSingleFileAsync(string sourceFilePath, CancellationToken disposeCt)
        {
            Log($"--- Inciando conversão para {sourceFilePath} ---");
            IsConverting = true;
            CurrentConvertingFile = sourceFilePath;
            IsConvertingChanged?.Invoke(true);

            string? journalPath = null;
            bool success = false;
            string? errorMessage = null;

            try
            {
                // 1. Verificar disponibilidade
                if (string.IsNullOrEmpty(RevitPath) || !File.Exists(RevitPath))
                {
                    Log("Revit não encontrado na máquina.");
                    throw new FileNotFoundException("Revit não encontrado na máquina.");
                }

                // Calcular caminho de saída esperado
                string hash = ComputeHash(sourceFilePath);
                string expectedGlb = Path.Combine(CacheDir, $"{hash}.glb");

                // 2. Criar arquivo sentinela para o add-in
                Log("Escrevendo pending_export.json");
                WritePendingExport(sourceFilePath);

                // 3. O journal file não é mais necessário (usamos Idling no App.cs)
                journalPath = null;

                // 4. Iniciar o Revit
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(disposeCt);
                _currentCts = cts;
                cts.CancelAfter(ConversionTimeout);

                var startInfo = new ProcessStartInfo
                {
                    FileName = RevitPath!,
                    Arguments = $"/language ENU /nosplash",
                    UseShellExecute = false,
                    CreateNoWindow = false
                };

                Log($"Iniciando Revit.exe {startInfo.Arguments}");
                _currentProcess = Process.Start(startInfo);
                if (_currentProcess != null)
                {
                    Log($"Revit iniciado. PID: {_currentProcess.Id}. Aguardando finalização (Timeout: {ConversionTimeout.TotalMinutes} min)...");
                }

                // 5. Aguardar saída do processo ou timeout
                try
                {
                    if (_currentProcess != null)
                        await _currentProcess.WaitForExitAsync(cts.Token);
                }
                catch (OperationCanceledException)
                {
                    // Timeout ou cancelamento manual
                    try { _currentProcess.Kill(entireProcessTree: true); } catch { }
                    errorMessage = cts.Token.IsCancellationRequested && !disposeCt.IsCancellationRequested
                        ? $"Conversão cancelada pelo usuário."
                        : $"Conversão excedeu o tempo limite de {ConversionTimeout.TotalMinutes:0} minutos.";
                    return;
                }

                // 6. Verificar se o GLB foi gerado
                if (File.Exists(expectedGlb))
                {
                    success = true;
                }
                else
                {
                    errorMessage = "O Revit encerrou mas o arquivo GLB não foi gerado. O modelo pode ser incompatível.";
                }
            }
            catch (Exception ex)
            {
                errorMessage = $"Erro inesperado: {ex.Message}";
            }
            finally
            {
                // Limpar arquivos temporários
                CleanupTempFiles(journalPath);

                _currentProcess?.Dispose();
                _currentProcess = null;
                _currentCts = null;
                CurrentConvertingFile = null;
                IsConverting = false;
                IsConvertingChanged?.Invoke(false);

                // Notificar resultado
                ConversionCompleted?.Invoke(sourceFilePath, success, errorMessage);
            }
        }

        // ─── Geração de Journal File ──────────────────────────────────────

        private string GenerateJournalFile(string sourceFilePath)
        {
            string journalDir = Path.Combine(AppDataDir, "Journals");
            if (!Directory.Exists(journalDir))
                Directory.CreateDirectory(journalDir);

            string journalPath = Path.Combine(journalDir, $"export_{DateTime.Now:yyyyMMdd_HHmmss}.txt");

            // Escapar barras invertidas para o journal
            string escapedPath = sourceFilePath.Replace("\\", "\\\\");

            var sb = new StringBuilder();
            sb.AppendLine("' ViewLIB On-Demand Export Journal");
            sb.AppendLine($"' Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"' Source: {sourceFilePath}");
            sb.AppendLine();
            sb.AppendLine($"Jrn.Command \"StartupPage\" , \"ID_FILE_MRU_FIRST\"");
            sb.AppendLine($"Jrn.Data \"FileOpenSubDialog\" , \"OpenAsLocalCheckBox\", \"True\"");
            sb.AppendLine($"Jrn.Data \"File Name\" , \"Value\", \"{escapedPath}\"");
            sb.AppendLine($"Jrn.PushButton \"FileOpenSubDialog\" , \"Open, ID_OK\"");
            sb.AppendLine();
            sb.AppendLine("' Aguardar carregamento e executar comando de exportação");
            sb.AppendLine("Jrn.RibbonEvent \"TabActivated:ViewLIB\"");
            sb.AppendLine("Jrn.RibbonEvent \"Execute external command:CustomCtrl_%CustomCtrl_%ViewLIB%Exportação%Exportar GLB:ViewLIB.RevitAddin.BatchExportCommand\"");
            sb.AppendLine();
            sb.AppendLine("' Fechar e sair");
            sb.AppendLine("Jrn.Command \"Internal\" , \"Close the active project , ID_REVIT_FILE_CLOSE\"");
            sb.AppendLine("Jrn.Command \"SystemMenu\" , \"Quit the application; prompts to save projects , ID_APP_EXIT\"");

            File.WriteAllText(journalPath, sb.ToString(), Encoding.UTF8);
            return journalPath;
        }

        // ─── Arquivo Sentinela ─────────────────────────────────────────────

        private void WritePendingExport(string sourceFilePath)
        {
            var data = new
            {
                sourceFilePath = sourceFilePath,
                timestamp = DateTime.Now.ToString("o")
            };
            string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(PendingExportPath, json, Encoding.UTF8);
        }

        // ─── Limpeza ──────────────────────────────────────────────────────

        private void CleanupTempFiles(string? journalPath)
        {
            try { if (File.Exists(PendingExportPath)) File.Delete(PendingExportPath); } catch { }
            try { if (journalPath != null && File.Exists(journalPath)) File.Delete(journalPath); } catch { }
        }

        // ─── Detecção do Revit ─────────────────────────────────────────────

        private static string? FindRevitExecutable()
        {
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            // Buscar do mais novo para o mais antigo
            for (int year = 2027; year >= 2024; year--)
            {
                string revitPath = Path.Combine(programFiles, "Autodesk", $"Revit {year}", "Revit.exe");
                if (File.Exists(revitPath))
                    return revitPath;
            }

            return null;
        }

        // ─── Hash (mesma lógica do ModelLoaderService) ─────────────────────

        private static string ComputeHash(string input)
        {
            using var sha256 = SHA256.Create();
            var hashBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(input.ToLowerInvariant()));
            var sb = new StringBuilder();
            foreach (var b in hashBytes)
                sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        // ─── Dispose ──────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _disposeCts.Cancel();
            CancelCurrent();
            _processLock.Dispose();
            _disposeCts.Dispose();
        }
    }
}
