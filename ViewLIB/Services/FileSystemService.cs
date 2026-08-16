using System;
using System.IO;

namespace ViewLIB.Services
{
    public class FileSystemService
    {
        public bool RenameFileOrFolder(string currentPath, string newName, out string newPath, out string errorMessage)
        {
            newPath = string.Empty;
            errorMessage = string.Empty;

            try
            {
                var directory = Path.GetDirectoryName(currentPath);
                if (directory == null)
                {
                    errorMessage = "Caminho inválido.";
                    return false;
                }

                if (File.Exists(currentPath))
                {
                    string ext = Path.GetExtension(currentPath);
                    if (!string.IsNullOrEmpty(ext) && !newName.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                    {
                        newName += ext;
                    }
                }

                newPath = Path.Combine(directory, newName);

                if (currentPath.Equals(newPath, StringComparison.OrdinalIgnoreCase))
                {
                    return true; // Nada a fazer
                }

                if (File.Exists(currentPath))
                {
                    if (File.Exists(newPath) || Directory.Exists(newPath))
                    {
                        errorMessage = "Já existe um arquivo ou pasta com esse nome.";
                        return false;
                    }
                    File.Move(currentPath, newPath);
                    return true;
                }
                else if (Directory.Exists(currentPath))
                {
                    if (File.Exists(newPath) || Directory.Exists(newPath))
                    {
                        errorMessage = "Já existe um arquivo ou pasta com esse nome.";
                        return false;
                    }
                    Directory.Move(currentPath, newPath);
                    return true;
                }

                errorMessage = "Arquivo ou pasta não encontrado.";
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public bool CreateFolder(string parentPath, string folderName, out string newFolderPath, out string errorMessage)
        {
            newFolderPath = string.Empty;
            errorMessage = string.Empty;

            try
            {
                newFolderPath = Path.Combine(parentPath, folderName);

                if (Directory.Exists(newFolderPath) || File.Exists(newFolderPath))
                {
                    errorMessage = "Já existe um arquivo ou pasta com esse nome neste local.";
                    return false;
                }

                Directory.CreateDirectory(newFolderPath);
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public bool MoveItem(string sourcePath, string targetDirectoryPath, out string newPath, out string errorMessage)
        {
            newPath = string.Empty;
            errorMessage = string.Empty;

            try
            {
                var itemName = Path.GetFileName(sourcePath);
                newPath = Path.Combine(targetDirectoryPath, itemName);

                if (sourcePath.Equals(newPath, StringComparison.OrdinalIgnoreCase))
                {
                    errorMessage = "O item já está neste destino.";
                    return false; // Mesma pasta
                }

                if (File.Exists(sourcePath))
                {
                    if (File.Exists(newPath) || Directory.Exists(newPath))
                    {
                        errorMessage = "Já existe um arquivo ou pasta com o mesmo nome no destino.";
                        return false;
                    }
                    File.Move(sourcePath, newPath);
                    return true;
                }
                else if (Directory.Exists(sourcePath))
                {
                    if (File.Exists(newPath) || Directory.Exists(newPath))
                    {
                        errorMessage = "Já existe um arquivo ou pasta com o mesmo nome no destino.";
                        return false;
                    }
                    
                    // Prevenir mover uma pasta para dentro de si mesma
                    if (targetDirectoryPath.StartsWith(sourcePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || 
                        targetDirectoryPath.Equals(sourcePath, StringComparison.OrdinalIgnoreCase))
                    {
                        errorMessage = "Não é possível mover uma pasta para dentro de si mesma.";
                        return false;
                    }

                    Directory.Move(sourcePath, newPath);
                    return true;
                }

                errorMessage = "Item original não encontrado.";
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public bool DeleteItem(string path, out string errorMessage)
        {
            errorMessage = string.Empty;
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    return true;
                }
                else if (Directory.Exists(path))
                {
                    Directory.Delete(path, true); // Deleta recursivamente
                    return true;
                }
                
                errorMessage = "Item não encontrado.";
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }
    }
}
