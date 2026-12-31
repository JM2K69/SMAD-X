using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OfficeIMO;
using OfficeIMO.Drawing;
using OfficeIMO.Pdf;
using SMADX.Services;

namespace SMARX.Services
{
    /// <summary>
    /// L'aide-mémoire en Markdown et en PDF, en français ou en anglais : d'où vient le document (SMAR-X, sa version, la
    /// suite SMA-X et son dépôt GitHub), puis les onglets Windows et Linux, abréviations et commandes d'exemple. Le PDF est
    /// mis en page directement, aux couleurs de SMAR-X (comme les fiches des sources de SMAD-X).
    /// </summary>
    public static partial class Glossary
    {
        public const string RepositoryUrl = "https://github.com/JM2K69/SMAD-X";
        public const string DocumentationUrl = "https://jm2k69.github.io/SMAD-X/smar-x/";

        /// <summary>Le nom proposé pour le PDF.</summary>
        public static string PdfFileName(string culture) => Text(culture, "aide-memoire-smar-x.pdf", "smar-x-cheat-sheet.pdf");

        /// <summary>Le bouclier de l'en-tête de SMAR-X, en PNG (rendu par tools/SmarxScreens --logo).</summary>
        public static byte[] Logo()
        {
            using var stream = typeof(Glossary).Assembly.GetManifestResourceStream("Assets/smarx-icon.png")
                ?? throw new InvalidOperationException("Embedded resource Assets/smarx-icon.png is missing");
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }

        /// <summary>L'aide-mémoire en Markdown ; <paramref name="version"/> est celle de SMAR-X, <paramref name="date"/> celle de l'export.</summary>
        public static string Markdown(string culture, string version, DateTime date)
        {
            string T(string fr, string en) => Text(culture, fr, en);
            var lf = Lf.ToString();
            var s = new StringBuilder();
            s.Append("![SMAR-X](data:image/png;base64,").Append(Convert.ToBase64String(Logo())).Append(')').Append(lf).Append(lf);
            s.Append(T("# Aide-mémoire de SMAR-X", "# SMAR-X cheat sheet")).Append(lf).Append(lf);
            var day = date.ToString(T("d MMMM yyyy", "MMMM d, yyyy"), CultureInfo.GetCultureInfo(T("fr-FR", "en-US")));
            s.Append(T($"Extrait de **SMAR-X {version}**, de la suite **SMA-X** (*Simuler, Modéliser, Auditer – eXpert*), le {day}.",
                       $"Taken from **SMAR-X {version}**, part of the **SMA-X** suite (*Simulate, Model, Audit – eXpert*), on {day}."))
                .Append(lf).Append(lf);
            s.Append("- ").Append(T("**Code source et versions** : ", "**Source code and releases**: ")).Append($"[{RepositoryUrl}]({RepositoryUrl})").Append(lf);
            s.Append("- ").Append(T("**Documentation** : ", "**Documentation**: ")).Append($"[{DocumentationUrl}]({DocumentationUrl})").Append(lf).Append(lf);

            foreach (var (title, sections) in new[] { ("Windows", Windows(culture)), ("Linux", Linux(culture)) })
            {
                s.Append("## ").Append(title).Append(lf).Append(lf);
                foreach (var section in sections) Section(s, section, culture);
            }

            s.Append("---").Append(lf).Append(lf);
            s.Append(T($"*Aide-mémoire extrait de la suite SMA-X (SMAR-X {version}) : {RepositoryUrl}*",
                       $"*Cheat sheet taken from the SMA-X suite (SMAR-X {version}): {RepositoryUrl}*")).Append(lf);
            return s.ToString();
        }

        private static void Section(StringBuilder s, GlossarySection section, string culture)
        {
            string T(string fr, string en) => Text(culture, fr, en);
            var lf = Lf.ToString();
            s.Append("### ").Append(section.Title).Append(lf).Append(lf);
            if (section.Intro is { Length: > 0 } intro) s.Append(intro).Append(lf).Append(lf);
            if (section.HasRows)
            {
                var values = section.Rows.Any(r => r.Value != null);
                // Le nom, en gras, ouvre la colonne de l'explication : une colonne à lui seul serait trop étroite
                s.Append(T("| Notation | Ce que cela veut dire |", "| Notation | What it means |")).Append(values ? T(" Valeur |", " Value |") : "").Append(lf);
                s.Append("|---|---|").Append(values ? "---|" : "").Append(lf);
                foreach (var row in section.Rows)
                {
                    var meaning = row.Name.Length > 0 ? $"**{Cell(row.Name)}**{T(" : ", ": ")}{Cell(row.Meaning)}" : Cell(row.Meaning);
                    s.Append("| `").Append(Cell(row.Code)).Append("` | ").Append(meaning).Append(" |");
                    if (values) s.Append(row.Value is { } v ? " `" + v + "` |" : "  |");
                    s.Append(lf);
                }
                s.Append(lf);
            }
            // Ce que fait la commande, puis la commande ; l'équivalent icacls et la commande du module dans un même bloc
            foreach (var command in section.CommandList)
            {
                s.Append(command.Meaning).Append(lf).Append(lf);
                Code(s, command.Icacls is { } icacls ? Lines("# icacls", icacls, "# WindowsAccessControl", command.Command) : command.Command);
            }
        }

        private static void Code(StringBuilder s, string code)
        {
            var lf = Lf.ToString();
            s.Append("```").Append(lf).Append(code).Append(lf).Append("```").Append(lf).Append(lf);
        }

        private static string Cell(string text) => text.Replace("|", "\\|");

        // ─── Le PDF, mis en page aux couleurs de SMAR-X, comme les fiches des sources de SMAD-X ───

        private const double PageWidth = 595.28, PageHeight = 841.89, Side = 50, Band = 64;
        private const double ContentWidth = PageWidth - 2 * Side;

        // La palette : un bandeau bleu nuit qui tire vers le violet, le dégradé bleu → violet du bouclier, des gris d'interface
        private static readonly OfficeColor Navy = Hex("#0E1A3A");
        private static readonly OfficeColor Blue = Hex("#1F6FEB");
        private static readonly OfficeColor Violet = Hex("#8250DF");
        private static readonly OfficeColor Ink = Hex("#1A202C");
        private static readonly OfficeColor Muted = Hex("#64748B");
        private static readonly OfficeColor Rule = Hex("#E2E8F0");
        private static readonly OfficeColor Soft = Hex("#F6F8FB");
        private static readonly OfficeColor CodeBack = Hex("#F3F5F9");
        private static readonly OfficeColor White = Hex("#FFFFFF");
        private static readonly OfficeColor BandText = Hex("#B9C6F0");

        /// <summary>Une partie de l'aide-mémoire : Windows en bleu, Linux en violet, les deux couleurs du bouclier.</summary>
        private sealed record Part(int Number, string Title, string Subtitle, OfficeColor Color, OfficeColor Dark, OfficeColor Tint, OfficeColor CodeInk,
            IReadOnlyList<GlossarySection> Sections);

        private static OfficeColor Hex(string hex) =>
            OfficeColor.FromRgb(Convert.ToByte(hex[1..3], 16), Convert.ToByte(hex[3..5], 16), Convert.ToByte(hex[5..7], 16));

        private static OfficeLength Pt(double points) => OfficeLength.Points(points);

        /// <summary>Les marges intérieures d'un encadré : <paramref name="x"/> à gauche et à droite, <paramref name="y"/> en haut et en bas.</summary>
        private static OfficeInsets Insets(double x, double y) => new(Pt(x), Pt(y), Pt(x), Pt(y));

        /// <summary>Une espace insécable : les espaces ordinaires en bord de segment ne s'impriment pas.</summary>
        private const string Nbsp = "\u00A0";

        /// <summary>
        /// Écrit l'aide-mémoire en PDF. Sur chaque page, un bandeau (le bouclier, « SMAR-X · Aide-mémoire », la version et
        /// la date) et un pied de page (d'où vient le document, la page sur le nombre de pages). La première page présente le
        /// document : pastilles, titre, fiche d'identité, sommaire cliquable et la façon de lire les tableaux. Puis les
        /// parties Windows et Linux, chacune sur une nouvelle page : tableaux à l'en-tête répété sur chaque page, colonnes
        /// ajustées à ce qu'elles contiennent, et chaque commande d'exemple gardée avec la phrase qui l'explique.
        /// </summary>
        public static void SavePdf(string filePath, string culture, string version, DateTime date)
        {
            string T(string fr, string en) => Text(culture, fr, en);
            var directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (directory != null) Directory.CreateDirectory(directory);
            var day = date.ToString(T("d MMMM yyyy", "MMMM d, yyyy"), CultureInfo.GetCultureInfo(T("fr-FR", "en-US")));
            var logo = Logo();
            Part[] parts =
            [
                new(1, "Windows", T("NTFS et partages : droits, drapeaux, identités, icacls, PowerShell et le module WindowsAccessControl",
                                    "NTFS and shares: rights, flags, identities, icacls, PowerShell and the WindowsAccessControl module"),
                    Blue, Hex("#0B3D91"), Hex("#EAF2FE"), Hex("#0B4FB3"), Windows(culture)),
                new(2, "Linux", T("Mode et ACL POSIX : r w x, ls -l, chmod, getfacl et setfacl, umask, comptes et Samba",
                                  "Mode and POSIX ACLs: r w x, ls -l, chmod, getfacl and setfacl, umask, accounts and Samba"),
                    Violet, Hex("#4B2A99"), Hex("#F2ECFD"), Hex("#5B2DB8"), Linux(culture))
            ];

            var document = PdfDocument.Create(MarkdownPdf.NewPdfOptions());
            document.UpdateProperties(new PdfDocumentProperties
            {
                Title = T("Aide-mémoire de SMAR-X", "SMAR-X cheat sheet"),
                Author = $"SMAR-X {version}",
                Subject = T($"Extrait de la suite SMA-X : {RepositoryUrl}", $"Taken from the SMA-X suite: {RepositoryUrl}"),
                Keywords = "SMAR-X, SMA-X, icacls, WindowsAccessControl, PowerShell, chmod, setfacl, getfacl, Samba"
            });
            document.Compose(d => d.Page(page =>
            {
                page.Size(Pt(PageWidth), Pt(PageHeight));
                page.Margin(Pt(Side), Pt(Band + 34), Pt(Side), Pt(64));
                page.DefaultTextStyle(new PdfTextStyle { Font = PdfStandardFont.Helvetica, FontSize = Pt(9.5), Color = Ink });
                page.RegisterEmbeddedFontFallbacks(MarkdownPdf.FontFallbacks);
                page.TextFallbacks();

                // Le bandeau en dégradé, un liseré bleu → violet dessous, un filet au-dessus du pied de page
                page.BackgroundTopBand(Pt(Band), Navy, fillGradient: OfficeLinearGradient.Horizontal(Hex("#0E1A3A"), Hex("#2B2270")));
                page.BackgroundRectangle(Pt(0), Pt(PageHeight - Band - 3), Pt(PageWidth), Pt(3), Blue,
                    fillGradient: OfficeLinearGradient.Horizontal(Hex("#4C9AFF"), Hex("#8250DF")));
                page.BackgroundRectangle(Pt(Side), Pt(46), Pt(ContentWidth), Pt(0.6), Rule);

                page.Header(h => h.Content((PdfContentBuilder c) => c.Row(r =>
                {
                    r.FixedColumn(Pt(40), col => col.Image(logo, Pt(30), Pt(30)));
                    r.RelativeColumn(col => col.Paragraph(p => p.AddRuns(
                    [
                        PdfTextRun.Create("SMAR-X", White, Pt(13)).Bold(), PdfTextRun.LineBreak(),
                        PdfTextRun.Create(T("Aide-mémoire · suite SMA-X", "Cheat sheet · SMA-X suite"), BandText, Pt(8.5))
                    ])));
                    r.RelativeColumn(col => col.Paragraph(p => p.AddRuns(
                    [
                        PdfTextRun.Create(T("Droits Windows et Linux", "Windows and Linux permissions"), White, Pt(9)).Bold(), PdfTextRun.LineBreak(),
                        PdfTextRun.Create(T($"Version {version} · {day}", $"Version {version} · {day}"), BandText, Pt(8))
                    ]), OfficeAlignment.Right), 1.4);
                }), Pt(17)));

                page.Footer(foot =>
                {
                    foot.FontSize(Pt(7.5)).Color(Muted).Offset(Pt(30));
                    foot.Zones(T($"SMAR-X {version} · extrait de la suite SMA-X · github.com/JM2K69/SMAD-X", $"SMAR-X {version} · taken from the SMA-X suite · github.com/JM2K69/SMAD-X"),
                        null!, T("Page {page} / {pages}", "Page {page} / {pages}"));
                });

                page.Content(c =>
                {
                    Cover(c, culture, version, day, parts);
                    foreach (var part in parts)
                    {
                        c.PageBreak();
                        PartTitle(c, culture, part);
                        var index = 0;
                        foreach (var section in part.Sections) Section(c, culture, part, section, ++index);
                    }
                    // D'où vient le document, en fin d'aide-mémoire : un cartouche insécable
                    c.Panel(panel =>
                    {
                        panel.Paragraph(p => p.AddRuns([PdfTextRun.Create(
                                T($"Aide-mémoire extrait de SMAR-X {version}, suite SMA-X (Simuler, Modéliser, Auditer – eXpert), le {day}.",
                                  $"Cheat sheet taken from SMAR-X {version}, SMA-X suite (Simulate, Model, Audit – eXpert), on {day}."), Muted, Pt(8)).Italic()]),
                            style: new PdfParagraphStyle { SpacingAfter = Pt(3), LineSpacing = OfficeLineSpacing.Multiple(1.3) });
                        foreach (var (label, url) in new[] { (T("Code source et versions", "Source code and releases"), RepositoryUrl), ("Documentation", DocumentationUrl) })
                            panel.Paragraph(p => p.AddRuns([PdfTextRun.Create(label + T(" : ", ": "), Muted, Pt(8)).Bold(), PdfTextRun.Link(url, url, Blue, false, fontSize: Pt(8))]),
                                style: new PdfParagraphStyle { SpacingAfter = Pt(1), LineSpacing = OfficeLineSpacing.Multiple(1.3) });
                    }, new PdfPanelStyle
                    {
                        Background = Soft, BorderColor = Rule, BorderWidth = Pt(0.6), CornerRadius = Pt(4),
                        Padding = Insets(12, 9), SpacingBefore = Pt(14), KeepTogether = true
                    });
                });
            }));
            document.Save(filePath);
        }

        /// <summary>
        /// La première page : les pastilles, le titre et ce que contient l'aide-mémoire, sa fiche d'identité, le sommaire
        /// (chaque section, un lien vers sa page) et la façon de lire les tableaux et les exemples.
        /// </summary>
        private static void Cover(PdfContentBuilder c, string culture, string version, string day, IReadOnlyList<Part> parts)
        {
            string T(string fr, string en) => Text(culture, fr, en);
            c.Paragraph(p =>
            {
                p.AddRuns(Pill(T("AIDE-MÉMOIRE", "CHEAT SHEET"), Navy));
                foreach (var part in parts) p.AddRuns([PdfTextRun.Create(Nbsp + Nbsp), .. Pill(part.Title.ToUpperInvariant(), part.Color)]);
            }, style: new PdfParagraphStyle { SpacingAfter = Pt(12) });
            c.Paragraph(p => p.AddRuns([PdfTextRun.Create(T("Aide-mémoire de SMAR-X", "SMAR-X cheat sheet"), Navy, Pt(24)).Bold()]),
                style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.15), SpacingAfter = Pt(6) });
            c.Paragraph(p => p.AddRuns([PdfTextRun.Create(T(
                    "Les droits d'accès sous Windows et sous Linux, tels que les simule SMAR-X : les abréviations et les notations que l'on lit dans les outils, ce qu'elles veulent dire, et des commandes d'exemple pour les poser et les vérifier.",
                    "Access rights on Windows and on Linux, as SMAR-X simulates them: the abbreviations and notations the tools show, what they mean, and example commands to set and check them."),
                    Muted, Pt(10.5))]),
                style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.4), SpacingAfter = Pt(16) });

            // La fiche d'identité
            c.KeyValueTable(
            [
                Fact(T("Logiciel", "Program"), [PdfTextRun.Create($"SMAR-X {version}", Ink, Pt(9.5)),
                    PdfTextRun.Create(T(" · suite SMA-X (Simuler, Modéliser, Auditer – eXpert)", " · SMA-X suite (Simulate, Model, Audit – eXpert)"), Muted, Pt(9.5))]),
                Fact(T("Extrait le", "Taken on"), [PdfTextRun.Create(day, Ink, Pt(9.5))]),
                Fact(T("Code source et versions", "Source code and releases"), [PdfTextRun.Link(RepositoryUrl, RepositoryUrl, Blue, false, fontSize: Pt(9.5))]),
                Fact("Documentation", [PdfTextRun.Link(DocumentationUrl, DocumentationUrl, Blue, false, fontSize: Pt(9.5))])
            ], style: new PdfTableStyle
            {
                BorderColor = Rule, BorderWidth = Pt(0.6), RowSeparatorColor = Rule, RowSeparatorWidth = Pt(0.6),
                BodyColumnFills = [Soft, null], ColumnWidths = [Pt(150), null],
                CellPaddingLeft = Pt(9), CellPaddingRight = Pt(9), CellPaddingTop = Pt(5.5), CellPaddingBottom = Pt(5.5), FontSize = Pt(9.5), SpacingAfter = Pt(6), RightAlignNumeric = false
            });

            // Le sommaire : une colonne par partie, chaque section un lien vers sa page
            Heading(c, T("Sommaire", "Contents"), Navy);
            c.Row(r =>
            {
                r.Gap(Pt(12));
                foreach (var part in parts)
                    r.RelativeColumn(col => col.Panel(panel =>
                    {
                        panel.Paragraph(p => p.AddRuns(
                        [
                            PdfTextRun.Create($"{part.Number}{Nbsp}·{Nbsp}{part.Title}", part.Dark, Pt(11)).Bold()
                        ]), style: new PdfParagraphStyle { SpacingAfter = Pt(6) });
                        var index = 0;
                        foreach (var section in part.Sections)
                        {
                            var number = $"{part.Number}.{++index}";
                            panel.Paragraph(p => p.AddRuns(
                            [
                                PdfTextRun.Create(number + Nbsp + Nbsp, part.Color, Pt(8.5)).Bold(),
                                PdfTextRun.LinkToBookmark(section.Title, Anchor(part, index), Ink, false, fontSize: Pt(9))
                            ]), style: new PdfParagraphStyle { SpacingAfter = Pt(3.5), LineSpacing = OfficeLineSpacing.Multiple(1.25) });
                        }
                    }, new PdfPanelStyle
                    {
                        Background = part.Tint, LeftBorder = new PdfPanelBorder { Color = part.Color, Width = Pt(3) },
                        CornerRadius = Pt(3), Padding = Insets(12, 10)
                    }));
            });

            // Comment lire les tableaux et les exemples
            Heading(c, T("Comment le lire", "How to read it"), Navy);
            c.List(
            [
                Legend(T("Notation", "Notation"), T(" : ce que l'on tape, ou ce qu'affiche l'outil (icacls, ls -l, getfacl).", ": what you type, or what the tool shows (icacls, ls -l, getfacl).")),
                Legend(T("Ce que cela veut dire", "What it means"), T(" : son nom, en gras, puis son effet.", ": its name, in bold, then its effect.")),
                Legend(T("Valeur", "Value"), T(" : le masque d'accès sous Windows (0x1F01FF), le chiffre octal sous Linux (4, 2, 1).", ": the access mask on Windows (0x1F01FF), the octal digit on Linux (4, 2, 1).")),
                Legend(T("Exemples", "Examples"), T(" : chaque commande suit la phrase qui dit ce qu'elle fait ; elles portent sur le serveur d'exemple de SMAR-X.",
                                                     ": each command follows the sentence that says what it does; they use the SMAR-X sample server."))
            ], style: new PdfListStyle { IndentStart = Pt(4), ItemSpacing = Pt(4), LineSpacing = OfficeLineSpacing.Multiple(1.35), MarkerColor = Violet, SpacingAfter = Pt(4) });
        }

        private static PdfListItem Legend(string label, string text) =>
            new PdfListItem([PdfTextRun.Create(label, Ink, Pt(9.5)).Bold(), PdfTextRun.Create(text, Ink, Pt(9.5))]);

        private static PdfKeyValueRow Fact(string label, IEnumerable<PdfTextRun> value) =>
            PdfKeyValueRow.Rich([PdfTextRun.Create(label, Muted, Pt(8.5)).Bold()], value);

        /// <summary>Le nom de la destination d'une section, pour le lien du sommaire.</summary>
        private static string Anchor(Part part, int index) => $"smarx-{part.Number}-{index}";

        /// <summary>Une pastille : le texte en capitales, blanc et gras sur la couleur donnée.</summary>
        private static PdfTextRun[] Pill(string text, OfficeColor color) =>
            [PdfTextRun.Create($"{Nbsp}{text}{Nbsp}", White, Pt(7.5), color).Bold()];

        /// <summary>Un intertitre de la première page : petites capitales soulignées d'un filet, gardé avec ce qui le suit.</summary>
        private static void Heading(PdfContentBuilder c, string title, OfficeColor color) =>
            c.Panel(panel => panel.Paragraph(p => p.AddRuns([PdfTextRun.Create(title.ToUpperInvariant(), color, Pt(9)).Bold()]),
                    style: new PdfParagraphStyle { SpacingAfter = Pt(0) }),
                new PdfPanelStyle
                {
                    BottomBorder = new PdfPanelBorder { Color = Rule, Width = Pt(0.8) },
                    Padding = Insets(0, 4), SpacingBefore = Pt(14), SpacingAfter = Pt(9), KeepTogether = true, KeepWithNext = true
                });

        /// <summary>Le titre d'une partie, en haut de sa page : son numéro, son nom et ce qu'elle couvre, sur un fond à sa couleur.</summary>
        private static void PartTitle(PdfContentBuilder c, string culture, Part part) =>
            c.Panel(panel =>
            {
                panel.Paragraph(p => p.AddRuns([PdfTextRun.Create(Text(culture, $"PARTIE {part.Number}", $"PART {part.Number}"), part.Color, Pt(8)).Bold()]),
                    style: new PdfParagraphStyle { SpacingAfter = Pt(2) });
                panel.Paragraph(p => p.AddRuns([PdfTextRun.Create(part.Title, part.Dark, Pt(20)).Bold()]), style: new PdfParagraphStyle { SpacingAfter = Pt(3) });
                panel.Paragraph(p => p.AddRuns([PdfTextRun.Create(part.Subtitle, Muted, Pt(9.5))]), style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.3) });
            }, new PdfPanelStyle
            {
                Background = part.Tint, LeftBorder = new PdfPanelBorder { Color = part.Color, Width = Pt(4) },
                CornerRadius = Pt(3), Padding = Insets(16, 12), SpacingAfter = Pt(6), KeepWithNext = true
            });

        /// <summary>
        /// Une section : son titre numéroté (la destination du lien du sommaire), son introduction, son tableau, puis ses
        /// commandes d'exemple, chacune dans un bloc insécable avec la phrase qui l'explique.
        /// </summary>
        private static void Section(PdfContentBuilder c, string culture, Part part, GlossarySection section, int index)
        {
            string T(string fr, string en) => Text(culture, fr, en);
            c.Bookmark(Anchor(part, index));
            c.Panel(panel =>
            {
                panel.Paragraph(p => p.AddRuns(
                [
                    PdfTextRun.Create($"{part.Number}.{index}{Nbsp}{Nbsp}", part.Color, Pt(12)).Bold(),
                    PdfTextRun.Create(section.Title, part.Dark, Pt(12)).Bold()
                ]), style: new PdfParagraphStyle { SpacingAfter = Pt(0) });
            }, new PdfPanelStyle
            {
                BottomBorder = new PdfPanelBorder { Color = Rule, Width = Pt(0.8) },
                Padding = Insets(0, 4), SpacingBefore = Pt(16), SpacingAfter = Pt(7), KeepTogether = true, KeepWithNext = true
            });
            if (section.Intro is { Length: > 0 } intro)
                c.Paragraph(p => p.AddRuns([PdfTextRun.Create(intro, Muted, Pt(9.5))]),
                    style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.38), SpacingAfter = Pt(8), KeepWithNext = true });

            if (section.HasRows)
            {
                var values = section.Rows.Any(r => r.Value != null);
                // La colonne de la notation à la largeur de sa plus longue notation (Courier : 0,6 em par caractère)
                // (au moins la largeur de son en-tête, « Notation » en gras)
                var notation = Math.Clamp(section.Rows.Max(r => r.Code.Length) * 8.5 * 0.6 + 20, 64, 245);
                var rows = new List<PdfTableCell[]>
                {
                    Header([T("Notation", "Notation"), T("Ce que cela veut dire", "What it means"), .. values ? [T("Valeur", "Value")] : Array.Empty<string>()])
                };
                foreach (var row in section.Rows)
                {
                    var meaning = row.Name.Length > 0
                        ? new[] { PdfTextRun.Create(row.Name, Ink, Pt(9)).Bold(), PdfTextRun.Create(T(" : ", ": ") + row.Meaning, Ink, Pt(9)) }
                        : [PdfTextRun.Create(row.Meaning, Ink, Pt(9))];
                    var cells = new List<PdfTableCell>
                    {
                        PdfTableCell.RichTextCell([PdfTextRun.Create(row.Code, part.CodeInk, Pt(8.5), null, PdfStandardFont.Courier).Bold()]),
                        PdfTableCell.RichTextCell(meaning)
                    };
                    if (values) cells.Add(PdfTableCell.RichTextCell([PdfTextRun.Create(row.Value ?? "", Muted, Pt(8.5), null, PdfStandardFont.Courier)]));
                    rows.Add([.. cells]);
                }
                c.Table(rows, new PdfTableOptions
                {
                    Style = new PdfTableStyle
                    {
                        HeaderRowCount = 1, RepeatHeaderRowCount = 1, HeaderFill = part.Dark, HeaderTextColor = White, HeaderBold = true, HeaderFontSize = Pt(8.5),
                        BandedRowFill = Soft, BorderColor = Rule, BorderWidth = Pt(0.6), RowSeparatorColor = Rule, RowSeparatorWidth = Pt(0.6),
                        ColumnWidths = values ? [Pt(notation), null, Pt(68)] : [Pt(notation), null],
                        CellPaddingLeft = Pt(8), CellPaddingRight = Pt(8), CellPaddingTop = Pt(5), CellPaddingBottom = Pt(5), FontSize = Pt(9), LineHeight = 1.3, SpacingAfter = Pt(8), RightAlignNumeric = false
                    }
                });
            }

            foreach (var command in section.CommandList)
                c.Panel(block =>
                {
                    block.Paragraph(p => p.AddRuns([PdfTextRun.Create(command.Meaning, Ink, Pt(9.5))]),
                        style: new PdfParagraphStyle { LineSpacing = OfficeLineSpacing.Multiple(1.35), SpacingAfter = Pt(4) });
                    block.Panel(code =>
                    {
                        if (command.Icacls is { } icacls)
                        {
                            CodeLines(code, "# icacls", Muted);
                            CodeLines(code, icacls, Ink);
                            CodeLines(code, "# WindowsAccessControl", Muted);
                        }
                        CodeLines(code, command.Command, Ink);
                    }, new PdfPanelStyle
                    {
                        Background = CodeBack, LeftBorder = new PdfPanelBorder { Color = part.Color, Width = Pt(2.5) },
                        CornerRadius = Pt(2), Padding = Insets(10, 7)
                    });
                }, new PdfPanelStyle { Padding = Insets(0, 0), SpacingAfter = Pt(9), KeepTogether = true });
        }

        private static PdfTableCell[] Header(IEnumerable<string> titles) =>
            [.. titles.Select(t => PdfTableCell.RichTextCell([PdfTextRun.Create(t, White, Pt(8.5)).Bold()]))];

        /// <summary>Les lignes d'une commande, en Courier, telles quelles.</summary>
        private static void CodeLines(PdfContentBuilder c, string code, OfficeColor color)
        {
            foreach (var line in code.Replace("\r\n", "\n").Split('\n'))
                c.Paragraph(p => p.AddRuns([PdfTextRun.Create(line.Length == 0 ? Nbsp : line, color, Pt(8.5), null, PdfStandardFont.Courier)]),
                    style: new PdfParagraphStyle { SpacingAfter = Pt(0), LineSpacing = OfficeLineSpacing.Multiple(1.3) });
        }
    }
}
