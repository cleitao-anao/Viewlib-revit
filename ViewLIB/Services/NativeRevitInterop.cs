using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ViewLIB.Services;

/// <summary>
/// Ponte P/Invoke para a biblioteca nativa <c>viewlib_rvt.dll</c> (Rust / BIMCraft Apache-2.0).
/// Permite converter arquivos Revit (<c>.rvt</c>) para <c>.glb</c> em processo, sem abrir o Revit
/// e sem executar binários CLI externos.
/// </summary>
internal static class NativeRevitInterop
{
    public const string LibraryName = "viewlib_rvt.dll";

    public const int ErrOk = 0;
    public const int ErrConversionFailed = 1;
    public const int ErrUnsupportedFamily = 2;
    public const int ErrInvalidArgs = 3;
    public const int ErrInternalPanic = 4;

    private static readonly object LoadSync = new();
    private static IntPtr _libraryHandle;
    private static bool _loadAttempted;
    private static string? _loadedPath;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr VersionDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ConvertToGlbDelegate(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string inputPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputGlbPath,
        byte[] errBuf,
        nuint errBufLen);

    private static VersionDelegate? _versionFn;
    private static ConvertToGlbDelegate? _convertFn;

    /// <summary>
    /// Indica se <c>viewlib_rvt.dll</c> está disponível e carregada no processo.
    /// </summary>
    public static bool IsAvailable(string? customDllPath = null)
    {
        EnsureLoaded(customDllPath);
        return _convertFn != null;
    }

    /// <summary>
    /// Caminho da DLL carregada, se disponível.
    /// </summary>
    public static string? LoadedPath => _loadedPath;

    /// <summary>
    /// Retorna a versão da biblioteca nativa <c>viewlib_rvt.dll</c>, se disponível.
    /// </summary>
    public static string? GetVersion(string? customDllPath = null)
    {
        EnsureLoaded(customDllPath);
        if (_versionFn == null)
            return null;

        try
        {
            IntPtr ptr = _versionFn();
            return ptr == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(ptr);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Executa a conversão nativa de um arquivo Revit para <c>.glb</c> em processo.
    /// </summary>
    public static (int Code, string? ErrorMessage) ConvertToGlb(
        string inputPath,
        string outputGlbPath,
        string? customDllPath = null)
    {
        EnsureLoaded(customDllPath);
        if (_convertFn == null)
            return (ErrConversionFailed, $"Biblioteca nativa {LibraryName} não encontrada.");

        var errBuf = new byte[2048];
        int code = _convertFn(inputPath, outputGlbPath, errBuf, (nuint)errBuf.Length);
        if (code == ErrOk)
            return (ErrOk, null);

        int nulIdx = Array.IndexOf(errBuf, (byte)0);
        int len = nulIdx >= 0 ? nulIdx : errBuf.Length;
        string error = len > 0
            ? Encoding.UTF8.GetString(errBuf, 0, len)
            : $"Código de erro nativo {code}.";

        return (code, error);
    }

    private static void EnsureLoaded(string? customDllPath)
    {
        if (_loadAttempted && string.IsNullOrEmpty(customDllPath))
            return;

        lock (LoadSync)
        {
            if (_convertFn != null)
                return;

            if (!string.IsNullOrWhiteSpace(customDllPath))
            {
                TryLoadFromPath(customDllPath);
                return;
            }

            if (_loadAttempted)
                return;

            _loadAttempted = true;

            string[] candidates =
            [
                Path.Combine(AppContext.BaseDirectory, LibraryName),
                Path.Combine(AppContext.BaseDirectory, "Tools", LibraryName),
                Path.Combine(AppContext.BaseDirectory, "Native", LibraryName)
            ];

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate) && TryLoadFromPath(candidate))
                    return;
            }

            // Fallback: busca padrão do Windows (PATH / diretório do processo)
            if (NativeLibrary.TryLoad(LibraryName, out var handle))
            {
                BindExports(handle, LibraryName);
            }
        }
    }

    private static bool TryLoadFromPath(string path)
    {
        if (!File.Exists(path))
            return false;

        if (!NativeLibrary.TryLoad(path, out var handle))
            return false;

        return BindExports(handle, path);
    }

    private static bool BindExports(IntPtr handle, string loadedPath)
    {
        if (!NativeLibrary.TryGetExport(handle, "viewlib_convert_to_glb", out var convertPtr))
        {
            NativeLibrary.Free(handle);
            return false;
        }

        _libraryHandle = handle;
        _loadedPath = loadedPath;
        _convertFn = Marshal.GetDelegateForFunctionPointer<ConvertToGlbDelegate>(convertPtr);

        if (NativeLibrary.TryGetExport(handle, "viewlib_rvt_version", out var versionPtr))
        {
            _versionFn = Marshal.GetDelegateForFunctionPointer<VersionDelegate>(versionPtr);
        }

        return true;
    }
}
