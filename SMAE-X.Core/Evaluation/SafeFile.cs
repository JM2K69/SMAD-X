using System.Text;

namespace SMAEX.Evaluation;

/// <summary>Écrit un fichier sans jamais perdre l'ancien : disque plein ou clé retirée, il reste tel quel.</summary>
public static class SafeFile
{
    public static void WriteAllText(string path, string text, Encoding encoding)
    {
        var temp = path + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write))
            {
                using (var writer = new StreamWriter(stream, encoding, leaveOpen: true)) writer.Write(text);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            // L'erreur à montrer est celle de l'écriture, pas celle du ménage
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }
}
