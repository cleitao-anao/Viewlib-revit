using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;

namespace ViewLIB.Services
{
    public class ThumbnailService
    {
        private readonly string _cacheDirectory;

        public ThumbnailService()
        {
            _cacheDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB", "ThumbnailCache");
            if (!Directory.Exists(_cacheDirectory))
            {
                Directory.CreateDirectory(_cacheDirectory);
            }
        }

        private string ComputeHash(string input)
        {
            using (var sha256 = SHA256.Create())
            {
                var hashBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(input.ToLowerInvariant()));
                var sb = new StringBuilder();
                foreach (var b in hashBytes)
                {
                    sb.Append(b.ToString("x2"));
                }
                return sb.ToString();
            }
        }

        public string? GetCachePath(string sourceFilePath)
        {
            if (string.IsNullOrEmpty(sourceFilePath))
                return null;

            var hash = ComputeHash(sourceFilePath);
            return Path.Combine(_cacheDirectory, $"{hash}.png");
        }

        public bool HasCachedThumbnail(string sourceFilePath)
        {
            var cachePath = GetCachePath(sourceFilePath);
            return cachePath != null && File.Exists(cachePath);
        }

        public string? GetCachedThumbnailPath(string sourceFilePath)
        {
            var cachePath = GetCachePath(sourceFilePath);
            if (cachePath != null && File.Exists(cachePath))
            {
                return cachePath;
            }
            return null;
        }

        public void SaveThumbnail(BitmapSource bitmap, string sourceFilePath)
        {
            if (bitmap == null || string.IsNullOrEmpty(sourceFilePath))
                return;

            var cachePath = GetCachePath(sourceFilePath);
            if (cachePath == null)
                return;

            using (var fileStream = new FileStream(cachePath, FileMode.Create))
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                encoder.Save(fileStream);
            }
        }

        public void RenameCache(string oldSourceFilePath, string newSourceFilePath)
        {
            var oldCachePath = GetCachePath(oldSourceFilePath);
            var newCachePath = GetCachePath(newSourceFilePath);

            if (oldCachePath != null && newCachePath != null && File.Exists(oldCachePath))
            {
                try
                {
                    if (File.Exists(newCachePath))
                    {
                        File.Delete(newCachePath);
                    }
                    File.Move(oldCachePath, newCachePath);
                }
                catch { } // ignora erros de IO ao renomear thumbnail
            }
        }
    }
}
