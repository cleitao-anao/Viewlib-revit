using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ViewLIB.Services
{
    public class TagsService
    {
        private readonly string _filePath;
        private Dictionary<string, List<string>> _tags; // key=filepath(lower), value=list of tags

        public static readonly string[] PredefinedTags = {
            "Estrutural", "Hidráulico", "Elétrico", "Mobiliário", "Paisagismo"
        };

        public TagsService()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            _filePath = Path.Combine(dir, "tags.json");
            _tags = Load();
        }

        public List<string> GetTags(string fullPath)
        {
            var key = fullPath.ToLowerInvariant();
            return _tags.TryGetValue(key, out var tags) ? new List<string>(tags) : new List<string>();
        }

        public void AddTag(string fullPath, string tag)
        {
            var key = fullPath.ToLowerInvariant();
            if (!_tags.ContainsKey(key))
                _tags[key] = new List<string>();
            
            if (!_tags[key].Contains(tag, StringComparer.OrdinalIgnoreCase))
            {
                _tags[key].Add(tag);
                Save();
            }
        }

        public void RemoveTag(string fullPath, string tag)
        {
            var key = fullPath.ToLowerInvariant();
            if (_tags.TryGetValue(key, out var tags))
            {
                tags.RemoveAll(t => t.Equals(tag, StringComparison.OrdinalIgnoreCase));
                if (tags.Count == 0)
                    _tags.Remove(key);
                Save();
            }
        }

        public bool HasTag(string fullPath, string tag)
        {
            var key = fullPath.ToLowerInvariant();
            return _tags.TryGetValue(key, out var tags) && tags.Contains(tag, StringComparer.OrdinalIgnoreCase);
        }

        public IEnumerable<string> GetAllUsedTags()
        {
            return _tags.Values.SelectMany(t => t).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t);
        }

        public void RenameKey(string oldPath, string newPath)
        {
            var oldKey = oldPath.ToLowerInvariant();
            if (_tags.TryGetValue(oldKey, out var tags))
            {
                _tags.Remove(oldKey);
                _tags[newPath.ToLowerInvariant()] = tags;
                Save();
            }
        }

        private Dictionary<string, List<string>> Load()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    var json = File.ReadAllText(_filePath);
                    var result = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json);
                    return result ?? new();
                }
            }
            catch { }
            return new();
        }

        private void Save()
        {
            try
            {
                var json = JsonSerializer.Serialize(_tags, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_filePath, json);
            }
            catch { }
        }
    }
}
