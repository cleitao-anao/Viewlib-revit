using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace ViewLIB.Services
{
    public class FavoritesService
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
        private readonly string _filePath;
        private HashSet<string> _favorites;

        public FavoritesService()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            _filePath = Path.Combine(dir, "favorites.json");
            _favorites = Load();
        }

        public bool IsFavorite(string fullPath) => _favorites.Contains(fullPath.ToLowerInvariant());

        public void SetFavorite(string fullPath, bool isFavorite)
        {
            var key = fullPath.ToLowerInvariant();
            if (isFavorite)
                _favorites.Add(key);
            else
                _favorites.Remove(key);
            Save();
        }

        public void ToggleFavorite(string fullPath)
        {
            SetFavorite(fullPath, !IsFavorite(fullPath));
        }

        public void RenameKey(string oldPath, string newPath)
        {
            var oldKey = oldPath.ToLowerInvariant();
            if (_favorites.Contains(oldKey))
            {
                _favorites.Remove(oldKey);
                _favorites.Add(newPath.ToLowerInvariant());
                Save();
            }
        }

        public IReadOnlySet<string> GetAllFavorites() => _favorites;

        private HashSet<string> Load()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    var json = File.ReadAllText(_filePath);
                    var list = JsonSerializer.Deserialize<List<string>>(json);
                    return list != null ? new HashSet<string>(list, StringComparer.OrdinalIgnoreCase) : new(StringComparer.OrdinalIgnoreCase);
                }
            }
            catch { }
            return new(StringComparer.OrdinalIgnoreCase);
        }

        private void Save()
        {
            try
            {
                var json = JsonSerializer.Serialize(_favorites.ToList(), JsonOptions);
                File.WriteAllText(_filePath, json);
            }
            catch { }
        }
    }
}
