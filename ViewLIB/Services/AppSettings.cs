using Microsoft.Win32;

namespace ViewLIB.Services
{
    public static class AppSettings
    {
        private const string RegistryKeyPath = @"Software\ViewLIB";

        public static string GetLastOpenedFolder()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RegistryKeyPath);
                return key?.GetValue("LastOpenedFolder") as string ?? string.Empty;
            }
            catch { return string.Empty; }
        }

        public static void SetLastOpenedFolder(string path)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RegistryKeyPath);
                key.SetValue("LastOpenedFolder", path);
            }
            catch { }
        }

        public static bool IsFirstRun()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RegistryKeyPath);
                var value = key?.GetValue("FirstRunCompleted");
                return value == null;
            }
            catch { return false; } // Em caso de erro de acesso, não mostra
        }

        public static void SetFirstRunCompleted()
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RegistryKeyPath);
                key.SetValue("FirstRunCompleted", 1, RegistryValueKind.DWord);
            }
            catch { }
        }
    }
}
