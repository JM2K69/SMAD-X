using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SMADX.Services;

namespace SMARX.Services
{
    /// <summary>
    /// Enregistrement d'un document là où l'utilisateur le choisit. Un emplacement qui refuse l'écriture (dossier protégé,
    /// partage coupé, disque plein) est dit, avec sa raison, et un autre emplacement est proposé : rien n'est annoncé
    /// comme enregistré tant que tout n'est pas écrit.
    /// </summary>
    public static class DocumentWriter
    {
        /// <summary>Écrit le contenu en entier, fermeture du fichier comprise ; rend la raison de l'échec, ou null.</summary>
        public static async Task<string?> TryWriteAsync(Func<Task<Stream>> open, string content)
        {
            try
            {
                await using var stream = await open();
                await using var writer = new StreamWriter(stream);
                await writer.WriteAsync(content);
                await writer.FlushAsync();
                return null;
            }
            catch (Exception ex)
            {
                ErrorReporter.Log("Enregistrement", ex);
                return ex.GetBaseException().Message;
            }
        }

        /// <summary>
        /// Demande l'emplacement et y écrit <paramref name="content"/>, lu une fois l'emplacement choisi ; recommence ailleurs si l'écriture échoue. Rend le nom
        /// du fichier écrit, ou null si l'utilisateur renonce.
        /// </summary>
        public static async Task<string?> SaveAsync(Window owner, FilePickerSaveOptions options, Func<string> content, string notSaved)
        {
            var text = SmarxText.Instance;
            while (await owner.StorageProvider.SaveFilePickerAsync(options) is { } file)
            {
                if (await TryWriteAsync(file.OpenWriteAsync, content()) is not { } reason) return file.Name;
                var message = text.T($"{notSaved}\n\n« {file.Name} » n'a pas pu être écrit : {reason}\n\nChoisissez un autre emplacement, par exemple vos documents.",
                                     $"{notSaved}\n\n\"{file.Name}\" could not be written: {reason}\n\nChoose another location, for example your documents.");
                if (await ChoiceDialog.ShowAsync(owner, text.T("Enregistrement impossible", "Could not save"), message,
                        text.T("Choisir un autre emplacement…", "Choose another location…"), text.T("Annuler", "Cancel")) != 0)
                    return null;
            }
            return null;
        }
    }
}
