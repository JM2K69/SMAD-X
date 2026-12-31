using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using OfficeIMO;
using OfficeIMO.Drawing;
using OfficeIMO.Pdf;

namespace SMADX.Services.Sheets
{
    /// <summary>Une couleur et ses nuances : filet, titre foncé, fond clair, encre du code.</summary>
    public sealed record SheetPalette(OfficeColor Color, OfficeColor Dark, OfficeColor Tint, OfficeColor CodeInk);

    /// <summary>Un encadré de la page de garde : « Réservée à l'enseignant », « Domaine de TP »…</summary>
    public sealed record SheetNotice(string Lead, string Text, OfficeColor Color, OfficeColor Tint, OfficeColor LeadColor);

    /// <summary>
    /// La charte d'une fiche : l'outil (nom, logo, couleurs), le public (bandeau, pastilles de la page de garde,
    /// encadré, pied de page) et les repères de la page de garde. Les fiches professeur et les fiches de travail des
    /// apprenants partagent la mise en page ; seul ce qui est écrit change.
    /// </summary>
    public sealed class SheetStyle
    {
        public required string ToolName { get; init; }
        public required byte[] Logo { get; init; }
        /// <summary>« Exercice » : l'étiquette d'une section numérotée.</summary>
        public required string ItemLabel { get; init; }
        public required SheetPalette Main { get; init; }
        /// <summary>La couleur d'une section d'après ses repères (« Chemin d'attaque · … ») ; null : celle de l'outil.</summary>
        public Func<string, SheetPalette?> Variant { get; init; } = _ => null;
        public string LineFrom { get; init; } = "#2BB3A3";
        public string LineTo { get; init; } = "#1F6FEB";
        /// <summary>Sous le nom de l'outil, dans le bandeau : « Exercices · suite SMA-X ».</summary>
        public required string BandSubtitle { get; init; }
        /// <summary>À droite du bandeau : « Fiche de travail ».</summary>
        public required string BandTitle { get; init; }
        /// <summary>Sous le titre du bandeau : « Version 0.23.3 · 16 décembre 2026 ».</summary>
        public required string BandLine { get; init; }
        public IReadOnlyList<(string Text, OfficeColor Color)> CoverPills { get; init; } = [];
        public SheetNotice? Notice { get; init; }
        /// <summary>Les repères de la page de garde : libellé, texte et, s'il y a lieu, un lien.</summary>
        public IReadOnlyList<(string Label, string Value, string? Link)> Facts { get; init; } = [];
        public required string ContentsTitle { get; init; }
        public required string Footer { get; init; }
        public string? Author { get; init; }
        public string? Subject { get; init; }
        public string? Keywords { get; init; }
        /// <summary>Espaces insécables de la typographie française (avant : ; ? ! et dans les guillemets).</summary>
        public bool French { get; init; }

        public SheetPalette For(SheetSection section)
        {
            if (section.Number == null) return Main;
            var meta = section.Blocks.OfType<SheetPara>().FirstOrDefault()?.Text ?? "";
            return Variant(meta) ?? Main;
        }
    }

    // ─── Le Markdown de la fiche, découpé en blocs ───────────────────────────

    public abstract record SheetBlock;
    public sealed record SheetHeading(int Level, string Text) : SheetBlock;
    public sealed record SheetPara(string Text) : SheetBlock;
    public sealed record SheetCode(List<string> Lines) : SheetBlock;
    public sealed record SheetTable(List<string[]> Rows) : SheetBlock;
    public sealed record SheetList(bool Ordered, int Start, List<string> Items) : SheetBlock;
    public sealed record SheetImage(string Caption, string Path) : SheetBlock;

    /// <summary>Une section de la fiche : un titre de niveau 2, numéroté (« ## 1. … », un exercice) ou non.</summary>
    public sealed record SheetSection(int Index, int? Number, string Title, List<SheetBlock> Blocks);

    /// <summary>
    /// Une fiche écrite en Markdown : « # Titre », un paragraphe de repères, l'introduction, puis une section par titre
    /// de niveau 2. Dans une section numérotée, le premier paragraphe donne les repères (« Chemin d'attaque · Débutant ·
    /// 20 min. But ») ; un paragraphe « **Intertitre** » ouvre un intertitre, « **Départ.** texte » un encadré.
    /// </summary>
    public sealed class SheetDocument
    {
        public string Title = "";
        public string Meta = "";
        public List<string> Intro = [];
        public List<SheetSection> Sections = [];

        /// <param name="directory">Dossier des images ; une image introuvable est laissée de côté.</param>
        public static SheetDocument Parse(string markdown, string? directory = null)
        {
            var blocks = Blocks(markdown.Replace("\r\n", "\n").Split('\n'), directory);
            var s = new SheetDocument();
            SheetSection? current = null;
            foreach (var b in blocks)
            {
                if (b is SheetHeading { Level: 1 } h1) { s.Title = h1.Text; continue; }
                if (b is SheetHeading { Level: 2 } h2)
                {
                    var m = Regex.Match(h2.Text, @"^(\d+)\.\s+(.*)$");
                    current = new SheetSection(s.Sections.Count, m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null,
                        m.Success ? m.Groups[2].Value : h2.Text, []);
                    s.Sections.Add(current);
                    continue;
                }
                if (current != null) { current.Blocks.Add(b); continue; }
                if (b is SheetPara p)
                {
                    if (s.Meta.Length == 0) s.Meta = p.Text; else s.Intro.Add(p.Text);
                }
            }
            return s;
        }

        private static List<SheetBlock> Blocks(string[] lines, string? directory)
        {
            var result = new List<SheetBlock>();
            var para = new List<string>();
            void Flush()
            {
                if (para.Count > 0) result.Add(new SheetPara(string.Join(" ", para)));
                para.Clear();
            }
            for (var i = 0; i < lines.Length; i++)
            {
                // Une citation (« > … ») se lit comme un paragraphe
                var line = Regex.Replace(lines[i], @"^\s*>\s?", "");
                var t = line.Trim();
                if (t.StartsWith("```", StringComparison.Ordinal))
                {
                    Flush();
                    var code = new List<string>();
                    for (i++; i < lines.Length && !lines[i].Trim().StartsWith("```", StringComparison.Ordinal); i++) code.Add(lines[i]);
                    result.Add(new SheetCode(code));
                    continue;
                }
                if (t.Length == 0) { Flush(); continue; }
                if (t == "---") { Flush(); continue; }
                var image = Regex.Match(t, @"^!\[(.*)\]\(([^)]+)\)$");
                if (image.Success)
                {
                    Flush();
                    var file = directory == null ? null : Path.GetFullPath(Path.Combine(directory, image.Groups[2].Value));
                    if (file != null && File.Exists(file)) result.Add(new SheetImage(image.Groups[1].Value, file));
                    continue;
                }
                var heading = Regex.Match(t, @"^(#{1,6})\s+(.*)$");
                if (heading.Success) { Flush(); result.Add(new SheetHeading(Math.Min(heading.Groups[1].Length, 3), heading.Groups[2].Value)); continue; }
                if (t.StartsWith('|'))
                {
                    Flush();
                    var rows = new List<string[]>();
                    for (; i < lines.Length && lines[i].Trim().StartsWith('|'); i++)
                    {
                        var row = lines[i].Trim();
                        if (Regex.IsMatch(row, @"^\|[\s\-:|]+\|$")) continue;
                        rows.Add(Cells(row));
                    }
                    i--;
                    if (rows.Count > 0) result.Add(new SheetTable(rows));
                    continue;
                }
                var bullet = Regex.Match(line, @"^(\s*)([-*]|(\d+)\.)\s+(.*)$");
                if (bullet.Success && bullet.Groups[1].Length == 0)
                {
                    Flush();
                    var ordered = bullet.Groups[3].Success;
                    var items = new List<string>();
                    var start = ordered ? int.Parse(bullet.Groups[3].Value, CultureInfo.InvariantCulture) : 1;
                    for (; i < lines.Length; i++)
                    {
                        var current = Regex.Replace(lines[i], @"^\s*>\s?", "");
                        var m = Regex.Match(current, @"^([-*]|\d+\.)\s+(.*)$");
                        if (m.Success && (m.Groups[1].Value.EndsWith('.') == ordered)) { items.Add(m.Groups[2].Value.Trim()); continue; }
                        if (items.Count > 0 && current.StartsWith("  ", StringComparison.Ordinal) && current.Trim().Length > 0) { items[^1] += " " + current.Trim(); continue; }
                        break;
                    }
                    i--;
                    result.Add(new SheetList(ordered, start, items));
                    continue;
                }
                para.Add(t);
            }
            Flush();
            return result;
        }

        /// <summary>Les cellules d'une ligne de tableau ; « \| » reste une barre dans la cellule.</summary>
        private static string[] Cells(string row)
        {
            var inner = row.Trim().Trim('|');
            var cells = new List<string>();
            var cell = new StringBuilder();
            var code = false;
            for (var i = 0; i < inner.Length; i++)
            {
                var ch = inner[i];
                if (ch == '\\' && i + 1 < inner.Length && inner[i + 1] == '|') { cell.Append('|'); i++; continue; }
                if (ch == '`') code = !code;
                if (ch == '|' && !code) { cells.Add(cell.ToString().Trim()); cell.Clear(); continue; }
                cell.Append(ch);
            }
            cells.Add(cell.ToString().Trim());
            return [.. cells];
        }
    }

    /// <summary>Les couleurs de la charte (celles de l'aide-mémoire de SMAR-X et des fiches professeur).</summary>
    public static class SheetColors
    {
        public static OfficeColor Hex(string hex) =>
            OfficeColor.FromRgb(Convert.ToByte(hex[1..3], 16), Convert.ToByte(hex[3..5], 16), Convert.ToByte(hex[5..7], 16));
        internal static OfficeLength Pt(double points) => OfficeLength.Points(points);

        /// <summary>Les marges intérieures d'un encadré : <paramref name="x"/> à gauche et à droite, <paramref name="y"/> en haut et en bas.</summary>
        internal static OfficeInsets Insets(double x, double y) => new(Pt(x), Pt(y), Pt(x), Pt(y));

        public static readonly OfficeColor Navy = Hex("#0E1A3A");
        public static readonly OfficeColor Blue = Hex("#1F6FEB");
        public static readonly OfficeColor Ink = Hex("#1A202C");
        public static readonly OfficeColor Muted = Hex("#64748B");
        public static readonly OfficeColor Rule = Hex("#E2E8F0");
        public static readonly OfficeColor Soft = Hex("#F6F8FB");
        public static readonly OfficeColor CodeBack = Hex("#F3F5F9");
        public static readonly OfficeColor White = Hex("#FFFFFF");
        public static readonly OfficeColor BandText = Hex("#B9C6F0");
        public static readonly OfficeColor Red = Hex("#CF222E");
        public static readonly OfficeColor RedDark = Hex("#A40E26");
        public static readonly OfficeColor RedTint = Hex("#FDEDEE");
        public static readonly OfficeColor Green = Hex("#1A7F37");
        public static readonly OfficeColor Amber = Hex("#C2410C");
        public static readonly OfficeColor AmberTint = Hex("#FFF6ED");
        public static readonly OfficeColor BlueTint = Hex("#EAF2FE");
        internal const string Nbsp = "\u00A0";

        /// <summary>SMAD-X : les exercices en bleu.</summary>
        public static readonly SheetPalette SmadxBlue = new(Blue, Hex("#0B3D91"), BlueTint, Hex("#0B4FB3"));
        /// <summary>La découverte d'AD en vert d'eau.</summary>
        public static readonly SheetPalette SmadxDiscovery = new(Hex("#13897D"), Hex("#0B544D"), Hex("#E7F6F4"), Hex("#0E6E64"));
        /// <summary>Les chemins d'attaque en rouge.</summary>
        public static readonly SheetPalette SmadxAttack = new(Red, Hex("#8B1622"), RedTint, RedDark);
    }

    /// <summary>
    /// La mise en page des fiches (format A4) : bandeau à chaque page, page de garde avec repères et sommaire cliquable,
    /// une page par section numérotée, tableaux à en-tête foncé, blocs de code, intertitres et encadrés.
    /// </summary>
    public static class SheetPdf
    {
        private const double PageWidth = 595.28, PageHeight = 841.89, Side = 50, Band = 64;
        private const double ContentWidth = PageWidth - 2 * Side;

        public static void Save(SheetDocument sheet, SheetStyle style, string output)
        {
            var document = PdfDocument.Create(MarkdownPdf.NewPdfOptions());
            document.UpdateProperties(new PdfDocumentProperties
            {
                Title = sheet.Title, Author = style.Author ?? style.ToolName, Subject = style.Subject ?? "", Keywords = style.Keywords ?? ""
            });
            document.Compose(d => d.Page(page =>
            {
                page.Size(SheetColors.Pt(PageWidth), SheetColors.Pt(PageHeight));
                page.Margin(SheetColors.Pt(Side), SheetColors.Pt(Band + 24), SheetColors.Pt(Side), SheetColors.Pt(56));
                page.DefaultTextStyle(new PdfTextStyle { Font = PdfStandardFont.Helvetica, FontSize = SheetColors.Pt(9.5), Color = SheetColors.Ink });
                page.RegisterEmbeddedFontFallbacks(MarkdownPdf.FontFallbacks);
                page.TextFallbacks();

                page.BackgroundTopBand(SheetColors.Pt(Band), SheetColors.Navy,
                    fillGradient: OfficeLinearGradient.Horizontal(SheetColors.Hex("#0E1A3A"), SheetColors.Hex("#2B2270")));
                page.BackgroundRectangle(SheetColors.Pt(0), SheetColors.Pt(PageHeight - Band - 3), SheetColors.Pt(PageWidth), SheetColors.Pt(3), style.Main.Color,
                    fillGradient: OfficeLinearGradient.Horizontal(SheetColors.Hex(style.LineFrom), SheetColors.Hex(style.LineTo)));
                page.BackgroundRectangle(SheetColors.Pt(Side), SheetColors.Pt(46), SheetColors.Pt(ContentWidth), SheetColors.Pt(0.6), SheetColors.Rule);

                page.Header(h => h.Content((PdfContentBuilder c) => c.Row(r =>
                {
                    r.FixedColumn(SheetColors.Pt(40), col => col.Image(style.Logo, SheetColors.Pt(30), SheetColors.Pt(30)));
                    r.RelativeColumn(col => col.Paragraph(p => p.AddRuns(
                    [
                        PdfTextRun.Create(style.ToolName, SheetColors.White, SheetColors.Pt(13)).Bold(), PdfTextRun.LineBreak(),
                        PdfTextRun.Create(style.BandSubtitle, SheetColors.BandText, SheetColors.Pt(8.5))
                    ])));
                    r.RelativeColumn(col => col.Paragraph(p => p.AddRuns(
                    [
                        PdfTextRun.Create(style.BandTitle, SheetColors.White, SheetColors.Pt(9)).Bold(), PdfTextRun.LineBreak(),
                        PdfTextRun.Create(style.BandLine, SheetColors.BandText, SheetColors.Pt(8))
                    ]), OfficeAlignment.Right), 1.4);
                }), SheetColors.Pt(17)));

                page.Footer(foot =>
                {
                    foot.FontSize(SheetColors.Pt(7.5)).Color(SheetColors.Muted).Offset(SheetColors.Pt(30));
                    foot.Zones(style.Footer, null!, "Page {page} / {pages}");
                });

                var inline = new SheetInline(style.French);
                page.Content(c =>
                {
                    Cover(c, sheet, style, inline);
                    SheetSection? previous = null;
                    foreach (var section in sheet.Sections)
                    {
                        // Une nouvelle page, sauf si l'on est déjà en haut d'une page : jamais de page blanche
                        if (previous == null || section.Number != null || previous.Number != null)
                            c.Flow(inner => Write(inner, section, style, inline), new PdfFlowOptions { MinimumRemainingHeight = SheetColors.Pt(PageHeight - Band - 24 - 56 - 24) });
                        else
                            Write(c, section, style, inline);
                        previous = section;
                    }
                });
            }));
            var directory = Path.GetDirectoryName(Path.GetFullPath(output));
            if (directory != null) Directory.CreateDirectory(directory);
            document.Save(output);
        }

        // ─── La page de garde ────────────────────────────────────────────────

        private static void Cover(PdfContentBuilder c, SheetDocument sheet, SheetStyle style, SheetInline inline)
        {
            if (style.CoverPills.Count > 0)
                c.Paragraph(p =>
                {
                    for (var i = 0; i < style.CoverPills.Count; i++)
                    {
                        if (i > 0) p.AddRuns([PdfTextRun.Create(SheetColors.Nbsp + SheetColors.Nbsp)]);
                        p.AddRuns(Pill(style.CoverPills[i].Text, style.CoverPills[i].Color));
                    }
                }, style: new PdfParagraphStyle { SpacingAfter = SheetColors.Pt(12) });
            c.Paragraph(p => p.AddRuns([PdfTextRun.Create(sheet.Title, SheetColors.Navy, SheetColors.Pt(22)).Bold()]),
                style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.15), SpacingAfter = SheetColors.Pt(6) });
            foreach (var intro in sheet.Intro)
                c.Paragraph(p => p.AddRuns(inline.Runs(intro, SheetColors.Muted, 10.5, style.Main.CodeInk)),
                    style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.4), SpacingAfter = SheetColors.Pt(8) });

            if (style.Notice is { } notice)
                c.Panel(panel => panel.Paragraph(p => p.AddRuns(
                    [
                        PdfTextRun.Create(notice.Lead, notice.LeadColor, SheetColors.Pt(9.5)).Bold(),
                        .. inline.Runs(notice.Text, SheetColors.Ink, 9.5, style.Main.CodeInk)
                    ]), style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.35) }),
                    new PdfPanelStyle
                    {
                        Background = notice.Tint, LeftBorder = new PdfPanelBorder { Color = notice.Color, Width = SheetColors.Pt(3) },
                        CornerRadius = SheetColors.Pt(3), Padding = SheetColors.Insets(12, 8),
                        SpacingBefore = SheetColors.Pt(4), SpacingAfter = SheetColors.Pt(12), KeepTogether = true
                    });

            if (style.Facts.Count > 0)
                c.KeyValueTable([.. style.Facts.Select(f => PdfKeyValueRow.Rich(
                        [PdfTextRun.Create(f.Label, SheetColors.Muted, SheetColors.Pt(8.5)).Bold()],
                        f.Link is { } link
                            ? [PdfTextRun.Link(f.Value, link, SheetColors.Blue, false, fontSize: SheetColors.Pt(9.5))]
                            : inline.Runs(f.Value, SheetColors.Ink, 9.5, style.Main.CodeInk)))],
                    style: new PdfTableStyle
                    {
                        BorderColor = SheetColors.Rule, BorderWidth = SheetColors.Pt(0.6), RowSeparatorColor = SheetColors.Rule, RowSeparatorWidth = SheetColors.Pt(0.6),
                        BodyColumnFills = [SheetColors.Soft, null], ColumnWidths = [SheetColors.Pt(130), null],
                        CellPaddingLeft = SheetColors.Pt(9), CellPaddingRight = SheetColors.Pt(9), CellPaddingTop = SheetColors.Pt(5), CellPaddingBottom = SheetColors.Pt(5), FontSize = SheetColors.Pt(9.5), SpacingAfter = SheetColors.Pt(6), RightAlignNumeric = false
                    });

            if (sheet.Sections.Count == 0) return;
            // Le sommaire, en deux colonnes : chaque ligne, un lien vers sa section
            Kicker(c, style.ContentsTitle, SheetColors.Navy);
            var half = (sheet.Sections.Count + 1) / 2;
            c.Row(r =>
            {
                r.Gap(SheetColors.Pt(12));
                foreach (var column in new[] { sheet.Sections.Take(half).ToList(), sheet.Sections.Skip(half).ToList() })
                    r.RelativeColumn(col => col.Panel(panel =>
                    {
                        foreach (var s in column)
                            panel.Paragraph(p => p.AddRuns(
                            [
                                PdfTextRun.Create(s.Number is { } n ? $"{n}{SheetColors.Nbsp}{SheetColors.Nbsp}" : $"•{SheetColors.Nbsp}{SheetColors.Nbsp}", style.For(s).Color, SheetColors.Pt(8.5)).Bold(),
                                PdfTextRun.LinkToBookmark(SheetInline.Plain(s.Title), Anchor(s), SheetColors.Ink, false, fontSize: SheetColors.Pt(9))
                            ]), style: new PdfParagraphStyle { SpacingAfter = SheetColors.Pt(3.5), LineSpacing = OfficeLineSpacing.Multiple(1.25) });
                    }, new PdfPanelStyle
                    {
                        Background = style.Main.Tint, LeftBorder = new PdfPanelBorder { Color = style.Main.Color, Width = SheetColors.Pt(3) },
                        CornerRadius = SheetColors.Pt(3), Padding = SheetColors.Insets(12, 10)
                    }));
            });
        }

        private static PdfTextRun[] Pill(string text, OfficeColor color) =>
            [PdfTextRun.Create($"{SheetColors.Nbsp}{text}{SheetColors.Nbsp}", SheetColors.White, SheetColors.Pt(7.5), color).Bold()];

        private static string Anchor(SheetSection s) => $"fiche-{s.Index + 1}";

        /// <summary>Un intertitre en petites capitales souligné d'un filet, gardé avec ce qui le suit.</summary>
        private static void Kicker(PdfContentBuilder c, string title, OfficeColor color) =>
            c.Panel(panel => panel.Paragraph(p => p.AddRuns([PdfTextRun.Create(title.ToUpperInvariant(), color, SheetColors.Pt(9)).Bold()]),
                    style: new PdfParagraphStyle { SpacingAfter = SheetColors.Pt(0) }),
                new PdfPanelStyle
                {
                    BottomBorder = new PdfPanelBorder { Color = SheetColors.Rule, Width = SheetColors.Pt(0.8) },
                    Padding = SheetColors.Insets(0, 4), SpacingBefore = SheetColors.Pt(14), SpacingAfter = SheetColors.Pt(9), KeepTogether = true, KeepWithNext = true
                });

        // ─── Une section ─────────────────────────────────────────────────────

        private enum Mode { Normal, Solution, Errors }

        private static void Write(PdfContentBuilder c, SheetSection section, SheetStyle style, SheetInline inline)
        {
            var palette = style.For(section);
            c.Bookmark(Anchor(section));
            var blocks = section.Blocks;
            var start = 0;
            if (section.Number is { } number)
            {
                // Le titre d'une section numérotée : son numéro, son nom, ses repères (niveau, durée, points) et son but
                var meta = blocks.OfType<SheetPara>().FirstOrDefault();
                string[] marks = [];
                var goal = "";
                if (meta != null && blocks.IndexOf(meta) == 0)
                {
                    start = 1;
                    var cut = meta.Text.IndexOf(". ", StringComparison.Ordinal);
                    var head = cut > 0 ? meta.Text[..cut] : meta.Text.TrimEnd('.');
                    goal = cut > 0 ? meta.Text[(cut + 2)..] : "";
                    marks = head.Split(" · ");
                }
                c.Panel(panel =>
                {
                    panel.Paragraph(p =>
                    {
                        p.AddRuns([PdfTextRun.Create($"{style.ItemLabel.ToUpperInvariant()} {number}", palette.Color, SheetColors.Pt(8)).Bold(), PdfTextRun.Create(SheetColors.Nbsp + SheetColors.Nbsp + SheetColors.Nbsp)]);
                        for (var i = 0; i < marks.Length; i++)
                        {
                            if (i > 0) p.AddRuns([PdfTextRun.Create(SheetColors.Nbsp)]);
                            p.AddRuns(Pill(marks[i].Trim().Replace(" ", SheetColors.Nbsp), i == 0 ? palette.Dark : palette.Color));
                        }
                    }, style: new PdfParagraphStyle { SpacingAfter = SheetColors.Pt(3) });
                    panel.Paragraph(p => p.AddRuns(inline.Runs(section.Title, palette.Dark, 16, palette.CodeInk, bold: true)),
                        style: new PdfParagraphStyle { SpacingAfter = SheetColors.Pt(goal.Length > 0 ? 4 : 0), LineSpacing = OfficeLineSpacing.Multiple(1.12) });
                    if (goal.Length > 0)
                        panel.Paragraph(p => p.AddRuns(inline.Runs(goal, SheetColors.Muted, 9, palette.CodeInk)), style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.3) });
                }, new PdfPanelStyle
                {
                    Background = palette.Tint, LeftBorder = new PdfPanelBorder { Color = palette.Color, Width = SheetColors.Pt(4) },
                    CornerRadius = SheetColors.Pt(3), Padding = SheetColors.Insets(14, 8), SpacingAfter = SheetColors.Pt(7), KeepWithNext = true
                });
            }
            else
            {
                c.Panel(panel => panel.Paragraph(p => p.AddRuns(inline.Runs(section.Title, palette.Dark, 14, palette.CodeInk, bold: true)),
                        style: new PdfParagraphStyle { SpacingAfter = SheetColors.Pt(0) }),
                    new PdfPanelStyle
                    {
                        BottomBorder = new PdfPanelBorder { Color = palette.Color, Width = SheetColors.Pt(1.2) },
                        Padding = SheetColors.Insets(0, 5), SpacingBefore = SheetColors.Pt(4), SpacingAfter = SheetColors.Pt(10), KeepTogether = true, KeepWithNext = true
                    });
            }

            var mode = Mode.Normal;
            for (var i = start; i < blocks.Count; i++)
            {
                switch (blocks[i])
                {
                    case SheetHeading h:
                        mode = Mode.Normal;
                        c.Paragraph(p => p.AddRuns(inline.Runs(h.Text, palette.Dark, 11, palette.CodeInk, bold: true)),
                            style: new PdfParagraphStyle { SpacingBefore = SheetColors.Pt(10), SpacingAfter = SheetColors.Pt(5), KeepWithNext = true });
                        break;

                    case SheetPara p when Regex.Match(p.Text, @"^\*\*([^*]+)\*\*(\s*\(.*\))?$") is { Success: true } label:
                    {
                        // Un intertitre : « Tâches », « À conserver », « Erreurs fréquentes »…
                        var name = label.Groups[1].Value.TrimEnd('.');
                        mode = name.Contains("rreur", StringComparison.Ordinal) || name.Contains("istake", StringComparison.Ordinal) ? Mode.Errors
                            : name.Contains("Solution", StringComparison.Ordinal) || name.Contains("commandes", StringComparison.Ordinal) ? Mode.Solution : Mode.Normal;
                        var color = mode == Mode.Errors ? SheetColors.Amber : mode == Mode.Solution ? SheetColors.Green : palette.Color;
                        var suffix = label.Groups[2].Success ? label.Groups[2].Value.Trim() : "";
                        c.Panel(panel => panel.Paragraph(q => q.AddRuns(
                            [
                                PdfTextRun.Create(name.ToUpperInvariant(), color, SheetColors.Pt(8.5)).Bold(),
                                .. suffix.Length > 0 ? new[] { PdfTextRun.Create(SheetColors.Nbsp + SheetColors.Nbsp + suffix, SheetColors.Muted, SheetColors.Pt(8.5)) } : []
                            ]), style: new PdfParagraphStyle { SpacingAfter = SheetColors.Pt(0) }),
                            new PdfPanelStyle
                            {
                                LeftBorder = new PdfPanelBorder { Color = color, Width = SheetColors.Pt(3) },
                                Padding = SheetColors.Insets(7, 1.5), SpacingBefore = SheetColors.Pt(8), SpacingAfter = SheetColors.Pt(4), KeepTogether = true, KeepWithNext = true
                            });
                        break;
                    }

                    case SheetPara p when Regex.Match(p.Text, @"^\*\*([^*]+\.)\*\*\s+(.*)$") is { Success: true } lead:
                        // « Départ. … » : un encadré, gardé avec ce qui suit
                        c.Panel(panel => panel.Paragraph(q => q.AddRuns(
                            [
                                PdfTextRun.Create(lead.Groups[1].Value.TrimEnd('.').ToUpperInvariant() + SheetColors.Nbsp + SheetColors.Nbsp, palette.Dark, SheetColors.Pt(8.5)).Bold(),
                                .. inline.Runs(lead.Groups[2].Value, SheetColors.Ink, 9, palette.CodeInk)
                            ]), style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.28) }),
                            new PdfPanelStyle
                            {
                                Background = SheetColors.Soft, BorderColor = SheetColors.Rule, BorderWidth = SheetColors.Pt(0.6), CornerRadius = SheetColors.Pt(3),
                                Padding = SheetColors.Insets(12, 6), SpacingAfter = SheetColors.Pt(2), KeepTogether = true
                            });
                        break;

                    case SheetPara p:
                        c.Paragraph(q => q.AddRuns(inline.Runs(p.Text, SheetColors.Ink, 9, palette.CodeInk)),
                            style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.28), SpacingAfter = SheetColors.Pt(4.5), KeepWithNext = p.Text.TrimEnd().EndsWith(':') });
                        break;

                    case SheetCode code:
                    {
                        var border = mode == Mode.Solution ? SheetColors.Green : palette.Color;
                        c.Panel(panel =>
                        {
                            foreach (var line in code.Lines)
                            {
                                var comment = line.TrimStart().StartsWith('#');
                                panel.Paragraph(q => q.AddRuns([PdfTextRun.Create(line.Length == 0 ? SheetColors.Nbsp : line.Replace("  ", SheetColors.Nbsp + SheetColors.Nbsp),
                                        comment ? SheetColors.Muted : SheetColors.Ink, SheetColors.Pt(8.1), null, PdfStandardFont.Courier)]),
                                    style: new PdfParagraphStyle { SpacingAfter = SheetColors.Pt(0), LineSpacing = OfficeLineSpacing.Multiple(1.18) });
                            }
                        }, new PdfPanelStyle
                        {
                            Background = SheetColors.CodeBack, LeftBorder = new PdfPanelBorder { Color = border, Width = SheetColors.Pt(2.5) },
                            CornerRadius = SheetColors.Pt(2), Padding = SheetColors.Insets(10, 5.5), SpacingAfter = SheetColors.Pt(6), KeepTogether = true
                        });
                        break;
                    }

                    case SheetTable table:
                        Table(c, table, palette, inline);
                        break;

                    case SheetList list when mode == Mode.Errors:
                        c.Panel(panel => List(panel, list, palette, SheetColors.Amber, inline), new PdfPanelStyle
                        {
                            Background = SheetColors.AmberTint, LeftBorder = new PdfPanelBorder { Color = SheetColors.Amber, Width = SheetColors.Pt(3) },
                            CornerRadius = SheetColors.Pt(3), Padding = SheetColors.Insets(10, 6), SpacingAfter = SheetColors.Pt(6)
                        });
                        break;

                    case SheetList list:
                        List(c, list, palette, palette.Color, inline);
                        break;

                    case SheetImage image:
                        Image(c, image, inline);
                        break;
                }
            }
        }

        /// <summary>
        /// Une capture : à la largeur de la page, sans l'agrandir (au plus 0,6 point par pixel) ni dépasser 340 points de
        /// haut (470 pour une capture haute et étroite) ; centrée, d'un filet fin, et gardée avec sa légende.
        /// </summary>
        private static void Image(PdfContentBuilder c, SheetImage image, SheetInline inline)
        {
            var bytes = File.ReadAllBytes(image.Path);
            if (bytes.Length < 24) return;
            // La taille d'un PNG : largeur et hauteur, sur 4 octets chacune, à partir de l'octet 16 (en-tête IHDR)
            double width = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
            double height = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
            if (width <= 0 || height <= 0) return;
            var innerWidth = ContentWidth - 2;
            var maxHeight = height > 1.5 * width ? 470 : 340;
            var scale = Math.Min(Math.Min(innerWidth / width, maxHeight / height), 0.6);
            var w = width * scale;
            var h = height * scale;
            c.Panel(panel =>
            {
                panel.Row(r =>
                {
                    r.Gap(SheetColors.Pt(0));
                    var margin = Math.Floor((ContentWidth - w - 2) / 2) - 1;
                    if (margin > 1) r.FixedColumn(SheetColors.Pt(margin), _ => { });
                    r.FixedColumn(SheetColors.Pt(w + 2), col => col.Panel(frame => frame.Image(bytes, SheetColors.Pt(w), SheetColors.Pt(h)),
                        new PdfPanelStyle { BorderColor = SheetColors.Hex("#CBD5E1"), BorderWidth = SheetColors.Pt(0.8), Padding = SheetColors.Insets(0, 0) }));
                    if (margin > 1) r.FixedColumn(SheetColors.Pt(margin), _ => { });
                });
                if (image.Caption.Length > 0)
                    panel.Paragraph(p => p.AddRuns(inline.Runs(image.Caption, SheetColors.Muted, 8, SheetColors.Muted, italic: true)),
                        OfficeAlignment.Center, null, new PdfParagraphStyle { SpacingBefore = SheetColors.Pt(4), SpacingAfter = SheetColors.Pt(0), LineSpacing = OfficeLineSpacing.Multiple(1.2) });
            }, new PdfPanelStyle { Padding = SheetColors.Insets(0, 0), SpacingBefore = SheetColors.Pt(4), SpacingAfter = SheetColors.Pt(9), KeepTogether = true });
        }

        private static void List(PdfContentBuilder c, SheetList list, SheetPalette palette, OfficeColor marker, SheetInline inline)
        {
            var items = list.Items.Select(t => new PdfListItem(inline.Runs(t, SheetColors.Ink, 9, palette.CodeInk))).ToList();
            var style = new PdfListStyle { IndentStart = SheetColors.Pt(4), ItemSpacing = SheetColors.Pt(2.5), LineSpacing = OfficeLineSpacing.Multiple(1.24), MarkerColor = marker, MarkerBold = list.Ordered, SpacingAfter = SheetColors.Pt(6) };
            if (list.Ordered) c.NumberedList(items, OfficeAlignment.Left, null, list.Start, style);
            else c.List(items, OfficeAlignment.Left, null, style);
        }

        /// <summary>
        /// Les largeurs des colonnes, comme un navigateur : chacune au moins son plus long mot ; si tout tient sur une ligne,
        /// chacune sa ligne et le reste à la plus longue ; sinon, la place restante partagée selon ce qui manque à chacune.
        /// </summary>
        private static List<OfficeLength?> Widths(SheetTable table, int columns, double size)
        {
            const double padding = 2 * 7 + 3;
            double Width(string text) => text.Length * size * 0.53 + padding;
            var desired = new double[columns];
            var minimum = new double[columns];
            for (var col = 0; col < columns; col++)
            {
                var texts = table.Rows.Select(r => col < r.Length ? SheetInline.Plain(r[col]) : "").ToList();
                desired[col] = texts.Max(Width);
                minimum[col] = Math.Max(34, texts.SelectMany(t => t.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(Width).DefaultIfEmpty(34).Max());
                minimum[col] = Math.Min(minimum[col], desired[col]);
            }
            var result = new double[columns];
            if (desired.Sum() <= ContentWidth)
            {
                Array.Copy(desired, result, columns);
                var widest = Array.IndexOf(desired, desired.Max());
                result[widest] += ContentWidth - desired.Sum();
            }
            else if (minimum.Sum() >= ContentWidth)
                for (var col = 0; col < columns; col++) result[col] = minimum[col] * ContentWidth / minimum.Sum();
            else
            {
                var room = ContentWidth - minimum.Sum();
                var want = Enumerable.Range(0, columns).Sum(i => desired[i] - minimum[i]);
                for (var col = 0; col < columns; col++) result[col] = minimum[col] + room * (desired[col] - minimum[col]) / want;
            }
            return [.. result.Select(w => (OfficeLength?)SheetColors.Pt(Math.Floor(w * 10) / 10))];
        }

        /// <summary>Un tableau : en-tête foncé répété d'une page à l'autre, lignes alternées.</summary>
        private static void Table(PdfContentBuilder c, SheetTable table, SheetPalette palette, SheetInline inline)
        {
            var columns = table.Rows.Max(r => r.Length);
            const double size = 8.3;
            var widths = Widths(table, columns, size);

            var rows = new List<PdfTableCell[]>
            {
                Enumerable.Range(0, columns).Select(i =>
                    PdfTableCell.RichTextCell([PdfTextRun.Create(i < table.Rows[0].Length ? SheetInline.Plain(table.Rows[0][i]) : "", SheetColors.White, SheetColors.Pt(8.5)).Bold()])).ToArray()
            };
            foreach (var row in table.Rows.Skip(1))
                rows.Add(Enumerable.Range(0, columns).Select(i =>
                    PdfTableCell.RichTextCell(i < row.Length && row[i].Length > 0 ? inline.Runs(row[i], SheetColors.Ink, size, palette.CodeInk) : [PdfTextRun.Create(SheetColors.Nbsp)])).ToArray());
            c.Table(rows, new PdfTableOptions
            {
                Style = new PdfTableStyle
                {
                    HeaderRowCount = 1, RepeatHeaderRowCount = 1, HeaderFill = palette.Dark, HeaderTextColor = SheetColors.White, HeaderBold = true, HeaderFontSize = SheetColors.Pt(8.5),
                    BandedRowFill = SheetColors.Soft, BorderColor = SheetColors.Rule, BorderWidth = SheetColors.Pt(0.6), RowSeparatorColor = SheetColors.Rule, RowSeparatorWidth = SheetColors.Pt(0.6),
                    ColumnWidths = widths, CellPaddingLeft = SheetColors.Pt(7), CellPaddingRight = SheetColors.Pt(7), CellPaddingTop = SheetColors.Pt(2.8), CellPaddingBottom = SheetColors.Pt(2.8), FontSize = SheetColors.Pt(size), LineHeight = 1.18,
                    SpacingBefore = SheetColors.Pt(2), SpacingAfter = SheetColors.Pt(7), RightAlignNumeric = false
                }
            });
        }
    }

    /// <summary>Le texte en ligne : gras, code, italique, liens ; la typographie française si la fiche est en français.</summary>
    internal sealed class SheetInline(bool french)
    {
        private static readonly Regex Token = new(@"\*\*(?<b>.+?)\*\*|``\s?(?<c>.+?)\s?``|`(?<c>[^`]+)`|\*(?<i>[^*\s][^*]*?)\*|\[(?<lt>[^\]]+)\]\((?<lu>[^)]+)\)", RegexOptions.Compiled);

        /// <summary>Le texte sans balises, pour mesurer une colonne ou écrire un lien du sommaire.</summary>
        public static string Plain(string text) => Token.Replace(text.Replace("<br>", " "), m =>
            m.Groups["b"].Success ? Plain(m.Groups["b"].Value) : m.Groups["c"].Success ? m.Groups["c"].Value :
            m.Groups["i"].Success ? m.Groups["i"].Value : m.Groups["lt"].Value);

        public List<PdfTextRun> Runs(string text, OfficeColor color, double size, OfficeColor codeInk, bool bold = false, bool italic = false)
        {
            // « <br> » : un retour à la ligne (une cellule à remplir à la main, plus haute)
            if (text.Contains("<br>", StringComparison.Ordinal))
            {
                var parts = text.Split("<br>");
                var lines = new List<PdfTextRun>();
                for (var i = 0; i < parts.Length; i++)
                {
                    if (i > 0) lines.Add(PdfTextRun.LineBreak());
                    lines.AddRange(parts[i].Length > 0 ? Runs(parts[i], color, size, codeInk, bold, italic) : [PdfTextRun.Create(SheetColors.Nbsp, color, SheetColors.Pt(size))]);
                }
                return lines;
            }
            var runs = new List<PdfTextRun>();
            var last = 0;
            foreach (Match m in Token.Matches(text))
            {
                if (m.Index > last) runs.Add(Plain(text[last..m.Index], color, size, bold, italic));
                if (m.Groups["b"].Success) runs.AddRange(Runs(m.Groups["b"].Value, color, size, codeInk, bold: true, italic));
                else if (m.Groups["i"].Success) runs.AddRange(Runs(m.Groups["i"].Value, color, size, codeInk, bold, italic: true));
                else if (m.Groups["c"].Success)
                {
                    var code = Edges(m.Groups["c"].Value);
                    runs.Add(bold ? PdfTextRun.Create(code, codeInk, SheetColors.Pt(size - 0.5), null, PdfStandardFont.Courier).Bold()
                                  : PdfTextRun.Create(code, codeInk, SheetColors.Pt(size - 0.5), null, PdfStandardFont.Courier));
                }
                else runs.Add(PdfTextRun.Link(Edges(m.Groups["lt"].Value), m.Groups["lu"].Value, SheetColors.Blue, false, fontSize: SheetColors.Pt(size)));
                last = m.Index + m.Length;
            }
            if (last < text.Length) runs.Add(Plain(text[last..], color, size, bold, italic));
            return runs;
        }

        private PdfTextRun Plain(string text, OfficeColor color, double size, bool bold, bool italic)
        {
            text = Edges(french ? French(text) : text);
            return bold ? PdfTextRun.Create(text, color, SheetColors.Pt(size)).Bold() : italic ? PdfTextRun.Create(text, color, SheetColors.Pt(size)).Italic() : PdfTextRun.Create(text, color, SheetColors.Pt(size));
        }

        /// <summary>Les espaces de la typographie française : insécables avant : ; ? !, et à l'intérieur des guillemets.</summary>
        private static string French(string text) =>
            Regex.Replace(text, @" (?=[:;?!»])|(?<=«) ", SheetColors.Nbsp);

        /// <summary>Les espaces ordinaires en bord de segment ne s'impriment pas : elles deviennent insécables.</summary>
        private static string Edges(string text)
        {
            if (text.StartsWith(' ')) text = SheetColors.Nbsp + text[1..];
            if (text.EndsWith(' ')) text = text[..^1] + SheetColors.Nbsp;
            return text;
        }
    }
}
