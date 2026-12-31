using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SMAGX.Git;

namespace SMAGX.Forge;

/// <summary>Un objet Git en transit : identifiant, type et contenu brut (base64).</summary>
public sealed record WireObject(string Id, string Type, string Data);

/// <summary>New absent : la branche est à supprimer.</summary>
public sealed record WireUpdate(string Ref, string? Old, string? New);

public sealed record WireBranch(string Name, string Short);

public sealed record WireProject(string Path, List<WireBranch> Branches);

public sealed record WireForge(string Host, string Kind);

public sealed record WireKey(string Title, string Label, string Fingerprint, DateTimeOffset Added);

/// <summary>Une demande à la forge d'un autre SMAG-X : hello, list, create, open, push, work, act.</summary>
public sealed class ForgeRequest
{
    public string Op { get; set; } = "";
    public string? Code { get; set; }
    public string? Host { get; set; }
    public string? Project { get; set; }
    public string? Account { get; set; }
    public string? Title { get; set; }
    public string? Key { get; set; }
    public List<WireObject>? Objects { get; set; }
    public List<WireUpdate>? Updates { get; set; }
    public ForgeAction? Action { get; set; }
}

public sealed class ForgeResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public List<WireForge>? Forges { get; set; }
    public string? Account { get; set; }
    public List<WireKey>? Keys { get; set; }
    public string? Head { get; set; }
    public Dictionary<string, string>? Refs { get; set; }
    public List<WireObject>? Objects { get; set; }
    public List<string>? Rejected { get; set; }
    public List<WireProject>? Projects { get; set; }
    public ForgeCollaboration? Work { get; set; }
    public int? Number { get; set; }
}

/// <summary>Le format des échanges : une ligne JSON par demande et par réponse.</summary>
internal static class Wire
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static List<WireObject> Objects(ObjectStore store) =>
        store.Ids.Select(id => { var o = store.Get(id); return new WireObject(id.Hex, o.TypeName, Convert.ToBase64String(o.Body())); }).ToList();

    /// <summary>Range les objets reçus après avoir vérifié que chacun a bien l'identifiant annoncé.</summary>
    public static void Load(ObjectStore store, IEnumerable<WireObject> objects)
    {
        foreach (var w in objects)
        {
            var obj = ObjectCodec.Decode(w.Type, Convert.FromBase64String(w.Data));
            var id = store.Put(obj);
            if (id.Hex != w.Id) throw new InvalidDataException("objet altéré");
        }
    }

    /// <summary>
    /// Lit une ligne de <paramref name="max"/> octets au plus : au-delà, la connexion est abandonnée, au lieu de tout garder
    /// en mémoire jusqu'au retour à la ligne (« yes | nc » suffisait à faire tomber le SMAG-X qui sert).
    /// </summary>
    /// <exception cref="InvalidDataException">Ligne trop longue.</exception>
    public static async Task<string?> ReadLineAsync(Stream stream, int max, CancellationToken token)
    {
        using var line = new MemoryStream();
        var chunk = new byte[16 * 1024];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, token);
            if (Append(line, chunk, read, max) is { } done) return done;
            if (read == 0) return line.Length == 0 ? null : Decode(line);
        }
    }

    /// <summary>La même lecture, synchrone, avec une échéance pour toute la réponse (et pas seulement pour chaque lecture).</summary>
    /// <exception cref="IOException">Échéance dépassée.</exception>
    /// <exception cref="InvalidDataException">Ligne trop longue.</exception>
    public static string? ReadLine(Stream stream, int max, TimeSpan timeout)
    {
        using var line = new MemoryStream();
        var chunk = new byte[16 * 1024];
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var left = timeout - clock.Elapsed;
            if (left <= TimeSpan.Zero) throw new IOException("délai dépassé");
            stream.ReadTimeout = (int)Math.Max(1, Math.Min(left.TotalMilliseconds, 15000));
            var read = stream.Read(chunk, 0, chunk.Length);
            if (Append(line, chunk, read, max) is { } done) return done;
            if (read == 0) return line.Length == 0 ? null : Decode(line);
        }
    }

    private static string? Append(MemoryStream line, byte[] chunk, int read, int max)
    {
        var end = Array.IndexOf(chunk, (byte)'\n', 0, read);
        var count = end < 0 ? read : end;
        if (line.Length + count > max) throw new InvalidDataException("ligne trop longue");
        line.Write(chunk, 0, count);
        return end < 0 ? null : Decode(line);
    }

    private static string Decode(MemoryStream line) => Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length).TrimEnd('\r');
}

/// <summary>
/// Le serveur d'un SMAG-X qui partage sa forge avec un camarade, sur le réseau de la salle (TCP, port 7878 par défaut).
/// Chaque demande porte le code affiché chez celui qui sert : sans lui, la forge ne répond pas. Le travail est à deux :
/// le premier poste qui donne le bon code devient le seul accepté ; un poste qui se trompe de code
/// <see cref="MaxFailures"/> fois est refusé jusqu'à l'arrêt du serveur. Seules les adresses du réseau local sont servies,
/// et les échanges ne sont pas chiffrés : c'est un outil de salle de classe.
/// </summary>
public sealed class ForgeServer(IReadOnlyList<Forge> forges, string code) : IDisposable
{
    public const int DefaultPort = 7878;

    /// <summary>Codes faux acceptés d'un même poste avant de le refuser.</summary>
    public const int MaxFailures = 5;

    /// <summary>Connexions ouvertes en même temps, en tout et par poste (le camarade relit la forge toutes les 4 s).</summary>
    public const int MaxConnections = 16, MaxConnectionsPerAddress = 4;

    /// <summary>Taille maximale d'une demande : un push de TP pèse quelques Ko.</summary>
    public const int MaxRequestBytes = 16 * 1024 * 1024;

    /// <summary>Délai pour recevoir une demande entière, au-delà duquel la connexion est fermée.</summary>
    public static TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    private TcpListener? _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private readonly Dictionary<string, int> _failures = new(StringComparer.Ordinal);
    private readonly HashSet<string> _blocked = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _open = new(StringComparer.Ordinal);
    private int _openTotal;
    private string? _partner;

    public string Code { get; } = code;
    public int Port { get; private set; }

    /// <summary>Un code à donner au camarade : 6 chiffres tirés par un générateur cryptographique.</summary>
    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>Un camarade vient de joindre la forge (son adresse) : désormais, seul son poste est accepté.</summary>
    public event Action<string>? Visited;

    /// <summary>Un poste refusé (son adresse et la raison) : trop de codes faux, ou un autre que le camarade.</summary>
    public event Action<string, ForgeRefusal>? Refused;

    /// <summary>Le poste du camarade, seul accepté ; null tant que personne n'a donné le bon code.</summary>
    public string? Partner { get { lock (_gate) return _partner; } }

    /// <summary>Accepte de nouveau le premier poste qui donnera le bon code (le camarade a changé d'ordinateur ou d'adresse).</summary>
    public void ReleasePartner()
    {
        lock (_gate) _partner = null;
    }

    /// <summary>
    /// Une adresse du réseau de la salle : privée (RFC 1918), partagée (RFC 6598), locale au lien ou la boucle locale.
    /// Le serveur ne répond à aucune autre, même si le poste est joignable depuis Internet.
    /// </summary>
    public static bool IsLocalNetwork(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetworkV6) return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168)
               || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] is >= 64 and <= 127);
    }

    /// <summary>
    /// Écoute sur toutes les adresses du poste (ou seulement <paramref name="bind"/>, la boucle locale pour les tests) ;
    /// si le port demandé est pris, sur un port libre.
    /// </summary>
    public void Start(int port = DefaultPort, IPAddress? bind = null)
    {
        bind ??= IPAddress.Any;
        try
        {
            _listener = new TcpListener(bind, port);
            _listener.Start();
        }
        catch (SocketException)
        {
            _listener = new TcpListener(bind, 0);
            _listener.Start();
        }
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptAsync(_stop.Token);
    }

    private async Task AcceptAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener!.AcceptTcpClientAsync(token); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException) { return; }
            // Hors du réseau local, ou trop de connexions ouvertes : fermée sans rien lire
            if (client.Client.RemoteEndPoint is not IPEndPoint remote || !IsLocalNetwork(remote.Address) || Address(remote) is not { } address || !Enter(address))
            {
                client.Dispose();
                continue;
            }
            _ = Task.Run(async () =>
            {
                try { await HandleAsync(client, address); }
                finally { Leave(address); }
            }, CancellationToken.None);
        }
    }

    private static string? Address(IPEndPoint remote) =>
        (remote.Address.IsIPv4MappedToIPv6 ? remote.Address.MapToIPv4() : remote.Address).ToString();

    private bool Enter(string address)
    {
        lock (_gate)
        {
            if (_openTotal >= MaxConnections || _open.GetValueOrDefault(address) >= MaxConnectionsPerAddress) return false;
            _openTotal++;
            _open[address] = _open.GetValueOrDefault(address) + 1;
            return true;
        }
    }

    private void Leave(string address)
    {
        lock (_gate)
        {
            _openTotal--;
            if (--_open[address] == 0) _open.Remove(address);
        }
    }

    private async Task HandleAsync(TcpClient client, string address)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                await using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                timeout.CancelAfter(RequestTimeout);
                var line = await Wire.ReadLineAsync(stream, MaxRequestBytes, timeout.Token);
                if (line is null) return;
                ForgeResponse response;
                try
                {
                    var request = JsonSerializer.Deserialize<ForgeRequest>(line, Wire.Options) ?? new ForgeRequest();
                    response = Process(request, address);
                }
                // Une demande piégée (objet altéré, identifiant invalide, arbre tronqué) est refusée, sans arrêter le serveur
                catch (Exception e) when (e is not (OutOfMemoryException or StackOverflowException))
                {
                    response = new ForgeResponse { Error = "request-invalid" };
                }
                await writer.WriteLineAsync(JsonSerializer.Serialize(response, Wire.Options));
            }
            catch (Exception e) when (e is IOException or SocketException or InvalidDataException or OperationCanceledException or ObjectDisposedException) { }
        }
    }

    /// <summary>
    /// Le code, comparé en temps constant ; le poste du camarade, épinglé au premier bon code ; les essais de chaque poste,
    /// comptés. Un refus est signalé une fois par poste à celui qui sert.
    /// </summary>
    private ForgeResponse? Admit(ForgeRequest request, string address)
    {
        ForgeRefusal? refusal = null;
        var visited = false;
        lock (_gate)
        {
            if (_blocked.Contains(address)) return new ForgeResponse { Error = "code-blocked" };
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(request.Code ?? ""), Encoding.UTF8.GetBytes(Code)))
            {
                var failures = _failures[address] = _failures.GetValueOrDefault(address) + 1;
                if (failures < MaxFailures) return new ForgeResponse { Error = "code" };
                _blocked.Add(address);
                refusal = ForgeRefusal.Blocked;
            }
            else if (_partner is not null && _partner != address) refusal = ForgeRefusal.Taken;
            else
            {
                visited = _partner is null;
                _partner = address;
                _failures.Remove(address);
            }
        }
        if (visited) Visited?.Invoke(address);
        if (refusal is { } reason)
        {
            Refused?.Invoke(address, reason);
            return new ForgeResponse { Error = reason == ForgeRefusal.Blocked ? "code-blocked" : "code-taken" };
        }
        return null;
    }

    internal ForgeResponse Process(ForgeRequest request, string address = "127.0.0.1")
    {
        if (Admit(request, address) is { } denied) return denied;
        if (request.Op == "hello")
            return new ForgeResponse { Ok = true, Forges = forges.Select(f => new WireForge(f.Host, f.Kind.ToString())).ToList() };
        if (forges.FirstOrDefault(f => f.Host == request.Host) is not { } forge) return new ForgeResponse { Error = "host" };
        switch (request.Op)
        {
            case "ping":
                return new ForgeResponse { Ok = true };
            case "auth":
                return new ForgeResponse { Ok = true, Account = forge.Authenticate(request.Key ?? "") };
            case "keys":
                return new ForgeResponse { Ok = true, Keys = forge.Keys(request.Account ?? "").Select(k => new WireKey(k.Title, k.Label, k.Fingerprint, k.Added)).ToList() };
            case "addkey":
                var refused = forge.AddKey(request.Account ?? "", request.Title ?? "", request.Key ?? "");
                return new ForgeResponse { Ok = refused is null, Error = refused };
            case "delkey":
                forge.RemoveKey(request.Account ?? "", request.Key ?? "");
                return new ForgeResponse { Ok = true };
            case "list":
                return new ForgeResponse
                {
                    Ok = true,
                    Projects = forge.Projects().Select(p => new WireProject(p.Path, p.Branches.Select(b => new WireBranch(b.Branch, b.Short)).ToList())).ToList()
                };
            case "create":
                return new ForgeResponse { Ok = ((IForge)forge).Create(request.Project ?? "") };
            case "open":
                if (forge.Open(request.Project ?? "") is not { } repo) return new ForgeResponse { Error = "missing" };
                return new ForgeResponse
                {
                    Ok = true, Head = repo.HeadRef,
                    Refs = repo.Refs.ToDictionary(r => r.Key, r => r.Value.Hex),
                    Objects = Wire.Objects(repo.Objects)
                };
            case "push":
                var objects = new ObjectStore();
                Wire.Load(objects, request.Objects ?? []);
                var updates = (request.Updates ?? []).Select(u => new RefUpdate(u.Ref, u.Old is null ? null : ObjectId.Parse(u.Old), u.New is null ? null : ObjectId.Parse(u.New))).ToList();
                return new ForgeResponse { Ok = true, Rejected = forge.Push(request.Project ?? "", objects, updates).ToList() };
            case "work":
                return forge.Collaboration(request.Project ?? "") is { } work ? new ForgeResponse { Ok = true, Work = work } : new ForgeResponse { Error = "missing" };
            case "act":
                if (request.Action is not { } action) return new ForgeResponse { Error = "action" };
                var outcome = forge.Act(request.Project ?? "", action);
                return new ForgeResponse { Ok = outcome.Ok, Error = outcome.Error, Number = outcome.Number };
            default:
                return new ForgeResponse { Error = "op" };
        }
    }

    /// <summary>
    /// Les adresses IPv4 du poste sur le réseau (hors boucle locale), à donner au camarade : d'abord celles des cartes
    /// qui ont une passerelle (le réseau de la salle), puis les autres (cartes virtuelles, VPN).
    /// </summary>
    public static IReadOnlyList<string> LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => (Properties: n.GetIPProperties(), Card: n))
            .OrderByDescending(n => n.Properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
            .SelectMany(n => n.Properties.UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
            .Select(a => a.Address.ToString()).Distinct().ToList();

    public void Dispose()
    {
        _stop.Cancel();
        _listener?.Stop();
    }
}

/// <summary>Une forge d'un autre SMAG-X (gitlab.example ou github.example), jointe par le réseau : chaque opération est une demande au serveur.</summary>
public sealed class RemoteForge(string address, int port, string code, string host = "gitlab.example", ForgeKind kind = ForgeKind.GitLab) : IForge
{
    public string Address { get; } = address;
    public int Port { get; } = port;
    public string Host { get; } = host;
    public ForgeKind Kind { get; } = kind;
    public bool Ssh => true;

    public void Ping() => Call(new ForgeRequest { Op = "ping" });

    /// <summary>Première prise de contact : vérifie le code et rend les forges du camarade (une RemoteForge par forge).</summary>
    public static IReadOnlyList<RemoteForge> Connect(string address, int port, string code)
    {
        var response = new RemoteForge(address, port, code).Call(new ForgeRequest { Op = "hello" });
        return (response.Forges ?? [])
            .Select(f => new RemoteForge(address, port, code, f.Host, Enum.TryParse<ForgeKind>(f.Kind, out var k) ? k : ForgeKind.GitLab))
            .ToList();
    }

    /// <summary>Taille maximale d'une réponse : un projet ouvert vient avec tous ses objets.</summary>
    public const int MaxResponseBytes = 64 * 1024 * 1024;

    /// <summary>Délai pour toute la réponse : un faux serveur qui envoie un octet toutes les 14 s ne bloque plus le terminal.</summary>
    public static TimeSpan ResponseTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Délai de connexion, au-delà duquel la forge est « Connection timed out ». Windows met environ 2 s à signaler un
    /// port fermé (il réessaie après le refus), davantage sur un poste chargé : à 4 s, un serveur arrêté passait parfois
    /// pour injoignable. La commande attend hors de l'interface, qui reste utilisable.
    /// </summary>
    public static TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(10);

    private ForgeResponse Call(ForgeRequest request)
    {
        request.Code = code;
        request.Host = Host;
        ForgeResponse response;
        try
        {
            using var client = new TcpClient();
            if (!client.ConnectAsync(Address, Port).Wait(ConnectTimeout) || !client.Connected)
                throw new ForgeUnavailableException($"{Address}:{Port}");
            var stream = client.GetStream();
            using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            writer.WriteLine(JsonSerializer.Serialize(request, Wire.Options));
            var line = Wire.ReadLine(stream, MaxResponseBytes, ResponseTimeout) ?? throw new ForgeUnavailableException($"{Address}:{Port}");
            response = JsonSerializer.Deserialize<ForgeResponse>(line, Wire.Options) ?? throw new ForgeUnavailableException("réponse vide");
        }
        catch (Exception e) when (e is SocketException or IOException or AggregateException or JsonException or InvalidOperationException or InvalidDataException)
        {
            var socket = e as SocketException ?? e.InnerException as SocketException;
            throw new ForgeUnavailableException(e.Message, socket?.SocketErrorCode == SocketError.ConnectionRefused);
        }
        return response.Error switch
        {
            "code" => throw new ForgeRefusedException(),
            "code-blocked" => throw new ForgeRefusedException(ForgeRefusal.Blocked),
            "code-taken" => throw new ForgeRefusedException(ForgeRefusal.Taken),
            "request-invalid" => throw new ForgeUnavailableException("demande refusée par la forge"),
            _ => response
        };
    }

    public Repository? Open(string project)
    {
        var response = Call(new ForgeRequest { Op = "open", Project = project });
        if (!response.Ok) return null;
        var repo = new Repository("/" + project + ".git", bare: true) { HeadRef = response.Head };
        // Une forge piégée (objet altéré, identifiant invalide) se lit comme une forge injoignable, sans planter le poste
        try
        {
            Wire.Load(repo.Objects, response.Objects ?? []);
            foreach (var (name, id) in response.Refs ?? []) repo.Refs[name] = ObjectId.Parse(id);
            // Chaque branche mène à un commit complet, comme le vérifie Git à la réception (fetch, clone)
            if (repo.Refs.Values.Any(id => !Forge.IsComplete(repo.Objects, id))) throw new InvalidDataException("branche incomplète");
        }
        catch (Exception e) when (e is InvalidDataException or FormatException or ArgumentException)
        {
            throw new ForgeUnavailableException("forge illisible : " + e.Message);
        }
        return repo;
    }

    public IReadOnlyList<string> Push(string project, ObjectStore objects, IReadOnlyList<RefUpdate> updates) =>
        Call(new ForgeRequest
        {
            Op = "push", Project = project, Objects = Wire.Objects(objects),
            Updates = updates.Select(u => new WireUpdate(u.Ref, u.Old?.Hex, u.New?.Hex)).ToList()
        }).Rejected ?? [];

    public IReadOnlyList<ProjectInfo> Projects() =>
        (Call(new ForgeRequest { Op = "list" }).Projects ?? [])
        .Select(p => new ProjectInfo(p.Path, p.Branches.Select(b => (b.Name, b.Short)).ToList())).ToList();

    public bool Create(string project) => Call(new ForgeRequest { Op = "create", Project = project }).Ok;

    public string NewBranchMessage(RemoteUrl url, string branch) => Forge.BranchMessage(Kind, Host, url, branch);

    /// <summary>Le SMAG-X du camarade peut être plus ancien : il ne connaît pas la demande, et le projet n'a alors ni issue ni protection.</summary>
    public ForgeCollaboration? Collaboration(string project)
    {
        try { return Call(new ForgeRequest { Op = "work", Project = project }).Work?.Checked(); }
        catch (InvalidDataException e) { throw new ForgeUnavailableException("forge illisible : " + e.Message); }
    }

    public ForgeOutcome Act(string project, ForgeAction action)
    {
        var response = Call(new ForgeRequest { Op = "act", Project = project, Action = action });
        return new ForgeOutcome(response.Ok ? null : response.Error ?? "refused", response.Number ?? 0);
    }

    public string? Authenticate(string publicKey) => Call(new ForgeRequest { Op = "auth", Key = publicKey }).Account;

    public IReadOnlyList<ForgeKey> Keys(string account) =>
        (Call(new ForgeRequest { Op = "keys", Account = account }).Keys ?? []).Select(k => new ForgeKey(k.Title, k.Label, k.Fingerprint, k.Added)).ToList();

    public string? AddKey(string account, string title, string publicKey)
    {
        var response = Call(new ForgeRequest { Op = "addkey", Account = account, Title = title, Key = publicKey });
        return response.Ok ? null : response.Error ?? "invalid";
    }

    public void RemoveKey(string account, string fingerprint) => Call(new ForgeRequest { Op = "delkey", Account = account, Key = fingerprint });
}
