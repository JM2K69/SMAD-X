using SMARX.Services;

namespace SMARX.Tests;

public class DocumentWriterTests
{
    /// <summary>Un disque qui se remplit pendant l'écriture.</summary>
    private sealed class FullDisk : MemoryStream
    {
        public override void Flush() => throw new IOException("disque plein");
        public override Task FlushAsync(CancellationToken cancellationToken) => throw new IOException("disque plein");
        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("disque plein");
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("disque plein");
    }

    [Fact]
    public async Task WritesTheWholeContent()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.smarx.json");
        try
        {
            Assert.Null(await DocumentWriter.TryWriteAsync(() => Task.FromResult<Stream>(File.Create(path)), "copie é"));
            Assert.Equal("copie é", await File.ReadAllTextAsync(path));
        }
        finally { File.Delete(path); }
    }

    /// <summary>Un fichier en lecture seule refuse l'écriture : la raison est rendue, aucune exception ne sort.</summary>
    [Fact]
    public async Task RefusedLocation_GivesTheReason_AndKeepsTheFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.smarx.json");
        await File.WriteAllTextAsync(path, "avant");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            Assert.False(string.IsNullOrWhiteSpace(await DocumentWriter.TryWriteAsync(() => Task.FromResult<Stream>(new FileStream(path, FileMode.Create)), "copie")));
            Assert.Equal("avant", await File.ReadAllTextAsync(path));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
    }

    [Fact]
    public async Task FailureWhileWriting_IsNotASuccess()
    {
        Assert.Equal("disque plein", await DocumentWriter.TryWriteAsync(() => Task.FromResult<Stream>(new FullDisk()), "copie"));
    }
}
