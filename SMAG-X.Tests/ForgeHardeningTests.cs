using System.Net;
using System.Net.Sockets;
using System.Text;
using SMAGX.Forge;
using SMAGX.Git;

namespace SMAGX.Tests;

/// <summary>
/// Le travail à deux sur le réseau de la salle, face à un élève malveillant : code à six chiffres, essais limités, seul le
/// poste du camarade accepté, demandes bornées, adresses locales seulement ; objets, branches et arbres reçus vérifiés
/// comme le fait Git à la réception, pour qu'une forge piégée ne ferme ni SMAG-X ni Studio.
/// </summary>
public class ForgeHardeningTests
{
    private static ForgeRequest Hello(string code) => new() { Op = "hello", Code = code };

    private static readonly Signature Someone = new("Alice", "alice@example.com", new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(1)));

    [Fact]
    public void Code_HasSixDigits_DrawnAtRandom()
    {
        var codes = Enumerable.Range(0, 50).Select(_ => ForgeServer.NewCode()).ToList();
        Assert.All(codes, c => Assert.Matches("^[0-9]{6}$", c));
        Assert.True(codes.Distinct().Count() > 40);
    }

    [Fact]
    public void WrongCodes_FromOneComputer_GetItRefused_UntilTheServerStops()
    {
        using var server = new ForgeServer([new SMAGX.Forge.Forge()], "482193");
        var refused = new List<(string, ForgeRefusal)>();
        server.Refused += (address, reason) => refused.Add((address, reason));

        for (var i = 1; i < ForgeServer.MaxFailures; i++)
            Assert.Equal("code", server.Process(Hello("000000"), "10.0.0.42").Error);
        Assert.Equal("code-blocked", server.Process(Hello("000001"), "10.0.0.42").Error);
        // Même le bon code est refusé désormais ; les autres postes ne sont pas touchés
        Assert.Equal("code-blocked", server.Process(Hello("482193"), "10.0.0.42").Error);
        Assert.Equal([("10.0.0.42", ForgeRefusal.Blocked)], refused);
        Assert.True(server.Process(Hello("482193"), "10.0.0.7").Ok);
    }

    [Fact]
    public void OnlyThePartner_IsAccepted_UntilReleased()
    {
        using var server = new ForgeServer([new SMAGX.Forge.Forge()], "482193");
        var visited = new List<string>();
        var refused = new List<(string, ForgeRefusal)>();
        server.Visited += visited.Add;
        server.Refused += (address, reason) => refused.Add((address, reason));

        Assert.True(server.Process(Hello("482193"), "192.168.1.20").Ok);
        Assert.Equal("192.168.1.20", server.Partner);
        Assert.True(server.Process(Hello("482193"), "192.168.1.20").Ok);
        Assert.Equal("code-taken", server.Process(Hello("482193"), "192.168.1.21").Error);
        Assert.Equal([("192.168.1.21", ForgeRefusal.Taken)], refused);

        server.ReleasePartner();
        Assert.True(server.Process(Hello("482193"), "192.168.1.21").Ok);
        Assert.Equal("192.168.1.21", server.Partner);
        Assert.Equal(["192.168.1.20", "192.168.1.21"], visited);
    }

    [Fact]
    public void RefusalReasons_ReachTheJoiningComputer()
    {
        using var server = new ForgeServer([new SMAGX.Forge.Forge()], "482193");
        server.Start(0, IPAddress.Loopback);
        server.Process(Hello("482193"), "192.168.1.20"); // le camarade est déjà connecté
        var taken = Assert.Throws<ForgeRefusedException>(() => RemoteForge.Connect("127.0.0.1", server.Port, "482193"));
        Assert.Equal(ForgeRefusal.Taken, taken.Reason);
        var wrong = Assert.Throws<ForgeRefusedException>(() => RemoteForge.Connect("127.0.0.1", server.Port, "111111"));
        Assert.Equal(ForgeRefusal.Code, wrong.Reason);
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.12.0.5", true)]
    [InlineData("172.16.3.4", true)]
    [InlineData("172.31.255.1", true)]
    [InlineData("192.168.56.1", true)]
    [InlineData("169.254.10.1", true)]
    [InlineData("100.64.1.1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("::1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("193.51.24.1", false)]
    [InlineData("2001:db8::1", false)]
    public void OnlyAddressesOfTheLocalNetwork_AreServed(string address, bool local) =>
        Assert.Equal(local, ForgeServer.IsLocalNetwork(IPAddress.Parse(address)));

    [Fact]
    public async Task AnEndlessLine_IsCutOff_AndTheServerGoesOn()
    {
        using var server = new ForgeServer([new SMAGX.Forge.Forge()], "482193");
        server.Start(0, IPAddress.Loopback);
        using (var flood = new TcpClient())
        {
            await flood.ConnectAsync(IPAddress.Loopback, server.Port);
            var junk = new byte[1024 * 1024];
            Array.Fill(junk, (byte)'y');
            try
            {
                for (var i = 0; i <= ForgeServer.MaxRequestBytes / junk.Length; i++)
                    await flood.GetStream().WriteAsync(junk);
            }
            catch (IOException) { } // le serveur a fermé la connexion : c'est attendu
        }
        Assert.Single(RemoteForge.Connect("127.0.0.1", server.Port, "482193"));

        // La lecture bornée elle-même
        await Assert.ThrowsAsync<InvalidDataException>(() => Wire.ReadLineAsync(new MemoryStream(new byte[100]), 10, CancellationToken.None));
        Assert.Equal("{\"op\":\"hello\"}", await Wire.ReadLineAsync(new MemoryStream(Encoding.UTF8.GetBytes("{\"op\":\"hello\"}\r\nreste")), 100, CancellationToken.None));
        Assert.Null(await Wire.ReadLineAsync(new MemoryStream(), 100, CancellationToken.None));
    }

    [Theory]
    [InlineData("refs/heads/main", true)]
    [InlineData("refs/heads/feature/menu", true)]
    [InlineData("refs/heads/v1.2", true)]
    [InlineData("refs/tags/v1", false)]
    [InlineData("refs/heads/", false)]
    [InlineData("refs/heads/a..b", false)]
    [InlineData("refs/heads/a@{1}", false)]
    [InlineData("refs/heads/.cache", false)]
    [InlineData("refs/heads/x.lock", false)]
    [InlineData("refs/heads/a b", false)]
    [InlineData("refs/heads/a\u001bb", false)]
    [InlineData("refs/heads/a//b", false)]
    [InlineData("refs/heads/a/", false)]
    public void PushedBranchNames_FollowCheckRefFormat(string name, bool valid) => Assert.Equal(valid, SMAGX.Forge.Forge.IsBranchRef(name));

    /// <summary>Un dépôt d'un commit, dont l'arbre a la profondeur demandée (un fichier au fond).</summary>
    private static (ObjectStore Objects, ObjectId Commit) Nested(int depth)
    {
        var objects = new ObjectStore();
        var tree = objects.Put(new Tree([new TreeEntry(TreeEntry.FileMode, "fond.txt", objects.Put(new Blob("ok"u8.ToArray())))]));
        for (var i = 1; i < depth; i++)
            tree = objects.Put(new Tree([new TreeEntry(TreeEntry.TreeMode, "d", tree)]));
        return (objects, objects.Put(new Commit(tree, [], Someone, Someone, "piège\n")));
    }

    [Fact]
    public void APush_ThatIsIncompleteOrBadlyNamed_IsRejected_AndTheBranchStaysValid()
    {
        var forge = new SMAGX.Forge.Forge();
        forge.Create("classe/agence");
        var (objects, commit) = Nested(3);
        var blob = objects.Put(new Blob("pas un commit"u8.ToArray()));
        var missing = ObjectId.Parse(new string('a', 40));

        Assert.Equal(["refs/heads/a..b"], forge.Push("classe/agence", objects, [new RefUpdate("refs/heads/a..b", null, commit)]));
        Assert.Equal(["refs/heads/x"], forge.Push("classe/agence", objects, [new RefUpdate("refs/heads/x", null, blob)]));
        Assert.Equal(["refs/heads/y"], forge.Push("classe/agence", objects, [new RefUpdate("refs/heads/y", null, missing)]));
        Assert.Empty(forge.Push("classe/agence", objects, [new RefUpdate("refs/heads/main", null, commit)]));
        // La carte de la forge se lit toujours (une branche vers « zz » la faisait planter)
        Assert.Equal(["main"], forge.Projects().Single().Branches.Select(b => b.Branch));
        Assert.Throws<FormatException>(() => ObjectId.Parse("zz"));
        Assert.Throws<FormatException>(() => ObjectId.Parse(new string('A', 40)));
    }

    [Fact]
    public void ADeepTree_IsRefused_WithoutOverflowingTheStack()
    {
        var (objects, commit) = Nested(Repository.MaxTreeDepth + 10);
        var repo = new Repository("/piege.git", bare: true);
        repo.Objects.CopyFrom(objects);
        var error = Assert.Throws<InvalidDataException>(() => repo.Files(commit));
        Assert.Contains("trop profond", error.Message);
        Assert.False(SMAGX.Forge.Forge.IsComplete(objects, commit));

        // Une profondeur raisonnable se déplie, dans l'ordre de Git
        var (small, ok) = Nested(20);
        var fine = new Repository("/ok.git", bare: true);
        fine.Objects.CopyFrom(small);
        Assert.Equal(string.Join("/", Enumerable.Repeat("d", 19)) + "/fond.txt", Assert.Single(fine.Files(ok)).Key);
        Assert.True(SMAGX.Forge.Forge.IsComplete(small, ok));
    }

    [Fact]
    public void ReceivedTrees_AreCheckedLikeGitFsck()
    {
        var id = new byte[20];
        byte[] Entry(string mode, string name) => [.. Encoding.ASCII.GetBytes($"{mode} {name}\0"), .. id];

        Assert.Throws<FormatException>(() => ObjectCodec.Decode("tree", Entry("100644", "..")));
        Assert.Throws<FormatException>(() => ObjectCodec.Decode("tree", Entry("100644", ".git")));
        Assert.Throws<FormatException>(() => ObjectCodec.Decode("tree", Entry("100644", "a/b")));
        Assert.Throws<FormatException>(() => ObjectCodec.Decode("tree", Entry("160000", "module")));
        Assert.Throws<FormatException>(() => ObjectCodec.Decode("tree", Entry("100644", "court")[..^5])); // tronqué
        Assert.Throws<FormatException>(() => ObjectCodec.Decode("commit", "tree zz\nauthor a <b> 1 +0100\n\nmessage"u8.ToArray()));
        Assert.Throws<FormatException>(() => ObjectCodec.Decode("commit", "tree sans message"u8.ToArray()));
        Assert.Single(((Tree)ObjectCodec.Decode("tree", Entry("100644", "index.html"))).Entries);
    }
}
