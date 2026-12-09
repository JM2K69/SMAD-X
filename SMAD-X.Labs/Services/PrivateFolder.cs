using System;
using System.IO;

namespace SMADX.Services
{
    /// <summary>
    /// Dossier réservé à l'utilisateur : sous Linux et macOS, droits 0700, pour que les copies de secours et les registres
    /// ne soient pas lisibles par les autres comptes du poste (un dossier personnel est souvent lisible par tous). Sous
    /// Windows, le profil de l'utilisateur est déjà privé.
    /// </summary>
    public static class PrivateFolder
    {
        public static DirectoryInfo Create(string path)
        {
            if (OperatingSystem.IsWindows()) return Directory.CreateDirectory(path);
            var folder = Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            // Un dossier qui existait déjà garde ses droits : on les resserre
            try { File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return folder;
        }
    }
}
