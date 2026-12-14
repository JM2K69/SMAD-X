using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SMADX.Services.Updates
{
    /// <summary>La dernière release de la suite : sa version, sa page, ses notes et l'archive de ce poste.</summary>
    /// <param name="Notes">Les notes de version (Markdown), vides quand elles n'ont pas pu être lues.</param>
    /// <param name="ArchiveSize">La taille annoncée de l'archive, ou 0 si elle n'est pas connue.</param>
    public sealed record ReleaseInfo(Version Version, string Tag, Uri Page, string Notes, Uri Archive, long ArchiveSize, Uri Checksums)
    {
        /// <summary>
        /// La release d'un tag, sans l'API : les adresses de téléchargement de GitHub suivent toujours le même modèle
        /// (…/releases/download/&lt;tag&gt;/&lt;fichier&gt;).
        /// </summary>
        public static ReleaseInfo? FromTag(string tag, SuitePlatform platform)
        {
            if (SuitePlatform.ParseVersion(tag) is not { } version) return null;
            var root = $"https://github.com/{SuitePlatform.Repository}/releases";
            var escaped = Uri.EscapeDataString(tag);
            return new ReleaseInfo(version, tag, new Uri($"{root}/tag/{escaped}"), "",
                new Uri($"{root}/download/{escaped}/{platform.ArchiveName}"), 0,
                new Uri($"{root}/download/{escaped}/{SuitePlatform.ChecksumsName}"));
        }
    }

    /// <summary>
    /// Lit la dernière release de la suite sur GitHub. L'API (api.github.com) donne la version, les notes et la taille de
    /// l'archive ; sans compte, elle limite chaque adresse IP à 60 demandes par heure, ce qu'une salle de classe derrière
    /// une seule adresse peut atteindre. Refusée (403, 429), la vérification lit alors la page « latest » de la release,
    /// qui redirige vers celle du dernier tag.
    /// </summary>
    public sealed class UpdateChecker
    {
        public static readonly Uri ApiLatest = new($"https://api.github.com/repos/{SuitePlatform.Repository}/releases/latest");
        public static readonly Uri PageLatest = new($"https://github.com/{SuitePlatform.Repository}/releases/latest");

        private readonly HttpClient _http;
        private readonly SuitePlatform _platform;

        public UpdateChecker(HttpClient http, SuitePlatform platform)
        {
            _http = http;
            _platform = platform;
        }

        /// <summary>Un client HTTP pour la mise à jour : un nom de logiciel générique, rien qui désigne le poste ou l'élève.</summary>
        public static HttpClient CreateClient(TimeSpan? timeout = null)
        {
            var http = new HttpClient { Timeout = timeout ?? TimeSpan.FromSeconds(20) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"SMA-X-updater/{SuitePlatform.CurrentVersion}");
            return http;
        }

        /// <returns>La dernière release, ou null si elle n'a pas pu être lue (pas de réseau, réponse inattendue).</returns>
        public async Task<ReleaseInfo?> LatestAsync(CancellationToken cancellation = default)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, ApiLatest);
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
                request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
                using var response = await _http.SendAsync(request, cancellation).ConfigureAwait(false);
                if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                    return await FromLatestPageAsync(cancellation).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return null;
                var json = await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);
                return Parse(json, _platform);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException
                                          && !cancellation.IsCancellationRequested)
            {
                return null;
            }
        }

        /// <summary>
        /// La réponse de l'API « releases/latest » : le tag (vX.Y.Z), la page, les notes et l'archive de ce poste.
        /// Null si le tag n'est pas une version, si la release n'a pas l'archive de ce poste ou ses empreintes.
        /// </summary>
        public static ReleaseInfo? Parse(string json, SuitePlatform platform)
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) return null;
            if (root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True) return null;
            var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
            if (tag is null || SuitePlatform.ParseVersion(tag) is not { } version) return null;
            var page = root.TryGetProperty("html_url", out var h) && Uri.TryCreate(h.GetString(), UriKind.Absolute, out var p) && IsGitHub(p)
                ? p
                : new Uri($"https://github.com/{SuitePlatform.Repository}/releases/tag/{Uri.EscapeDataString(tag)}");
            var notes = root.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
            (Uri Url, long Size)? Asset(string name)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    if (!asset.TryGetProperty("name", out var n) || n.GetString() != name) continue;
                    if (!asset.TryGetProperty("browser_download_url", out var u) || !Uri.TryCreate(u.GetString(), UriKind.Absolute, out var url) || !IsGitHub(url))
                        return null;
                    var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var length) ? length : 0;
                    return (url, size);
                }
                return null;
            }
            if (Asset(platform.ArchiveName) is not var (archive, archiveSize)) return null;
            if (Asset(SuitePlatform.ChecksumsName) is not var (checksums, _)) return null;
            return new ReleaseInfo(version, tag, page, notes, archive, archiveSize, checksums);
        }

        /// <summary>Seules les adresses https de github.com sont suivies : un téléchargement ne part jamais ailleurs.</summary>
        public static bool IsGitHub(Uri uri) =>
            uri.Scheme == Uri.UriSchemeHttps && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase);

        /// <summary>La page « releases/latest » redirige vers « releases/tag/vX.Y.Z » : le tag se lit dans l'adresse finale.</summary>
        private async Task<ReleaseInfo?> FromLatestPageAsync(CancellationToken cancellation)
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, PageLatest);
            using var response = await _http.SendAsync(request, cancellation).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.RequestMessage?.RequestUri is not { } final || !IsGitHub(final)) return null;
            var segments = final.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var at = Array.IndexOf(segments, "tag");
            return at >= 0 && at + 1 < segments.Length ? ReleaseInfo.FromTag(Uri.UnescapeDataString(segments[at + 1]), _platform) : null;
        }
    }
}
