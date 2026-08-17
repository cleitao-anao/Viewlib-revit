using System;
using System.Linq;
using System.Windows;
using Microsoft.Win32;

namespace ViewLIB.Services
{
    public static class ThemeManager
    {
        public const string ThemeSystem = "Padrão do Sistema";
        public const string ThemeDark = "Cinza Escuro";
        public const string ThemeLight = "Claro";
        public const string ThemeGreen = "Verde Clássico";

        public static readonly string[] AvailableThemes = { ThemeSystem, ThemeDark, ThemeLight, ThemeGreen };

        private static string _currentTheme = ThemeSystem;
        private static bool _isListening = false;

        public static void Initialize()
        {
            if (!_isListening)
            {
                SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
                _isListening = true;
            }
        }

        private static void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General && _currentTheme == ThemeSystem)
            {
                // Dispara na thread da UI para evitar ThreadStateException
                Application.Current.Dispatcher.Invoke(() =>
                {
                    ApplyTheme(ThemeSystem);
                });
            }
        }

        public static void ApplyTheme(string themeName)
        {
            _currentTheme = themeName;
            string dictPath;

            if (themeName == ThemeSystem)
            {
                bool isDark = IsWindowsDarkMode();
                dictPath = isDark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml";
            }
            else if (themeName == ThemeLight)
            {
                dictPath = "Themes/LightTheme.xaml";
            }
            else if (themeName == ThemeGreen)
            {
                dictPath = "Themes/GreenTheme.xaml";
            }
            else
            {
                dictPath = "Themes/DarkTheme.xaml";
            }

            var dict = new ResourceDictionary { Source = new Uri(dictPath, UriKind.Relative) };
            
            var appDicts = Application.Current.Resources.MergedDictionaries;
            var oldTheme = appDicts.FirstOrDefault(d => d.Source != null && d.Source.OriginalString.StartsWith("Themes/"));
            
            if (oldTheme != null)
            {
                appDicts.Remove(oldTheme);
            }
            appDicts.Add(dict);
        }

        public static bool IsWindowsDarkMode()
        {
            try
            {
                const string registryKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                const string registryValueName = "AppsUseLightTheme";

                using var key = Registry.CurrentUser.OpenSubKey(registryKeyPath);
                if (key != null)
                {
                    var registryValueObject = key.GetValue(registryValueName);
                    if (registryValueObject != null)
                    {
                        int registryValue = (int)registryValueObject;
                        return registryValue == 0;
                    }
                }
            }
            catch { }
            return true;
        }
    }
}
