using System.Text;

namespace SMAGX.Git;

/// <summary>Un côté d'une différence : chemin, mode, identifiant du contenu (null : pas encore haché) et contenu.</summary>
public sealed record DiffFile(string Path, string Mode, ObjectId Id, byte[] Data);

/// <summary>
/// L'affichage des différences comme « git diff » dans un terminal : en-têtes en gras, morceaux en cyan, lignes
/// supprimées en rouge, ajoutées en vert (avec les erreurs de blancs sur fond rouge), diff combiné pendant un conflit
/// ou pour une fusion (« diff --cc »), diffstat.
/// </summary>
public static class DiffOutput
{
    private static readonly ObjectId Zero = new(new string('0', 40));

    /// <summary>Le contenu d'un dépôt ou d'un index sous forme de côtés de différence.</summary>
    public static Dictionary<string, DiffFile> Of(Repository repo, IEnumerable<(string Path, string Mode, ObjectId Id)> files) =>
        files.ToDictionary(f => f.Path, f => new DiffFile(f.Path, f.Mode, f.Id, repo.Objects.Get<Blob>(f.Id).Data), StringComparer.Ordinal);

    public static Dictionary<string, DiffFile> Of(Repository repo, Dictionary<string, TreeEntry> files) =>
        Of(repo, files.Select(f => (f.Key, f.Value.Mode, f.Value.Id)));

    /// <summary>
    /// Les fichiers changés entre deux états, dans l'ordre de Git : par chemin, un renommage exact rangé à son nouveau
    /// chemin (diff.renames, comme « git status »).
    /// </summary>
    public static List<(DiffFile? Old, DiffFile? New)> Pairs(Dictionary<string, DiffFile> before, Dictionary<string, DiffFile> after)
    {
        var renamed = Renames.Exact(
            before.Where(e => !after.ContainsKey(e.Key)).Select(e => (e.Key, e.Value.Id)),
            after.Where(e => !before.ContainsKey(e.Key)).Select(e => (e.Key, e.Value.Id)));
        var renamedFrom = renamed.Select(r => r.From).ToHashSet(StringComparer.Ordinal);
        var renamedTo = renamed.ToDictionary(r => r.To, r => r.From, StringComparer.Ordinal);
        var pairs = new List<(DiffFile?, DiffFile?)>();
        foreach (var path in before.Keys.Union(after.Keys).Order(StringComparer.Ordinal))
        {
            if (renamedFrom.Contains(path)) continue;
            var a = renamedTo.TryGetValue(path, out var from) ? before[from] : before.GetValueOrDefault(path);
            var b = after.GetValueOrDefault(path);
            if (a is not null && b is not null && from is null && a.Id.Equals(b.Id) && a.Mode == b.Mode) continue;
            pairs.Add((a, b));
        }
        return pairs;
    }

    /// <summary>Le patch de tous les fichiers changés.</summary>
    public static string Patches(IEnumerable<(DiffFile? Old, DiffFile? New)> pairs) =>
        string.Concat(pairs.Select(p => Patch(p.Old, p.New)));

    private static string Meta(string text) => Ansi.Paint(Ansi.Bold, text) + "\n";

    /// <summary>Le patch d'un fichier : « diff --git », mode, renommage, index, puis les morceaux.</summary>
    public static string Patch(DiffFile? a, DiffFile? b)
    {
        var oldPath = (a ?? b)!.Path;
        var newPath = (b ?? a)!.Path;
        var text = new StringBuilder();
        text.Append(Meta($"diff --git a/{oldPath} b/{newPath}"));
        var renamed = a is not null && b is not null && a.Path != b.Path;
        if (a is null) text.Append(Meta($"new file mode {b!.Mode}"));
        else if (b is null) text.Append(Meta($"deleted file mode {a.Mode}"));
        else if (a.Mode != b.Mode)
        {
            text.Append(Meta($"old mode {a.Mode}"));
            text.Append(Meta($"new mode {b.Mode}"));
        }
        if (renamed)
        {
            text.Append(Meta(a!.Id.Equals(b!.Id) ? "similarity index 100%" : "dissimilarity index 0%"));
            text.Append(Meta($"rename from {a.Path}"));
            text.Append(Meta($"rename to {b.Path}"));
        }
        var sameContent = a is not null && b is not null && a.Id.Equals(b.Id);
        if (sameContent) return text.ToString();
        var mode = a is not null && b is not null && a.Mode == b.Mode ? " " + a.Mode : "";
        text.Append(Meta($"index {(a?.Id ?? Zero).Short}..{(b?.Id ?? Zero).Short}{mode}"));
        var before = a?.Data ?? [];
        var after = b?.Data ?? [];
        if (IsBinary(before) || IsBinary(after))
        {
            text.Append($"Binary files {(a is null ? "/dev/null" : "a/" + oldPath)} and {(b is null ? "/dev/null" : "b/" + newPath)} differ\n");
            return text.ToString();
        }
        text.Append(Meta(a is null ? "--- /dev/null" : $"--- a/{oldPath}"));
        text.Append(Meta(b is null ? "+++ /dev/null" : $"+++ b/{newPath}"));
        text.Append(Hunks(TextLines.Of(before), TextLines.Of(after)));
        return text.ToString();
    }

    /// <summary>Comme Git (buffer_is_binary) : un octet nul dans les 8000 premiers octets.</summary>
    public static bool IsBinary(byte[] data) => Array.IndexOf(data, (byte)0, 0, Math.Min(data.Length, 8000)) >= 0;

    /// <summary>Les morceaux colorés d'un patch unifié.</summary>
    private static string Hunks(TextLines a, TextLines b)
    {
        var text = new StringBuilder();
        // blank-at-eof : les lignes vides ajoutées en fin de fichier sont signalées en entier (check_blank_at_eof de Git)
        int blankPre = 0, blankPost = 0;
        var trailingA = TrailingBlank(a);
        var trailingB = TrailingBlank(b);
        if (trailingB > trailingA)
        {
            blankPre = a.Lines.Count - trailingA + 1;
            blankPost = b.Lines.Count - trailingB + 1;
        }
        foreach (var hunk in Xdiff.Hunks(a, b))
        {
            text.Append(Ansi.Paint(Ansi.Cyan, Xdiff.Header(hunk)));
            if (hunk.Function is { } function) text.Append(' ').Append(Ansi.Reset).Append(function).Append(Ansi.Reset);
            text.Append('\n');
            var pre = hunk.Count1 == 0 ? hunk.Start1 - 1 : hunk.Start1;
            var post = hunk.Count2 == 0 ? hunk.Start2 - 1 : hunk.Start2;
            foreach (var (sign, line) in hunk.Lines)
            {
                switch (sign)
                {
                    case ' ':
                        pre++;
                        post++;
                        text.Append(' ').Append(line).Append(Ansi.Reset).Append('\n');
                        break;
                    case '-':
                        pre++;
                        text.Append(Ansi.Red).Append('-').Append(line).Append(Ansi.Reset).Append('\n');
                        break;
                    case '+':
                        post++;
                        if (blankPre > 0 && blankPre <= pre && blankPost <= post && line.All(IsSpace))
                            text.Append(Ansi.RedBackground).Append('+').Append(line).Append(Ansi.Reset).Append('\n');
                        else
                            text.Append(Ansi.Green).Append('+').Append(Ansi.Reset).Append(Whitespace(line)).Append('\n');
                        break;
                    default:
                        text.Append('\\').Append(line).Append(Ansi.Reset).Append('\n');
                        break;
                }
            }
        }
        return text.ToString();
    }

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\r' or '\v' or '\f';

    /// <summary>Les lignes blanches en fin de fichier (count_trailing_blank de Git : la première ligne ne compte jamais).</summary>
    private static int TrailingBlank(TextLines t)
    {
        var count = 0;
        for (var i = t.Lines.Count - 1; i > 0; i--)
        {
            if (!t.Lines[i].All(IsSpace)) break;
            count++;
        }
        return count;
    }

    /// <summary>
    /// Une ligne ajoutée comme ws_check_emit de Git : l'indentation qui précède une tabulation sans couleur (espaces
    /// avant une tabulation sur fond rouge), le texte en vert, les blancs de fin sur fond rouge.
    /// </summary>
    private static string Whitespace(string line)
    {
        var text = new StringBuilder();
        var trailing = line.Length;
        while (trailing > 0 && IsSpace(line[trailing - 1])) trailing--;
        var written = 0;
        for (var i = 0; i < trailing; i++)
        {
            if (line[i] == ' ') continue;
            if (line[i] != '\t') break;
            if (written < i)
            {
                text.Append(Ansi.RedBackground).Append(line, written, i - written).Append(Ansi.Reset).Append('\t');
            }
            else text.Append(line, written, i - written + 1);
            written = i + 1;
        }
        if (trailing - written > 0) text.Append(Ansi.Green).Append(line, written, trailing - written).Append(Ansi.Reset);
        if (trailing != line.Length) text.Append(Ansi.RedBackground).Append(line, trailing, line.Length - trailing).Append(Ansi.Reset);
        return text.ToString();
    }

    // ── Diffstat ───────────────────────────────────────────────────────────

    /// <summary>« a.txt | 3 ++- » pour chaque fichier, barres réduites pour tenir sur 80 colonnes, puis le résumé.</summary>
    public static string Stat(IReadOnlyList<(DiffFile? Old, DiffFile? New)> pairs, bool modes = false)
    {
        if (pairs.Count == 0) return "";
        var files = new List<(string Path, int Insertions, int Deletions, bool Binary, long Before, long After)>();
        foreach (var (a, b) in pairs)
        {
            var path = a is not null && b is not null && a.Path != b.Path ? Renames.Pretty(a.Path, b.Path) : (b ?? a)!.Path;
            var before = a?.Data;
            var after = b?.Data;
            if (before is not null && IsBinary(before) || after is not null && IsBinary(after))
            {
                files.Add((path, 0, 0, true, before?.Length ?? 0, after?.Length ?? 0));
                continue;
            }
            var (i, d) = a is not null && b is not null && a.Id.Equals(b.Id) ? (0, 0) : LineDiff.Count(before, after);
            files.Add((path, i, d, false, 0, 0));
        }
        const int width = 80;
        var maxChange = files.Max(f => f.Insertions + f.Deletions);
        var numberWidth = Math.Max(files.Any(f => f.Binary) ? 3 : 1, maxChange.ToString().Length);
        var nameWidth = files.Max(f => f.Path.Length);
        var graphWidth = maxChange;
        if (nameWidth + numberWidth + 6 + graphWidth > width)
        {
            if (graphWidth > width * 3 / 8 - numberWidth - 6)
                graphWidth = Math.Max(6, width * 3 / 8 - numberWidth - 6);
            if (nameWidth > width - numberWidth - 6 - graphWidth)
                nameWidth = width - numberWidth - 6 - graphWidth;
        }
        var text = new StringBuilder();
        foreach (var (path, ins, del, binary, sizeBefore, sizeAfter) in files)
        {
            var name = path.Length > nameWidth ? "..." + path[^(nameWidth - 3)..] : path;
            text.Append(' ').Append(name.PadRight(nameWidth)).Append(" | ");
            if (binary)
            {
                text.Append("Bin".PadLeft(numberWidth)).Append(' ')
                    .Append(Ansi.Paint(Ansi.Red, sizeBefore.ToString())).Append(" -> ").Append(Ansi.Paint(Ansi.Green, sizeAfter.ToString())).Append(" bytes\n");
                continue;
            }
            int add = ins, rem = del;
            if (graphWidth < maxChange)
            {
                var total = Scale(ins + del, graphWidth, maxChange);
                if (total < 2 && ins > 0 && del > 0) total = 2;
                if (ins < del) { add = Scale(ins, graphWidth, maxChange); rem = total - add; }
                else { rem = Scale(del, graphWidth, maxChange); add = total - rem; }
            }
            text.Append((ins + del).ToString().PadLeft(numberWidth));
            if (add + rem > 0)
            {
                text.Append(' ');
                if (add > 0) text.Append(Ansi.Paint(Ansi.Green, new string('+', add)));
                if (rem > 0) text.Append(Ansi.Paint(Ansi.Red, new string('-', rem)));
            }
            text.Append('\n');
        }
        text.Append(GitCli.SummaryLine(files.Count, files.Sum(f => f.Insertions), files.Sum(f => f.Deletions)));
        if (modes) text.Append(ModeLines(pairs));
        return text.ToString();
    }

    private static int Scale(int value, int width, int max) => value == 0 ? 0 : 1 + value * (width - 1) / max;

    /// <summary>« create mode », « delete mode » et « rename … (100%) », dans l'ordre des chemins.</summary>
    public static string ModeLines(IEnumerable<(DiffFile? Old, DiffFile? New)> pairs)
    {
        var lines = new List<(string Key, string Line)>();
        foreach (var (a, b) in pairs)
        {
            if (a is null) lines.Add((b!.Path, $" create mode {b.Mode} {b.Path}\n"));
            else if (b is null) lines.Add((a.Path, $" delete mode {a.Mode} {a.Path}\n"));
            else if (a.Path != b.Path) lines.Add((b.Path, $" rename {Renames.Pretty(a.Path, b.Path)} (100%)\n"));
        }
        return string.Concat(lines.OrderBy(l => l.Key, StringComparer.Ordinal).Select(l => l.Line));
    }

    // ── Diff combiné (« diff --cc ») ───────────────────────────────────────

    private sealed class Lost(string text, ulong map)
    {
        public string Text { get; } = text;
        public ulong Map { get; set; } = map;
    }

    /// <summary>
    /// Le diff combiné d'un fichier contre plusieurs parents (combine-diff.c de Git, mode dense) : une colonne par parent,
    /// « + » pour une ligne absente de ce parent, « - » pour une ligne de ce parent absente du résultat. Vide si,
    /// en mode dense, chaque morceau reprend simplement l'un des parents.
    /// </summary>
    public static string Combined(string path, IReadOnlyList<DiffFile?> parents, DiffFile result, bool worktree)
    {
        var res = TextLines.Of(result.Data);
        var cnt = res.Lines.Count;
        var n = parents.Count;
        var flag = new ulong[cnt + 2];
        var lost = new List<Lost>?[cnt + 2];
        var pLno = new int[cnt + 2, n];
        for (var p = 0; p < n; p++)
        {
            var parent = TextLines.Of(parents[p]?.Data ?? []);
            var plost = new List<Lost>?[cnt + 2];
            var nmask = 1UL << p;
            foreach (var change in Xdiff.Diff(parent.Keys, res.Keys))
            {
                for (var k = 0; k < change.Chg1; k++)
                    (plost[change.I2] ??= []).Add(new Lost(parent.Lines[change.I1 + k], nmask));
                for (var k = 0; k < change.Chg2; k++) flag[change.I2 + k] |= nmask;
            }
            var lno = 0;
            for (var pl = 1; ; lno++)
            {
                pLno[lno, p] = pl;
                if (lno > cnt) break;
                if (plost[lno] is { } fresh) lost[lno] = Coalesce(lost[lno], fresh, p);
                foreach (var ll in lost[lno] ?? []) if ((ll.Map & nmask) != 0) pl++;
                if (lno < cnt && (flag[lno] & nmask) == 0) pl++;
            }
        }

        var allMask = (1UL << n) - 1;
        var mark = 1UL << n;
        var noPreDelete = 2UL << n;
        if (!MakeHunks(flag, lost, cnt, allMask, mark, noPreDelete)) return "";

        var text = new StringBuilder();
        text.Append(Meta($"diff --cc {path}"));
        text.Append(Ansi.Bold).Append("index ").Append(string.Join(',', parents.Select(p => (p?.Id ?? Zero).Short)))
            .Append("..").Append((worktree ? Zero : result.Id).Short).Append(Ansi.Reset).Append('\n');
        text.Append(Meta($"--- a/{path}"));
        text.Append(Meta($"+++ b/{path}"));
        var line = 0;
        while (true)
        {
            string? comment = null;
            while (line <= cnt && (flag[line] & mark) == 0)
            {
                if (line < cnt && res.Lines[line] is { Length: > 0 } l && (char.IsAsciiLetter(l[0]) || l[0] is '_' or '$')) comment = l;
                line++;
            }
            if (cnt < line) break;
            var end = line + 1;
            while (end <= cnt && (flag[end] & mark) != 0) end++;
            var rlines = end - line;
            if (cnt < end) rlines--;
            text.Append(Ansi.Cyan).Append(new string('@', n + 1));
            for (var p = 0; p < n; p++) text.Append($" -{pLno[line, p]},{pLno[end, p] - pLno[line, p]}");
            text.Append($" +{line + 1},{rlines} ").Append(new string('@', n + 1));
            if (comment is not null)
            {
                // Comme dump_sline : 40 octets au plus, et le dernier caractère non blanc n'est pas écrit
                var bytes = Encoding.UTF8.GetBytes(comment);
                var commentEnd = 0;
                for (var i = 0; i < 40 && i < bytes.Length; i++)
                    if (!(bytes[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\v' or (byte)'\f')) commentEnd = i;
                if (commentEnd > 0) text.Append(Ansi.Reset).Append(' ').Append(Ansi.Reset).Append(Encoding.UTF8.GetString(bytes, 0, commentEnd));
            }
            text.Append(Ansi.Reset).Append('\n');
            while (line < end)
            {
                var current = line++;
                if ((flag[current] & noPreDelete) == 0)
                    foreach (var ll in lost[current] ?? [])
                    {
                        text.Append(Ansi.Red);
                        for (var p = 0; p < n; p++) text.Append((ll.Map & (1UL << p)) != 0 ? '-' : ' ');
                        text.Append(ll.Text).Append(Ansi.Reset).Append('\n');
                    }
                if (cnt < line) break;
                if ((flag[current] & (mark - 1)) != 0) text.Append(Ansi.Green);
                for (var p = 0; p < n; p++) text.Append((flag[current] & (1UL << p)) != 0 ? '+' : ' ');
                text.Append(res.Lines[current]).Append(Ansi.Reset).Append('\n');
            }
        }
        return text.ToString();
    }

    /// <summary>Réunit les lignes perdues d'un nouveau parent à celles déjà relevées (plus longue sous-suite commune), comme coalesce_lines.</summary>
    private static List<Lost> Coalesce(List<Lost>? @base, List<Lost> fresh, int parent)
    {
        if (@base is null || @base.Count == 0) return fresh;
        int nb = @base.Count, nn = fresh.Count;
        var lcs = new int[nb + 1, nn + 1];
        var dir = new byte[nb + 1, nn + 1]; // 0 : base, 1 : nouveau, 2 : identiques
        for (var j = 1; j <= nn; j++) dir[0, j] = 1;
        for (var i = 1; i <= nb; i++)
            for (var j = 1; j <= nn; j++)
            {
                if (@base[i - 1].Text == fresh[j - 1].Text) { lcs[i, j] = lcs[i - 1, j - 1] + 1; dir[i, j] = 2; }
                else if (lcs[i, j - 1] >= lcs[i - 1, j]) { lcs[i, j] = lcs[i, j - 1]; dir[i, j] = 1; }
                else { lcs[i, j] = lcs[i - 1, j]; dir[i, j] = 0; }
            }
        var result = new List<Lost>(@base);
        int bi = nb, ni = nn;
        while (bi != 0 || ni != 0)
        {
            switch (dir[bi, ni])
            {
                case 2:
                    @base[bi - 1].Map |= 1UL << parent;
                    bi--; ni--;
                    break;
                case 1:
                    result.Insert(bi, fresh[ni - 1]);
                    ni--;
                    break;
                default:
                    bi--;
                    break;
            }
        }
        return result;
    }

    /// <summary>make_hunks et give_context de Git : les lignes intéressantes, filtrées en mode dense, avec 3 lignes de contexte.</summary>
    private static bool MakeHunks(ulong[] flag, List<Lost>?[] lost, int cnt, ulong allMask, ulong mark, ulong noPreDelete)
    {
        const int context = 3;
        for (var i = 0; i <= cnt; i++)
        {
            if ((flag[i] & allMask) != 0 || lost[i] is { Count: > 0 }) flag[i] |= mark;
            else flag[i] &= ~mark;
        }
        int FindNext(int i, bool uninteresting)
        {
            while (i <= cnt)
                if (uninteresting ? (flag[i] & mark) == 0 : (flag[i] & mark) != 0) return i;
                else i++;
            return i;
        }
        int AdjustTail(int begin, int i) => begin + 1 <= i && (flag[i - 1] & allMask) == 0 ? i - 1 : i;

        // Mode dense : un morceau qui ne diffère que d'un parent (ou pareil de tous sauf un) n'est pas montré
        var at = 0;
        while (at <= cnt)
        {
            while (at <= cnt && (flag[at] & mark) == 0) at++;
            if (cnt < at) break;
            var begin = at;
            int j;
            for (j = at + 1; j <= cnt; j++)
            {
                if ((flag[j] & mark) != 0) continue;
                var la = AdjustTail(begin, j);
                la = la + context < cnt + 1 ? la + context : cnt + 1;
                var contin = false;
                while (la > 0 && j <= --la)
                    if ((flag[la] & mark) != 0) { contin = true; break; }
                if (!contin) break;
                j = la;
            }
            var end = j;
            ulong same = 0;
            var interesting = false;
            for (j = at; j < end && !interesting; j++)
            {
                var diff = flag[j] & allMask;
                if (diff != 0)
                {
                    if (same == 0) same = diff;
                    else if (same != diff) { interesting = true; break; }
                }
                foreach (var ll in lost[j] ?? [])
                {
                    if (interesting) break;
                    if (same == 0) same = ll.Map;
                    else if (same != ll.Map) interesting = true;
                }
            }
            if (!interesting && same != allMask)
                for (j = begin; j < end; j++) flag[j] &= ~mark;
            at = end;
        }

        // give_context
        var k0 = FindNext(0, false);
        if (cnt < k0) return false;
        var i0 = k0;
        while (i0 <= cnt)
        {
            var j = context < i0 ? i0 - context : 0;
            while (j < i0)
            {
                if ((flag[j] & mark) == 0) flag[j] |= noPreDelete;
                flag[j++] |= mark;
            }
            while (true)
            {
                j = FindNext(i0, true);
                if (cnt < j) return true;
                var k = FindNext(j, false);
                j = AdjustTail(i0, j);
                if (k < j + context)
                {
                    while (j < k) flag[j++] |= mark;
                    i0 = k;
                    continue;
                }
                i0 = k;
                k = j + context < cnt + 1 ? j + context : cnt + 1;
                while (j < k) flag[j++] |= mark;
                break;
            }
        }
        return true;
    }
}
