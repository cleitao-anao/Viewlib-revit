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
    }
}
