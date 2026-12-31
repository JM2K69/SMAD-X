using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OfficeIMO;
using OfficeIMO.Drawing;
using OfficeIMO.Pdf;
using SMADX.Services.Audit;

namespace SMADX.Services.Sources
{
    /// <summary>
    /// Le PDF d'une fiche, mis en page aux couleurs de SMAD-X : sur chaque page, un bandeau bleu nuit (le logo, « SMAD-X ·
    /// Fiches des sources », le référentiel) et un pied de page (d'où vient le document, la page) ; puis le bloc de titre
    /// (pastilles du référentiel et du niveau ANSSI, titre officiel, identifiant), le tableau d'identité, les règles de
    /// SMAD-X qui citent la source (à la couleur de leur gravité), le texte officiel, la recommandation officielle dans un
    /// encadré, et la source et la licence dans un cartouche. Une fiche par PDF : l'enseignant donne ou imprime la seule
    /// recommandation qui l'intéresse.
    /// </summary>
    public static partial class SourcePdf
    {
        private const string Repository = "https://github.com/JM2K69/SMAD-X";
        private const double PageWidth = 595.28, PageHeight = 841.89, Side = 50, Band = 64;

        // La palette de SMAD-X : le bleu nuit du bandeau, le dégradé bleu → turquoise du logo, des gris d'interface
        private static readonly OfficeColor Navy = Hex("#0B1F3A");
        private static readonly OfficeColor NavyText = Hex("#123B6D");
        private static readonly OfficeColor Blue = Hex("#1F6FEB");
        private static readonly OfficeColor Teal = Hex("#2BB3A3");
        private static readonly OfficeColor Ink = Hex("#1A202C");
        private static readonly OfficeColor Muted = Hex("#64748B");
        private static readonly OfficeColor Rule = Hex("#E2E8F0");
        private static readonly OfficeColor Soft = Hex("#F4F6FA");
        private static readonly OfficeColor CodeBack = Hex("#EEF2F7");
        private static readonly OfficeColor CodeInk = Hex("#9D174D");
        private static readonly OfficeColor RecoBack = Hex("#EFF9F6");
        private static readonly OfficeColor White = Hex("#FFFFFF");
        private static readonly OfficeColor BandText = Hex("#A9C4E6");
        // Un encadré de contexte (« Contexte : groupes privilégiés ») : le bleu de la page de l'ANSSI
        private static readonly OfficeColor QuoteBack = Hex("#E8F1FC");
        private static readonly OfficeColor QuoteBorder = Hex("#BFD5F2");
        private static readonly OfficeColor QuoteInk = Hex("#173F78");

        private static string T(string lang, string fr, string en) => lang == "fr" ? fr : en;

        private static OfficeColor Hex(string hex) => OfficeColor.FromRgb(Convert.ToByte(hex[1..3], 16), Convert.ToByte(hex[3..5], 16), Convert.ToByte(hex[5..7], 16));

        /// <summary>Une longueur en points (OfficeIMO 3.6 type toutes les longueurs).</summary>
        private static OfficeLength Pt(double points) => OfficeLength.Points(points);

        /// <summary>Les marges intérieures d'un encadré : <paramref name="x"/> à gauche et à droite, <paramref name="y"/> en haut et en bas.</summary>
        private static OfficeInsets Insets(double x, double y) => new(Pt(x), Pt(y), Pt(x), Pt(y));

        /// <summary>La couleur d'un niveau ANSSI (1 : le plus critique) ou d'une gravité de SMAD-X.</summary>
        private static OfficeColor LevelColor(int level) => level switch { 1 => Hex("#C0392B"), 2 => Hex("#D35400"), 3 => Hex("#9A7D0A"), _ => Hex("#2E86C1") };

        private static OfficeColor SeverityColor(AuditSeverity severity) => severity switch
        {
            AuditSeverity.Critical => LevelColor(1),
            AuditSeverity.High => LevelColor(2),
            AuditSeverity.Medium => LevelColor(3),
            AuditSeverity.Low => LevelColor(4),
            _ => Muted
        };

        /// <summary>Le nom court du référentiel, en capitales, pour sa pastille.</summary>
        private static string Badge(string lang, string framework) => framework switch
        {
            "anssi" => "ANSSI",
            "nist" => "NIST",
            "cis" => "CIS CONTROLS",
            "mitre-attack" => "MITRE ATT&CK",
            "microsoft" => "MICROSOFT LEARN",
            _ => T(lang, "MODÈLE DE CLOISONNEMENT", "TIER MODEL")
        };

        public static void Save(string file, string version, SourceFramework f, SourceItem item, string lang,
            IReadOnlyDictionary<string, (string Fr, string En)> rules)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var culture = CultureInfo.GetCultureInfo(T(lang, "fr-FR", "en-US"));
            var day = DateTime.UtcNow.ToString(T(lang, "d MMMM yyyy", "MMMM d, yyyy"), culture);
            var name = T(lang, f.NameFr, f.NameEn);
            var title = T(lang, item.TitleFr, item.TitleEn);
            var sheetUrl = $"{Repository}/blob/master/sources/{f.Id}/{lang}/{Uri.EscapeDataString(SourceSheets.FileName(item))}.md";

            var document = PdfDocument.Create(MarkdownPdf.NewPdfOptions());
            document.UpdateProperties(new PdfDocumentProperties
            {
                Title = item.Framework is "microsoft" or "tier-models" ? title : $"{item.Id}{T(lang, " : ", ": ")}{title}",
                Author = $"SMAD-X {version}",
                Subject = T(lang, $"{name} : fiche extraite de la suite SMA-X ({Repository})", $"{name}: sheet taken from the SMA-X suite ({Repository})"),
                Keywords = $"SMAD-X, SMA-X, {name}, {item.Id}, Active Directory"
            });
            document.Compose(d => d.Page(page =>
            {
                page.Size(Pt(PageWidth), Pt(PageHeight));
                page.Margin(Pt(Side), Pt(Band + 34), Pt(Side), Pt(64));
                page.DefaultTextStyle(new PdfTextStyle { Font = PdfStandardFont.Helvetica, FontSize = Pt(9.5), Color = Ink });
                page.RegisterEmbeddedFontFallbacks(MarkdownPdf.FontFallbacks);
                page.TextFallbacks();

                // Le bandeau : bleu nuit en dégradé, un liseré bleu → turquoise dessous ; un filet au-dessus du pied de page
                page.BackgroundTopBand(Pt(Band), Navy, fillGradient: OfficeLinearGradient.Horizontal(Hex("#0B1F3A"), Hex("#17497F")));
                page.BackgroundRectangle(Pt(0), Pt(PageHeight - Band - 3), Pt(PageWidth), Pt(3), Blue,
                    fillGradient: OfficeLinearGradient.Horizontal(Hex("#4C9AFF"), Hex("#2BB3A3")));
                page.BackgroundRectangle(Pt(Side), Pt(46), Pt(PageWidth - 2 * Side), Pt(0.6), Rule);

                page.Header(h => h.Content((PdfContentBuilder c) => c.Row(r =>
                {
                    r.FixedColumn(Pt(40), col => col.Image(Logo.Value, Pt(30), Pt(30)));
                    r.RelativeColumn(col => col.Paragraph(p => p
                        .Bold(true).FontSize(13).Color(White).Text("SMAD-X")
                        .Bold(false).FontSize(8.5).Color(BandText).LineBreak().Text(T(lang, "Fiches des sources · suite SMA-X", "Source sheets · SMA-X suite"))));
                    r.RelativeColumn(col => col.Paragraph(p => p
                        .Bold(true).FontSize(9).Color(White).Text(name)
                        .Bold(false).FontSize(8).Color(BandText).LineBreak().Text(T(lang, $"Relevé du {f.Retrieved}", $"Retrieved on {f.Retrieved}")),
                        OfficeAlignment.Right), 1.4);
                }), Pt(17)));

                page.Footer(foot =>
                {
                    foot.FontSize(Pt(7.5)).Color(Muted).Offset(Pt(30));
                    foot.Zones(T(lang, $"SMAD-X {version} · extrait de la suite SMA-X · github.com/JM2K69/SMAD-X", $"SMAD-X {version} · taken from the SMA-X suite · github.com/JM2K69/SMAD-X"),
                        null!, T(lang, "Page {page} / {pages}", "Page {page} / {pages}"));
                });

                page.Content(c =>
                {
                    // Le bloc de titre : pastilles, titre officiel, identifiant
                    c.Paragraph(p =>
                    {
                        Pill(p, Badge(lang, f.Id), Blue);
                        if (item.Levels is { Count: > 0 } levels)
                            foreach (var level in levels)
                            {
                                p.Text(Nbsp + Nbsp);
                                Pill(p, T(lang, $"NIVEAU {level}", $"LEVEL {level}"), LevelColor(level));
                            }
                        p.Text(Nbsp + Nbsp);
                        Pill(p, T(lang, "FICHE SOURCE", "SOURCE SHEET"), Muted);
                    }, style: new PdfParagraphStyle { SpacingAfter = Pt(10) });
                    c.Paragraph(p => p.Bold(true).FontSize(19).Color(Navy).Text(title),
                        style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.18), SpacingAfter = Pt(3) });
                    if (item.Framework is not ("microsoft" or "tier-models"))
                        c.Paragraph(p => p.Font(PdfStandardFont.Courier).FontSize(10.5).Color(Blue).Text(item.Id),
                            style: new PdfParagraphStyle { SpacingAfter = Pt(12) });
                    else
                        c.Paragraph(p => p.FontSize(10).Color(Muted).Text(name), style: new PdfParagraphStyle { SpacingAfter = Pt(12) });

                    // Le tableau d'identité
                    c.KeyValueTable(SourceSheets.Facts(lang, f, item).Select(Fact), style: new PdfTableStyle
                    {
                        BorderColor = Rule, BorderWidth = Pt(0.6), RowSeparatorColor = Rule, RowSeparatorWidth = Pt(0.6),
                        BodyColumnFills = [Soft, null], ColumnWidths = [Pt(150), null],
                        CellPaddingLeft = Pt(9), CellPaddingRight = Pt(9), CellPaddingTop = Pt(5.5), CellPaddingBottom = Pt(5.5), FontSize = Pt(9.5), SpacingAfter = Pt(4), RightAlignNumeric = false
                    });

                    // Les règles de SMAD-X qui citent la source, à la couleur de leur gravité
                    if (item.UsedBy.Count > 0)
                    {
                        Section(c, T(lang, "Règles de SMAD-X qui la citent", "SMAD-X rules that cite it"));
                        foreach (var id in item.UsedBy)
                        {
                            var severity = AuditRules.All.FirstOrDefault(r => r.Id == id)?.Severity ?? AuditSeverity.Info;
                            var ruleTitle = rules.TryGetValue(id, out var t) ? T(lang, t.Fr, t.En) : "";
                            c.Paragraph(p =>
                            {
                                Pill(p, id, SeverityColor(severity));
                                p.Text(Nbsp + Nbsp + Nbsp).Color(Ink).Text(ruleTitle);
                            }, style: new PdfParagraphStyle { SpacingAfter = Pt(5) });
                        }
                    }

                    // Le texte repris de la source, puis la recommandation officielle dans son encadré
                    if (SourceSheets.Text(lang, item) is { } text && !string.IsNullOrWhiteSpace(text))
                    {
                        Section(c, SourceSheets.TextLabel(lang, item));
                        if (SourceSheets.EnglishOnly(lang, item))
                            c.Paragraph(p => p.Italic(true).FontSize(8.5).Color(Muted).Text("En anglais : c'est la version qui fait foi."),
                                style: new PdfParagraphStyle { SpacingAfter = Pt(6) });
                        Blocks(c, text);
                    }
                    if (SourceSheets.Reco(lang, item) is { } reco && !string.IsNullOrWhiteSpace(reco))
                    {
                        Section(c, T(lang, "Recommandation officielle", "Official recommendation"));
                        c.Panel(panel => Blocks(panel, reco), new PdfPanelStyle
                        {
                            Background = RecoBack, LeftBorder = new PdfPanelBorder { Color = Teal, Width = Pt(3) },
                            Padding = Insets(14, 10), SpacingBefore = Pt(2), SpacingAfter = Pt(6)
                        });
                    }

                    // La source et la licence, dans un cartouche
                    // Le titre et le cartouche forment un seul bloc insécable : le titre ne reste jamais seul en bas de page
                    c.Panel(block =>
                    {
                        Section(block, T(lang, "Source et licence", "Source and licence"));
                        block.Panel(panel =>
                        {
                            Line(panel, lang, "Source", [PdfTextRun.Link(f.Url, f.Url, Blue, false, fontSize: Pt(8.5))]);
                            if (f.Published != null) Line(panel, lang, T(lang, "Publication relevée", "Retrieved publication"), [PdfTextRun.Create(f.Published, Ink, Pt(8.5))]);
                            Line(panel, lang, T(lang, "Relevé le", "Retrieved on"), [PdfTextRun.Create(T(lang, $"{f.Retrieved}, par tools/SmadxSources", $"{f.Retrieved}, by tools/SmadxSources"), Ink, Pt(8.5))]);
                            Line(panel, lang, T(lang, "Licence", "Licence"), Inline(T(lang, f.LicenseFr, f.LicenseEn), 8.5, Ink));
                            if (f.Notice != null) Line(panel, lang, T(lang, "Mention", "Notice"), Inline(f.Notice, 8.5, Ink));
                        }, new PdfPanelStyle { Background = Soft, BorderColor = Rule, BorderWidth = Pt(0.6), CornerRadius = Pt(4), Padding = Insets(12, 9) });
                    }, new PdfPanelStyle { Padding = Insets(0, 0), SpacingAfter = Pt(10), KeepTogether = true });

                    c.Paragraph(p => p.Italic(true).FontSize(7.5).Color(Muted)
                        .Text(T(lang, $"Fiche extraite de SMAD-X {version}, suite SMA-X (Simuler, Modéliser, Auditer – eXpert), le {day}. Fiche Markdown : ",
                                      $"Sheet taken from SMAD-X {version}, SMA-X suite (Simulate, Model, Audit – eXpert), on {day}. Markdown sheet: "))
                        .Link(sheetUrl, sheetUrl, Blue), style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.3) });
                });
            }));
            document.Save(file);
        }

        /// <summary>Une pastille : le texte en capitales, blanc et gras sur la couleur donnée.</summary>
        private static void Pill(PdfParagraph p, string text, OfficeColor color) =>
            p.BackgroundColor(color).Color(White).Bold(true).FontSize(7.5).Text($"{Nbsp}{text}{Nbsp}").ResetBackgroundColor().ResetColor().Bold(false).ResetFontSize();

        // ─── Le paragraphe à la manière d'OfficeIMO 3.5 : un style courant (gras, taille, couleur…) que reçoit chaque
        //     texte ajouté ensuite. En 3.6, ce style courant est PdfParagraph.RunDefaults ───

        private static PdfParagraph Bold(this PdfParagraph p, bool on) { p.RunDefaults.Bold = on; return p; }
        private static PdfParagraph Italic(this PdfParagraph p, bool on) { p.RunDefaults.Italic = on; return p; }
        private static PdfParagraph FontSize(this PdfParagraph p, double points) { p.RunDefaults.FontSize = Pt(points); return p; }
        private static PdfParagraph ResetFontSize(this PdfParagraph p) { p.RunDefaults.FontSize = null; return p; }
        private static PdfParagraph Font(this PdfParagraph p, PdfStandardFont font) { p.RunDefaults.StandardFont = font; return p; }
        private static PdfParagraph Color(this PdfParagraph p, OfficeColor color) { p.RunDefaults.Color = color; return p; }
        private static PdfParagraph ResetColor(this PdfParagraph p) { p.RunDefaults.Color = null; return p; }
        private static PdfParagraph BackgroundColor(this PdfParagraph p, OfficeColor color) { p.RunDefaults.BackgroundColor = color; return p; }
        private static PdfParagraph ResetBackgroundColor(this PdfParagraph p) { p.RunDefaults.BackgroundColor = null; return p; }
        private static PdfParagraph Text(this PdfParagraph p, string text) { p.AddText(text); return p; }
        private static PdfParagraph LineBreak(this PdfParagraph p) { p.AddLineBreak(); return p; }
        private static PdfParagraph Link(this PdfParagraph p, string text, string uri, OfficeColor color) { p.AddRuns([PdfTextRun.Link(text, uri, color, fontSize: p.RunDefaults.FontSize)]); return p; }

        /// <summary>Une espace insécable : les espaces ordinaires en bord de segment ne s'impriment pas.</summary>
        private const string Nbsp = " ";

        /// <summary>
        /// Un titre de section : petites capitales bleues soulignées d'un filet. Un panneau à bordure basse plutôt qu'un
        /// paragraphe suivi d'un filet : il reste avec ce qui le suit, au lieu de finir seul en bas de page.
        /// </summary>
        private static void Section(PdfContentBuilder c, string title) =>
            c.Panel(panel => panel.Paragraph(p => p.AddRuns([new PdfTextRun(title.ToUpperInvariant(), bold: true, color: Blue, fontSize: Pt(9))]),
                    style: new PdfParagraphStyle { SpacingAfter = Pt(0) }),
                new PdfPanelStyle
                {
                    BottomBorder = new PdfPanelBorder { Color = Rule, Width = Pt(0.8) },
                    Padding = Insets(0, 4), SpacingBefore = Pt(14), SpacingAfter = Pt(9), KeepTogether = true, KeepWithNext = true
                });

        /// <summary>Une ligne « libellé : valeur » du cartouche de la source.</summary>
        private static void Line(PdfContentBuilder c, string lang, string label, IEnumerable<PdfTextRun> value) =>
            c.Paragraph(p => p.AddRuns([PdfTextRun.Create(label + T(lang, " : ", ": "), Muted, Pt(8.5)).Bold(), .. value]),
                style: new PdfParagraphStyle { SpacingAfter = Pt(3), LineSpacing = OfficeLineSpacing.Multiple(1.3) });

        /// <summary>Une ligne du tableau d'identité : le libellé en gris, la valeur en code, en lien ou en texte.</summary>
        private static PdfKeyValueRow Fact(SheetFact fact) => PdfKeyValueRow.Rich(
            [PdfTextRun.Create(fact.Label, Muted, Pt(8.5)).Bold()],
            [fact.Code ? PdfTextRun.Create(fact.Value, CodeInk, Pt(9), CodeBack, PdfStandardFont.Courier)
                : fact.Link != null ? PdfTextRun.Link(fact.Value, fact.Link, Blue, false, fontSize: Pt(9.5))
                : PdfTextRun.Create(fact.Value, Ink, Pt(9.5))]);

        // ─── Le Markdown des textes officiels : paragraphes, listes (imbriquées), intertitres, et en ligne le gras,
        //     l'italique, le code et les liens ───

        /// <param name="ink">La couleur du texte : l'encre ordinaire, ou le bleu d'un encadré de contexte.</param>
        private static void Blocks(PdfContentBuilder c, string markdown, OfficeColor? ink = null)
        {
            var text0 = ink ?? Ink;
            var paragraph = new List<string>();
            var list = new List<(int Level, bool Numbered, string Text)>();

            void FlushParagraph()
            {
                if (paragraph.Count == 0) return;
                var text = string.Join(" ", paragraph);
                paragraph.Clear();
                // Une ligne entière en italique entre parenthèses (« (Tableau des objets concernés…) ») : une note, en gris
                var note = Regex.IsMatch(text, @"^\*\(.*\)\*$");
                c.Paragraph(p => p.AddRuns(Inline(text, 9.5, note ? Muted : text0)), style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.38), SpacingAfter = Pt(7) });
            }

            void FlushList()
            {
                var i = 0;
                while (i < list.Count)
                {
                    var (level, numbered, _) = list[i];
                    var group = list.Skip(i).TakeWhile(x => x.Level == level && x.Numbered == numbered).ToList();
                    var style = new PdfListStyle { IndentStart = Pt(6 + level * 16), ItemSpacing = Pt(3), LineSpacing = OfficeLineSpacing.Multiple(1.35), SpacingAfter = Pt(5), MarkerColor = Teal };
                    var items = group.Select(x => new PdfListItem(Inline(x.Text, 9.5, text0))).ToList();
                    if (numbered) c.NumberedList(items, style: style);
                    else c.List(items, style: style);
                    i += group.Count;
                }
                list.Clear();
            }

            var lines = markdown.Replace("\r\n", "\n").Split('\n');
            for (var index = 0; index < lines.Length; index++)
            {
                var raw = lines[index];
                var line = raw.TrimEnd();
                if (line.Trim().Length == 0)
                {
                    FlushParagraph();
                    FlushList();
                    continue;
                }
                // Un bloc de code (« ``` ») : ses lignes telles quelles, en police à chasse fixe, sur fond gris
                if (line.TrimStart().StartsWith("```"))
                {
                    FlushParagraph();
                    FlushList();
                    var code = new List<string>();
                    index++;
                    while (index < lines.Length && !lines[index].TrimStart().StartsWith("```")) code.Add(lines[index++]);
                    c.Panel(panel =>
                    {
                        foreach (var codeLine in code)
                            panel.Paragraph(p => p.Font(PdfStandardFont.Courier).FontSize(8.5).Color(Ink).Text(codeLine.Length == 0 ? Nbsp : codeLine),
                                style: new PdfParagraphStyle { SpacingAfter = Pt(0), LineSpacing = OfficeLineSpacing.Multiple(1.25) });
                    }, new PdfPanelStyle { Background = CodeBack, BorderColor = Rule, BorderWidth = Pt(0.6), CornerRadius = Pt(3), Padding = Insets(10, 7), SpacingBefore = Pt(2), SpacingAfter = Pt(8) });
                    continue;
                }
                // Une citation (« > ») : un encadré de contexte de la source, en bleu comme sur sa page
                if (line.TrimStart().StartsWith('>'))
                {
                    FlushParagraph();
                    FlushList();
                    var quoted = new List<string>();
                    while (index < lines.Length && lines[index].TrimStart().StartsWith('>'))
                    {
                        var q = lines[index].TrimStart()[1..];
                        quoted.Add(q.StartsWith(' ') ? q[1..] : q);
                        index++;
                    }
                    index--;
                    c.Panel(panel => Blocks(panel, string.Join("\n", quoted), QuoteInk), new PdfPanelStyle
                    {
                        Background = QuoteBack, BorderColor = QuoteBorder, BorderWidth = Pt(0.8), CornerRadius = Pt(4),
                        Padding = Insets(14, 10), SpacingBefore = Pt(4), SpacingAfter = Pt(10)
                    });
                    continue;
                }
                if (ListLine().Match(line) is { Success: true } item)
                {
                    FlushParagraph();
                    list.Add((Math.Min(item.Groups[1].Value.Length / 2, 3), char.IsDigit(item.Groups[2].Value[0]), item.Groups[3].Value));
                    continue;
                }
                if (list.Count > 0 && raw.StartsWith(' '))
                {
                    list[^1] = list[^1] with { Text = list[^1].Text + " " + line.Trim() };
                    continue;
                }
                if (HeadingLine().Match(line) is { Success: true } heading)
                {
                    FlushParagraph();
                    FlushList();
                    c.Paragraph(p => p.Bold(true).FontSize(10.5).Color(ink ?? NavyText).Text(heading.Groups[1].Value.Trim()),
                        style: new PdfParagraphStyle { SpacingBefore = Pt(6), SpacingAfter = Pt(4), KeepWithNext = true });
                    continue;
                }
                FlushList();
                paragraph.Add(line.Trim());
            }
            FlushParagraph();
            FlushList();
        }

        /// <summary>Le Markdown en ligne : `code`, **gras**, *italique*, [texte](lien) ; le reste en texte.</summary>
        private static IEnumerable<PdfTextRun> Inline(string text, double size, OfficeColor color)
        {
            var position = 0;
            foreach (Match m in InlineToken().Matches(text))
            {
                if (m.Index > position) yield return PdfTextRun.Create(Unescape(text[position..m.Index]), color, Pt(size));
                if (m.Groups["code"].Success) yield return PdfTextRun.Create(m.Groups["code"].Value, CodeInk, Pt(size - 0.5), CodeBack, PdfStandardFont.Courier);
                else if (m.Groups["bold"].Success) yield return PdfTextRun.Create(Unescape(m.Groups["bold"].Value), color, Pt(size)).Bold();
                else if (m.Groups["italic"].Success) yield return PdfTextRun.Create(Unescape(m.Groups["italic"].Value), color, Pt(size)).Italic();
                else yield return PdfTextRun.Link(Unescape(m.Groups["label"].Value), m.Groups["url"].Value, Blue, false, fontSize: Pt(size));
                position = m.Index + m.Length;
            }
            if (position < text.Length) yield return PdfTextRun.Create(Unescape(text[position..]), color, Pt(size));
        }

        private static string Unescape(string text) => text.Replace("\\|", "|").Replace("\\*", "*").Replace("\\_", "_");

        [GeneratedRegex(@"`(?<code>[^`]+)`|\*\*(?<bold>.+?)\*\*|\*(?<italic>[^*\s][^*]*?)\*|\[(?<label>[^\]]+)\]\((?<url>(?:[^()\s]|\([^()\s]*\))+)\)")]
        private static partial Regex InlineToken();

        [GeneratedRegex(@"^(\s*)([-*+]|\d+\.)\s+(.*)$")]
        private static partial Regex ListLine();

        [GeneratedRegex(@"^#{1,6}\s+(.*)$")]
        private static partial Regex HeadingLine();

        /// <summary>La version de SMAD-X, d'après Directory.Build.props.</summary>
        public static string Version(string repo)
        {
            var props = File.ReadAllText(Path.Combine(repo, "Directory.Build.props"));
            return Regex.Match(props, @"<Version>([^<]+)</Version>") is { Success: true } m ? m.Groups[1].Value : "?";
        }

        private static readonly Lazy<byte[]> Logo = new(() =>
        {
            using var stream = typeof(SourcePdf).Assembly.GetManifestResourceStream("Sources/smadx-logo.png")
                ?? throw new InvalidOperationException("Embedded resource Sources/smadx-logo.png is missing");
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        });
    }
}
