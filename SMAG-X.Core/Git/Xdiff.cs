using System.Text;

namespace SMAGX.Git;

/// <summary>Un changement entre deux textes : Chg1 lignes de A à partir de I1 remplacées par Chg2 lignes de B à partir de I2 (comptées depuis 0).</summary>
public readonly record struct DiffChange(int I1, int Chg1, int I2, int Chg2);

/// <summary>
/// La différence ligne à ligne de Git (xdiff, algorithme de Myers par défaut), portée fidèlement pour donner les mêmes
/// morceaux que lui : bouts communs retirés, lignes sans correspondance écartées (xdl_cleanup_records), Myers en
/// divisant (xdl_split, heuristiques comprises), puis groupes de changements glissés comme xdl_change_compact, avec
/// l'heuristique d'indentation que « git diff » applique par défaut (diff.indentHeuristic).
/// </summary>
public static class Xdiff
{
    private const int MaxEqLimit = 1024;
    private const int SimScanWindow = 100;
    private const int KpDisRun = 4;
    private const int SnakeCount = 20;
    private const int HeurMinCost = 256;
    private const int MaxCostMin = 256;
    private const int KHeur = 4;
    private const int MaxIndent = 200;
    private const int MaxBlanks = 20;
    private const int IndentHeuristicMaxSliding = 100;

    /// <summary>Les changements entre deux listes de lignes (les clés de TextLines : la dernière ligne sans fin de ligne en diffère).</summary>
    public static List<DiffChange> Diff(IReadOnlyList<string> a, IReadOnlyList<string> b, bool indentHeuristic = true)
    {
        var classes = new Dictionary<string, int>(StringComparer.Ordinal);
        var len1 = new List<int>();
        var len2 = new List<int>();
        int Classify(string line, bool first)
        {
            if (!classes.TryGetValue(line, out var id))
            {
                id = classes.Count;
                classes[line] = id;
                len1.Add(0);
                len2.Add(0);
            }
            if (first) len1[id]++; else len2[id]++;
            return id;
        }
        var ha1 = a.Select(l => Classify(l, true)).ToArray();
        var ha2 = b.Select(l => Classify(l, false)).ToArray();
        int n1 = ha1.Length, n2 = ha2.Length;
        // rchg[k + 1] : la ligne k a changé ; rchg[0] et rchg[n + 1] servent de sentinelles
        var rchg1 = new bool[n1 + 2];
        var rchg2 = new bool[n2 + 2];

        // xdl_trim_ends : début et fin communs
        int i, lim = Math.Min(n1, n2);
        for (i = 0; i < lim; i++) if (ha1[i] != ha2[i]) break;
        var dstart = i;
        lim -= i;
        for (i = 0; i < lim; i++) if (ha1[n1 - 1 - i] != ha2[n2 - 1 - i]) break;
        int dend1 = n1 - i - 1, dend2 = n2 - i - 1;

        // xdl_cleanup_records : une ligne absente de l'autre texte a changé, sans passer par Myers
        var dis1 = new byte[n1 + 1];
        var dis2 = new byte[n2 + 1];
        var mlim = Math.Min(BogoSqrt(n1), MaxEqLimit);
        for (i = dstart; i <= dend1; i++)
        {
            var nm = len2[ha1[i]];
            dis1[i] = (byte)(nm == 0 ? 0 : nm >= mlim ? 2 : 1);
        }
        mlim = Math.Min(BogoSqrt(n2), MaxEqLimit);
        for (i = dstart; i <= dend2; i++)
        {
            var nm = len1[ha2[i]];
            dis2[i] = (byte)(nm == 0 ? 0 : nm >= mlim ? 2 : 1);
        }
        var (rindex1, rha1) = Reduce(ha1, dis1, dstart, dend1, rchg1);
        var (rindex2, rha2) = Reduce(ha2, dis2, dstart, dend2, rchg2);

        var ndiags = rha1.Length + rha2.Length + 3;
        var kvdf = new long[ndiags + 2];
        var kvdb = new long[ndiags + 2];
        var env = new Env(rha1, rha2, rindex1, rindex2, rchg1, rchg2, kvdf, kvdb, rha2.Length + 1, Math.Max(BogoSqrt(ndiags), MaxCostMin));
        RecsCmp(env, 0, rha1.Length, 0, rha2.Length, needMin: false);

        Compact(ha1, rchg1, ha2, rchg2, indentHeuristic, a);
        Compact(ha2, rchg2, ha1, rchg1, indentHeuristic, b);
        return BuildScript(rchg1, n1, rchg2, n2);
    }

    private static int BogoSqrt(int n)
    {
        var i = 1;
        for (; n > 0; n >>= 2) i <<= 1;
        return i;
    }

    private static (int[] Index, int[] Hashes) Reduce(int[] ha, byte[] dis, int start, int end, bool[] rchg)
    {
        var index = new List<int>();
        var hashes = new List<int>();
        for (var i = start; i <= end; i++)
        {
            if (dis[i] == 1 || dis[i] == 2 && !CleanMatch(dis, i, start, end))
            {
                index.Add(i);
                hashes.Add(ha[i]);
            }
            else rchg[i + 1] = true;
        }
        return (index.ToArray(), hashes.ToArray());
    }

    /// <summary>xdl_clean_mmatch : une ligne répétée au milieu de lignes sans correspondance est écartée aussi.</summary>
    private static bool CleanMatch(byte[] dis, int i, int s, int e)
    {
        if (i - s > SimScanWindow) s = i - SimScanWindow;
        if (e - i > SimScanWindow) e = i + SimScanWindow;
        int r, rdis0 = 0, rpdis0 = 1;
        for (r = 1; i - r >= s; r++)
        {
            if (dis[i - r] == 0) rdis0++;
            else if (dis[i - r] == 2) rpdis0++;
            else break;
        }
        if (rdis0 == 0) return false;
        int rdis1 = 0, rpdis1 = 1;
        for (r = 1; i + r <= e; r++)
        {
            if (dis[i + r] == 0) rdis1++;
            else if (dis[i + r] == 2) rpdis1++;
            else break;
        }
        if (rdis1 == 0) return false;
        rdis1 += rdis0;
        rpdis1 += rpdis0;
        return rpdis1 * KpDisRun < rpdis1 + rdis1;
    }

    private sealed record Env(int[] Ha1, int[] Ha2, int[] Rindex1, int[] Rindex2, bool[] Rchg1, bool[] Rchg2, long[] Kvdf, long[] Kvdb, int Offset, int MxCost);

    private static void RecsCmp(Env env, int off1, int lim1, int off2, int lim2, bool needMin)
    {
        var ha1 = env.Ha1;
        var ha2 = env.Ha2;
        for (; off1 < lim1 && off2 < lim2 && ha1[off1] == ha2[off2]; off1++, off2++) { }
        for (; off1 < lim1 && off2 < lim2 && ha1[lim1 - 1] == ha2[lim2 - 1]; lim1--, lim2--) { }
        if (off1 == lim1)
        {
            for (; off2 < lim2; off2++) env.Rchg2[env.Rindex2[off2] + 1] = true;
        }
        else if (off2 == lim2)
        {
            for (; off1 < lim1; off1++) env.Rchg1[env.Rindex1[off1] + 1] = true;
        }
        else
        {
            var (s1, s2, minLo, minHi) = Split(env, off1, lim1, off2, lim2, needMin);
            RecsCmp(env, off1, s1, off2, s2, minLo);
            RecsCmp(env, s1, lim1, s2, lim2, minHi);
        }
    }

    /// <summary>xdl_split : le milieu du plus court chemin, cherché depuis les deux bouts (avec les heuristiques de Git au-delà de 256).</summary>
    private static (int I1, int I2, bool MinLo, bool MinHi) Split(Env env, int off1, int lim1, int off2, int lim2, bool needMin)
    {
        var ha1 = env.Ha1;
        var ha2 = env.Ha2;
        var o = env.Offset;
        var kvdf = env.Kvdf;
        var kvdb = env.Kvdb;
        long dmin = off1 - lim2, dmax = lim1 - off2;
        long fmid = off1 - off2, bmid = lim1 - lim2;
        var odd = ((fmid - bmid) & 1) != 0;
        long fmin = fmid, fmax = fmid, bmin = bmid, bmax = bmid;
        kvdf[fmid + o] = off1;
        kvdb[bmid + o] = lim1;
        for (long ec = 1; ; ec++)
        {
            var gotSnake = false;
            long d, i1, i2, prev1;
            if (fmin > dmin) kvdf[--fmin - 1 + o] = -1; else ++fmin;
            if (fmax < dmax) kvdf[++fmax + 1 + o] = -1; else --fmax;
            for (d = fmax; d >= fmin; d -= 2)
            {
                i1 = kvdf[d - 1 + o] >= kvdf[d + 1 + o] ? kvdf[d - 1 + o] + 1 : kvdf[d + 1 + o];
                prev1 = i1;
                i2 = i1 - d;
                for (; i1 < lim1 && i2 < lim2 && ha1[i1] == ha2[i2]; i1++, i2++) { }
                if (i1 - prev1 > SnakeCount) gotSnake = true;
                kvdf[d + o] = i1;
                if (odd && bmin <= d && d <= bmax && kvdb[d + o] <= i1) return ((int)i1, (int)i2, true, true);
            }
            if (bmin > dmin) kvdb[--bmin - 1 + o] = long.MaxValue; else ++bmin;
            if (bmax < dmax) kvdb[++bmax + 1 + o] = long.MaxValue; else --bmax;
            for (d = bmax; d >= bmin; d -= 2)
            {
                i1 = kvdb[d - 1 + o] < kvdb[d + 1 + o] ? kvdb[d - 1 + o] : kvdb[d + 1 + o] - 1;
                prev1 = i1;
                i2 = i1 - d;
                for (; i1 > off1 && i2 > off2 && ha1[i1 - 1] == ha2[i2 - 1]; i1--, i2--) { }
                if (prev1 - i1 > SnakeCount) gotSnake = true;
                kvdb[d + o] = i1;
                if (!odd && fmin <= d && d <= fmax && i1 <= kvdf[d + o]) return ((int)i1, (int)i2, true, true);
            }
            if (needMin) continue;

            if (gotSnake && ec > HeurMinCost)
            {
                long best = 0;
                int bi1 = 0, bi2 = 0;
                for (d = fmax; d >= fmin; d -= 2)
                {
                    var dd = d > fmid ? d - fmid : fmid - d;
                    i1 = kvdf[d + o];
                    i2 = i1 - d;
                    var v = i1 - off1 + (i2 - off2) - dd;
                    if (v > KHeur * ec && v > best && off1 + SnakeCount <= i1 && i1 < lim1 && off2 + SnakeCount <= i2 && i2 < lim2)
                    {
                        for (var k = 1; ha1[i1 - k] == ha2[i2 - k]; k++)
                            if (k == SnakeCount)
                            {
                                best = v;
                                bi1 = (int)i1;
                                bi2 = (int)i2;
                                break;
                            }
                    }
                }
                if (best > 0) return (bi1, bi2, true, false);
                best = 0;
                for (d = bmax; d >= bmin; d -= 2)
                {
                    var dd = d > bmid ? d - bmid : bmid - d;
                    i1 = kvdb[d + o];
                    i2 = i1 - d;
                    var v = lim1 - i1 + (lim2 - i2) - dd;
                    if (v > KHeur * ec && v > best && off1 < i1 && i1 <= lim1 - SnakeCount && off2 < i2 && i2 <= lim2 - SnakeCount)
                    {
                        for (var k = 0; ha1[i1 + k] == ha2[i2 + k]; k++)
                            if (k == SnakeCount - 1)
                            {
                                best = v;
                                bi1 = (int)i1;
                                bi2 = (int)i2;
                                break;
                            }
                    }
                }
                if (best > 0) return (bi1, bi2, false, true);
            }

            if (ec >= env.MxCost)
            {
                long fbest = -1, fbest1 = -1;
                for (d = fmax; d >= fmin; d -= 2)
                {
                    i1 = Math.Min(kvdf[d + o], lim1);
                    i2 = i1 - d;
                    if (lim2 < i2) { i1 = lim2 + d; i2 = lim2; }
                    if (fbest < i1 + i2) { fbest = i1 + i2; fbest1 = i1; }
                }
                long bbest = long.MaxValue, bbest1 = long.MaxValue;
                for (d = bmax; d >= bmin; d -= 2)
                {
                    i1 = Math.Max(off1, kvdb[d + o]);
                    i2 = i1 - d;
                    if (i2 < off2) { i1 = off2 + d; i2 = off2; }
                    if (i1 + i2 < bbest) { bbest = i1 + i2; bbest1 = i1; }
                }
                return lim1 + lim2 - bbest < fbest - (off1 + off2)
                    ? ((int)fbest1, (int)(fbest - fbest1), true, false)
                    : ((int)bbest1, (int)(bbest - bbest1), false, true);
            }
        }
    }

    // ── xdl_change_compact ─────────────────────────────────────────────────

    private struct Group
    {
        public int Start;
        public int End;
    }

    private static void GroupInit(bool[] rchg, ref Group g)
    {
        g.Start = g.End = 0;
        while (rchg[g.End + 1]) g.End++;
    }

    private static bool GroupNext(bool[] rchg, int nrec, ref Group g)
    {
        if (g.End == nrec) return false;
        g.Start = g.End + 1;
        for (g.End = g.Start; rchg[g.End + 1]; g.End++) { }
        return true;
    }

    private static bool GroupPrevious(bool[] rchg, ref Group g)
    {
        if (g.Start == 0) return false;
        g.End = g.Start - 1;
        for (g.Start = g.End; rchg[g.Start]; g.Start--) { }
        return true;
    }

    private static bool SlideDown(int[] ha, bool[] rchg, int nrec, ref Group g)
    {
        if (g.End < nrec && ha[g.Start] == ha[g.End])
        {
            rchg[g.Start++ + 1] = false;
            rchg[g.End++ + 1] = true;
            while (rchg[g.End + 1]) g.End++;
            return true;
        }
        return false;
    }

    private static bool SlideUp(int[] ha, bool[] rchg, ref Group g)
    {
        if (g.Start > 0 && ha[g.Start - 1] == ha[g.End - 1])
        {
            rchg[--g.Start + 1] = true;
            rchg[--g.End + 1] = false;
            while (rchg[g.Start]) g.Start--;
            return true;
        }
        return false;
    }

    /// <summary>Glisse chaque groupe de lignes changées vers le bas autant que possible, puis le recale comme Git (sur l'autre texte, ou selon l'indentation).</summary>
    private static void Compact(int[] ha, bool[] rchg, int[] haOther, bool[] rchgOther, bool indentHeuristic, IReadOnlyList<string> lines)
    {
        int nrec = ha.Length, nrecOther = haOther.Length;
        var g = new Group();
        var go = new Group();
        GroupInit(rchg, ref g);
        GroupInit(rchgOther, ref go);
        while (true)
        {
            if (g.End != g.Start)
            {
                int groupSize, earliestEnd, endMatchingOther;
                do
                {
                    groupSize = g.End - g.Start;
                    endMatchingOther = -1;
                    while (SlideUp(ha, rchg, ref g))
                        if (!GroupPrevious(rchgOther, ref go)) throw new InvalidOperationException("xdiff : groupe précédent introuvable");
                    earliestEnd = g.End;
                    if (go.End > go.Start) endMatchingOther = g.End;
                    while (true)
                    {
                        if (!SlideDown(ha, rchg, nrec, ref g)) break;
                        if (!GroupNext(rchgOther, nrecOther, ref go)) throw new InvalidOperationException("xdiff : groupe suivant introuvable");
                        if (go.End > go.Start) endMatchingOther = g.End;
                    }
                } while (groupSize != g.End - g.Start);

                if (g.End == earliestEnd) { }
                else if (endMatchingOther != -1)
                {
                    while (go.End == go.Start)
                    {
                        if (!SlideUp(ha, rchg, ref g)) throw new InvalidOperationException("xdiff : glissement impossible");
                        if (!GroupPrevious(rchgOther, ref go)) throw new InvalidOperationException("xdiff : groupe précédent introuvable");
                    }
                }
                else if (indentHeuristic)
                {
                    var shift = earliestEnd;
                    if (g.End - groupSize - 1 > shift) shift = g.End - groupSize - 1;
                    if (g.End - IndentHeuristicMaxSliding > shift) shift = g.End - IndentHeuristicMaxSliding;
                    var bestShift = -1;
                    (int Effective, int Penalty) best = default;
                    for (; shift <= g.End; shift++)
                    {
                        var score = (Effective: 0, Penalty: 0);
                        ScoreAddSplit(Measure(lines, shift), ref score);
                        ScoreAddSplit(Measure(lines, shift - groupSize), ref score);
                        if (bestShift == -1 || ScoreCompare(score, best) <= 0)
                        {
                            best = score;
                            bestShift = shift;
                        }
                    }
                    while (g.End > bestShift)
                    {
                        if (!SlideUp(ha, rchg, ref g)) throw new InvalidOperationException("xdiff : glissement impossible");
                        if (!GroupPrevious(rchgOther, ref go)) throw new InvalidOperationException("xdiff : groupe précédent introuvable");
                    }
                }
            }
            if (!GroupNext(rchg, nrec, ref g)) break;
            if (!GroupNext(rchgOther, nrecOther, ref go)) throw new InvalidOperationException("xdiff : groupes désaccordés");
        }
    }

    private readonly record struct SplitMeasure(bool EndOfFile, int Indent, int PreBlank, int PreIndent, int PostBlank, int PostIndent);

    /// <summary>L'indentation d'une ligne (tabulation de 8), -1 si elle n'a que des blancs.</summary>
    private static int Indent(string line)
    {
        if (line.EndsWith(TextLines.NoNewline, StringComparison.Ordinal)) line = line[..^TextLines.NoNewline.Length];
        var ret = 0;
        foreach (var c in line)
        {
            if (!(c is ' ' or '\t' or '\n' or '\r' or '\v' or '\f')) return ret;
            if (c == ' ') ret++;
            else if (c == '\t') ret += 8 - ret % 8;
            if (ret >= MaxIndent) return MaxIndent;
        }
        return -1;
    }

    private static SplitMeasure Measure(IReadOnlyList<string> lines, int split)
    {
        var n = lines.Count;
        var eof = split >= n;
        var indent = eof ? -1 : Indent(lines[split]);
        int preBlank = 0, preIndent = -1;
        for (var i = split - 1; i >= 0; i--)
        {
            preIndent = Indent(lines[i]);
            if (preIndent != -1) break;
            preBlank++;
            if (preBlank == MaxBlanks) { preIndent = 0; break; }
        }
        int postBlank = 0, postIndent = -1;
        for (var i = split + 1; i < n; i++)
        {
            postIndent = Indent(lines[i]);
            if (postIndent != -1) break;
            postBlank++;
            if (postBlank == MaxBlanks) { postIndent = 0; break; }
        }
        return new SplitMeasure(eof, indent, preBlank, preIndent, postBlank, postIndent);
    }

    private static void ScoreAddSplit(SplitMeasure m, ref (int Effective, int Penalty) s)
    {
        if (m.PreIndent == -1 && m.PreBlank == 0) s.Penalty += 1;
        if (m.EndOfFile) s.Penalty += 21;
        var postBlank = m.Indent == -1 ? 1 + m.PostBlank : 0;
        var totalBlank = m.PreBlank + postBlank;
        s.Penalty += -30 * totalBlank;
        s.Penalty += 6 * postBlank;
        var indent = m.Indent != -1 ? m.Indent : m.PostIndent;
        var anyBlanks = totalBlank != 0;
        s.Effective += indent;
        if (indent == -1 || m.PreIndent == -1) { }
        else if (indent > m.PreIndent) s.Penalty += anyBlanks ? 10 : -4;
        else if (indent == m.PreIndent) { }
        else if (m.PostIndent != -1 && m.PostIndent > indent) s.Penalty += anyBlanks ? 17 : 24;
        else s.Penalty += anyBlanks ? 17 : 23;
    }

    private static int ScoreCompare((int Effective, int Penalty) s1, (int Effective, int Penalty) s2) =>
        60 * Math.Sign(s1.Effective - s2.Effective) + (s1.Penalty - s2.Penalty);

    /// <summary>xdl_build_script : les changements, du début à la fin.</summary>
    private static List<DiffChange> BuildScript(bool[] rchg1, int n1, bool[] rchg2, int n2)
    {
        var changes = new List<DiffChange>();
        for (int i1 = n1, i2 = n2; i1 >= 0 || i2 >= 0; i1--, i2--)
        {
            if (i1 >= 0 && rchg1[i1] || i2 >= 0 && rchg2[i2])
            {
                int l1 = i1, l2 = i2;
                while (i1 > 0 && rchg1[i1]) i1--;
                while (i2 > 0 && rchg2[i2]) i2--;
                changes.Add(new DiffChange(i1, l1 - i1, i2, l2 - i2));
            }
        }
        changes.Reverse();
        return changes;
    }

    // ── Morceaux (hunks) ───────────────────────────────────────────────────

    /// <summary>Un morceau d'un diff unifié : ses bornes et ses lignes (' ', '-', '+', '\\' pour « pas de fin de ligne »).</summary>
    public sealed record Hunk(int Start1, int Count1, int Start2, int Count2, string? Function, List<(char Sign, string Text)> Lines);

    /// <summary>Les morceaux de « git diff » (3 lignes de contexte, morceaux proches réunis, nom de « fonction » à la Git).</summary>
    public static List<Hunk> Hunks(TextLines a, TextLines b, int context = 3)
    {
        var changes = Diff(a.Keys, b.Keys);
        var hunks = new List<Hunk>();
        string? function = null;
        var functionLimit = -1;
        var index = 0;
        while (index < changes.Count)
        {
            var first = index;
            var last = index;
            while (last + 1 < changes.Count && changes[last + 1].I1 - (changes[last].I1 + changes[last].Chg1) <= 2 * context) last++;
            var xch = changes[first];
            var xche = changes[last];
            var s1 = Math.Max(xch.I1 - context, 0);
            var s2 = Math.Max(xch.I2 - context, 0);
            var lctx = Math.Min(context, a.Lines.Count - (xche.I1 + xche.Chg1));
            lctx = Math.Min(lctx, b.Lines.Count - (xche.I2 + xche.Chg2));
            var e1 = xche.I1 + xche.Chg1 + lctx;
            var e2 = xche.I2 + xche.Chg2 + lctx;

            for (var l = s1 - 1; l != functionLimit && l >= 0 && l < a.Lines.Count; l--)
                if (FunctionName(a.Lines[l]) is { } found) { function = found; break; }
            functionLimit = s1 - 1;

            var lines = new List<(char, string)>();
            void Emit(TextLines t, int i, char sign)
            {
                lines.Add((sign, t.Lines[i]));
                if (t.MissingFinalNewline && i == t.Lines.Count - 1) lines.Add(('\\', " No newline at end of file"));
            }
            int p1, p2;
            for (p2 = s2; p2 < xch.I2; p2++) Emit(b, p2, ' ');
            for (var c = first; ; c++)
            {
                var ch = changes[c];
                if (c > first)
                {
                    var prev = changes[c - 1];
                    for (p1 = prev.I1 + prev.Chg1, p2 = prev.I2 + prev.Chg2; p1 < ch.I1 && p2 < ch.I2; p1++, p2++) Emit(b, p2, ' ');
                }
                for (p1 = ch.I1; p1 < ch.I1 + ch.Chg1; p1++) Emit(a, p1, '-');
                for (p2 = ch.I2; p2 < ch.I2 + ch.Chg2; p2++) Emit(b, p2, '+');
                if (c == last) break;
            }
            for (p2 = xche.I2 + xche.Chg2; p2 < e2; p2++) Emit(b, p2, ' ');
            hunks.Add(new Hunk(s1 + 1, e1 - s1, s2 + 1, e2 - s2, function, lines));
            index = last + 1;
        }
        return hunks;
    }

    /// <summary>
    /// La « fonction » d'un morceau, comme def_ff de xdiff : une ligne qui commence par une lettre ASCII, « _ » ou « $ »,
    /// coupée à 80 octets, sans blancs de fin.
    /// </summary>
    public static string? FunctionName(string line)
    {
        if (line.Length == 0 || !(char.IsAsciiLetter(line[0]) || line[0] is '_' or '$')) return null;
        var bytes = Encoding.UTF8.GetBytes(line);
        var len = Math.Min(bytes.Length, 80);
        while (len > 0 && bytes[len - 1] is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\v' or (byte)'\f' or (byte)'\r') len--;
        return Encoding.UTF8.GetString(bytes, 0, len);
    }

    /// <summary>« @@ -1,3 +1,4 @@ » : le nombre est omis quand il vaut 1 ; un côté vide s'écrit avec la ligne d'avant.</summary>
    public static string Header(Hunk h) =>
        $"@@ -{Range(h.Start1, h.Count1)} +{Range(h.Start2, h.Count2)} @@";

    private static string Range(int start, int count) => count switch
    {
        1 => start.ToString(),
        0 => $"{start - 1},0",
        _ => $"{start},{count}"
    };
}
