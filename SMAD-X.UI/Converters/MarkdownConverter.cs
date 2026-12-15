using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using System;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Layout;
using SMADX.Services;

namespace SMADX.Converters
{
    /// <summary>
    /// Convertisseur avancé pour afficher du Markdown dans Avalonia avec styles riches
    /// </summary>
    public class MarkdownConverter : IValueConverter
    {
        /// <summary>Le thème du rendu en cours : celui de la vue qui se dessine, sinon celui de l'application.</summary>
        [ThreadStatic] private static bool? _renderDark;

        private static bool IsDark =>
            _renderDark ?? ThemeService.Instance.CurrentTheme == Services.AppTheme.Dark;

        /// <summary>
        /// Niveaux de citations imbriquées rendus comme du Markdown ; au-delà, la citation est rendue en texte brut.
        /// Un énoncé piégé (des milliers de « > ») ne fait ainsi ni déborder la pile ni imbriquer des milliers de contrôles.
        /// </summary>
        internal const int MaxQuoteDepth = 5;

        /// <summary>Une ligne plus longue est rendue en texte brut, sans chercher sa mise en forme.</summary>
        internal const int MaxInlineLength = 10_000;

        /// <summary>
        /// Temps total accordé à la recherche de la mise en forme d'un texte (une seconde) ; au-delà, les lignes suivantes
        /// sont rendues en texte brut. Un texte normal y passe quelques millisecondes.
        /// </summary>
        private static readonly long InlineBudget = Stopwatch.Frequency;

        /// <summary>Délai de chaque expression régulière : un texte piégé ne gèle pas l'interface.</summary>
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

        private static readonly Regex SmallHeading = new(@"^#{4,6} ", RegexOptions.None, RegexTimeout);
        private static readonly Regex NumberedItemStart = new(@"^\d+\.\s", RegexOptions.None, RegexTimeout);
        private static readonly Regex NumberedItem = new(@"^(\d+)\.\s(.*)$", RegexOptions.None, RegexTimeout);

        /// <summary>
        /// Ligne de séparation d'un tableau (|---|:--:|). Les groupes atomiques (?>…) gardent le même sens que
        /// ^\s*\|?\s*[-:]+[-| :]*\s*$, sans retour arrière quadratique sur une longue suite d'espaces ou de tirets.
        /// </summary>
        internal static readonly Regex TableSeparator = new(@"^(?>\s*)(?:\|(?>\s*))?[-:](?>[-| :]*)\s*$", RegexOptions.None, RegexTimeout);

        /// <summary>Le temps déjà passé à chercher la mise en forme d'un texte, en ticks de <see cref="Stopwatch"/>.</summary>
        private sealed class Budget
        {
            public long Spent;
            public bool Exhausted => Spent > InlineBudget;
        }

        /// <summary>Le Markdown dans une <see cref="MarkdownView"/>, qui reprend ses couleurs quand le thème change.</summary>
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is string markdown ? new MarkdownView(this, markdown) : new StackPanel();

        /// <summary>Le Markdown rendu dans les couleurs du thème sombre ou clair.</summary>
        internal StackPanel Render(string markdown, bool dark)
        {
            var previous = _renderDark;
            _renderDark = dark;
            try
            {
                return Render(markdown, 0, new Budget());
            }
            finally
            {
                _renderDark = previous;
            }
        }

        /// <summary>Le Markdown rendu en contrôles ; <paramref name="depth"/> compte les citations qui l'entourent.</summary>
        private StackPanel Render(string markdown, int depth, Budget budget)
        {
            if (string.IsNullOrWhiteSpace(markdown))
                return new StackPanel();

            var stackPanel = new StackPanel { Spacing = 8 };
            var lines = markdown.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];

                // Séparateur horizontal (--- ou ***)
                if (line.Trim() == "---" || line.Trim() == "***" || line.Trim() == "___")
                {
                    stackPanel.Children.Add(new Border
                    {
                        Height = 1,
                        Background = new SolidColorBrush(Color.Parse("#888888")),
                        Margin = new Avalonia.Thickness(0, 12, 0, 12)
                    });
                    continue;
                }

                // Titres (# à ######) ; un titre long passe à la ligne
                if (IsMatch(SmallHeading, line))
                {
                    stackPanel.Children.Add(new TextBlock
                    {
                        Text = line.TrimStart('#').Trim(),
                        FontSize = 15,
                        FontWeight = FontWeight.SemiBold,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Avalonia.Thickness(0, 10, 0, 2),
                        Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#7DD3FC" : "#0969DA"))
                    });
                }
                else if (line.StartsWith("### "))
                {
                    stackPanel.Children.Add(new TextBlock
                    {
                        Text = line.Substring(4),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 16,
                        FontWeight = FontWeight.SemiBold,
                        Margin = new Avalonia.Thickness(0, 12, 0, 4),
                        Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#7DD3FC" : "#0969DA"))
                    });
                }
                else if (line.StartsWith("## "))
                {
                    stackPanel.Children.Add(new TextBlock
                    {
                        Text = line.Substring(3),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 18,
                        FontWeight = FontWeight.SemiBold,
                        Margin = new Avalonia.Thickness(0, 14, 0, 4),
                        Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#93C5FD" : "#0969DA"))
                    });
                }
                else if (line.StartsWith("# "))
                {
                    stackPanel.Children.Add(new TextBlock
                    {
                        Text = line.Substring(2),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 22,
                        FontWeight = FontWeight.Bold,
                        Margin = new Avalonia.Thickness(0, 16, 0, 6),
                        Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#BAE6FD" : "#0550AE"))
                    });
                }
                // Citation (>)
                // Citation (>) : les lignes qui se suivent forment un seul encadré ; plusieurs lignes sont rendues comme du
                // Markdown (titres, listes, paragraphes), une seule garde le style d'une citation
                else if (line.TrimStart().StartsWith(">"))
                {
                    var quoted = new System.Collections.Generic.List<string>();
                    while (i < lines.Length && lines[i].TrimStart().StartsWith(">"))
                    {
                        var q = lines[i].TrimStart().Substring(1);
                        quoted.Add(q.StartsWith(" ") ? q.Substring(1) : q);
                        i++;
                    }
                    i--;
                    var single = quoted.Count == 1;
                    stackPanel.Children.Add(new Border
                    {
                        BorderBrush = new SolidColorBrush(Color.Parse(IsDark ? "#4A9EFF" : "#0969DA")),
                        BorderThickness = new Avalonia.Thickness(4, 0, 0, 0),
                        Background = new SolidColorBrush(Color.Parse(IsDark ? "#1A2D3F" : "#F0F8FF")),
                        Padding = new Avalonia.Thickness(12, 8, 12, 8),
                        Margin = new Avalonia.Thickness(0, 4, 0, 4),
                        Child = single ? CreateInlineTextBlock(quoted[0], true, budget)
                            // Trop de citations imbriquées : le reste en texte brut, sans descendre plus loin
                            : depth >= MaxQuoteDepth ? PlainTextBlock(string.Join("\n", quoted), true)
                            : Render(string.Join("\n", quoted), depth + 1, budget)
                    });
                }
                // Listes à puces (- ou *)
                else if (line.TrimStart().StartsWith("- ") || line.TrimStart().StartsWith("* "))
                {
                    var indent = line.Length - line.TrimStart().Length;
                    var text = line.TrimStart().Substring(2);

                    // DockPanel et non StackPanel horizontal : le texte reçoit la largeur restante et passe à la ligne
                    var panel = new DockPanel
                    {
                        Margin = new Avalonia.Thickness(indent * 10 + 10, 2, 0, 2)
                    };

                    panel.Children.Add(new TextBlock
                    {
                        Text = "• ",
                        Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#7DD3FC" : "#0969DA")),
                        FontWeight = FontWeight.Bold,
                        VerticalAlignment = VerticalAlignment.Top,
                        [DockPanel.DockProperty] = Dock.Left
                    });

                    panel.Children.Add(CreateInlineTextBlock(text, false, budget));

                    stackPanel.Children.Add(panel);
                }
                // Listes numérotées
                else if (IsMatch(NumberedItemStart, line.TrimStart()))
                {
                    var indent = line.Length - line.TrimStart().Length;
                    var match = FirstMatch(NumberedItem, line.TrimStart());
                    if (match.Success)
                    {
                        var panel = new DockPanel
                        {
                            Margin = new Avalonia.Thickness(indent * 10 + 10, 2, 0, 2)
                        };

                        panel.Children.Add(new TextBlock
                        {
                            Text = match.Groups[1].Value + ". ",
                            Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#7DD3FC" : "#0969DA")),
                            FontWeight = FontWeight.SemiBold,
                            VerticalAlignment = VerticalAlignment.Top,
                            [DockPanel.DockProperty] = Dock.Left
                        });

                        panel.Children.Add(CreateInlineTextBlock(match.Groups[2].Value, false, budget));

                        stackPanel.Children.Add(panel);
                    }
                }
                // Code block (```)
                else if (line.Trim().StartsWith("```"))
                {
                    var codeLines = new System.Collections.Generic.List<string>();
                    var language = line.Trim().Substring(3).Trim(); // Récupérer le langage optionnel
                    i++; // Skip opening ```
                    while (i < lines.Length && !lines[i].Trim().StartsWith("```"))
                    {
                        codeLines.Add(lines[i]);
                        i++;
                    }

                    var codePanel = new StackPanel();

                    // Si un langage est spécifié, l'afficher
                    if (!string.IsNullOrWhiteSpace(language))
                    {
                        codePanel.Children.Add(new TextBlock
                        {
                            Text = language.ToUpper(),
                            FontSize = 10,
                            FontWeight = FontWeight.SemiBold,
                            Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#A0A0A0" : "#57606A")),
                            Margin = new Avalonia.Thickness(0, 0, 0, 4)
                        });
                    }

                    codePanel.Children.Add(new Border
                    {
                        Background = new SolidColorBrush(Color.Parse(IsDark ? "#1A1A1A" : "#F8F8F8")),
                        BorderBrush = new SolidColorBrush(Color.Parse(IsDark ? "#3F3F46" : "#CCCCCC")),
                        BorderThickness = new Avalonia.Thickness(1),
                        CornerRadius = new Avalonia.CornerRadius(4),
                        Padding = new Avalonia.Thickness(12),
                        Child = CodeWithCopy(string.Join(Environment.NewLine, codeLines))
                    });

                    stackPanel.Children.Add(new Border
                    {
                        Margin = new Avalonia.Thickness(0, 4, 0, 4),
                        Child = codePanel
                    });
                }
                // Ligne vide
                else if (string.IsNullOrWhiteSpace(line))
                {
                    stackPanel.Children.Add(new TextBlock
                    {
                        Text = " ",
                        FontSize = 6
                    });
                }
                // Tableau Markdown (ligne commençant par |)
                else if (line.TrimStart().StartsWith("|"))
                {
                    // Collecter toutes les lignes du tableau
                    var tableLines = new System.Collections.Generic.List<string>();
                    while (i < lines.Length && lines[i].TrimStart().StartsWith("|"))
                    {
                        tableLines.Add(lines[i]);
                        i++;
                    }
                    i--; // on reculera d'un cran car la boucle fait i++

                    stackPanel.Children.Add(BuildTable(tableLines, budget));
                }
                // Texte normal
                else
                {
                    stackPanel.Children.Add(CreateInlineTextBlock(line, false, budget));
                }
            }

            return stackPanel;
        }

        /// <summary>
        /// Construit un Grid Avalonia à partir des lignes d'un tableau Markdown.
        /// </summary>
        private Border BuildTable(System.Collections.Generic.List<string> tableLines, Budget budget)
        {
            // Parser les cellules d'une ligne
            static string[] ParseRow(string line)
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("|")) trimmed = trimmed.Substring(1);
                if (trimmed.EndsWith("|")) trimmed = trimmed.Substring(0, trimmed.Length - 1);
                var cells = trimmed.Split('|');
                for (int k = 0; k < cells.Length; k++) cells[k] = cells[k].Trim();
                return cells;
            }

            // Filtrer la ligne de séparation (|---|---|)
            var dataLines = new System.Collections.Generic.List<string[]>();
            bool isFirstDataRow = true;
            string[]? headers = null;

            foreach (var tl in tableLines)
            {
                if (IsMatch(TableSeparator, tl))
                    continue; // ligne de séparation
                var cells = ParseRow(tl);
                if (isFirstDataRow) { headers = cells; isFirstDataRow = false; }
                else dataLines.Add(cells);
            }

            if (headers == null) headers = Array.Empty<string>();
            int colCount = headers.Length;

            var grid = new Grid { Margin = new Avalonia.Thickness(0, 4, 0, 4) };
            for (int c = 0; c < colCount; c++)
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

            int row = 0;
            // En-tête
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int c = 0; c < colCount; c++)
            {
                var cell = new Border
                {
                    Background = new SolidColorBrush(Color.Parse(IsDark ? "#1A3A52" : "#D0E4F7")),
                    BorderBrush = new SolidColorBrush(Color.Parse(IsDark ? "#3F3F46" : "#AAAAAA")),
                    BorderThickness = new Avalonia.Thickness(1),
                    Padding = new Avalonia.Thickness(8, 4, 8, 4),
                    Child = new TextBlock
                    {
                        Text = c < headers.Length ? headers[c] : "",
                        FontWeight = FontWeight.Bold,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#E8E8E8" : "#1A1A1A"))
                    }
                };
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
            row++;

            // Lignes de données
            foreach (var dataRow in dataLines)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                bool isEven = (row % 2 == 0);
                for (int c = 0; c < colCount; c++)
                {
                    var cell = new Border
                    {
                        Background = new SolidColorBrush(IsDark
                            ? Color.Parse(isEven ? "#252526" : "#2D2D30")
                            : Color.Parse(isEven ? "#F5F9FF" : "#FFFFFF")),
                        BorderBrush = new SolidColorBrush(Color.Parse(IsDark ? "#3F3F46" : "#CCCCCC")),
                        BorderThickness = new Avalonia.Thickness(1),
                        Padding = new Avalonia.Thickness(8, 4, 8, 4),
                        Child = CreateInlineTextBlock(c < dataRow.Length ? dataRow[c] : "", false, budget)
                    };
                    Grid.SetRow(cell, row);
                    Grid.SetColumn(cell, c);
                    grid.Children.Add(cell);
                }
                row++;
            }

            return new Border
            {
                BorderBrush = new SolidColorBrush(Color.Parse(IsDark ? "#3F3F46" : "#AAAAAA")),
                BorderThickness = new Avalonia.Thickness(1),
                CornerRadius = new Avalonia.CornerRadius(4),
                ClipToBounds = true,
                Margin = new Avalonia.Thickness(0, 6, 0, 6),
                Child = grid
            };
        }

        /// <summary>Le code à l'intérieur d'un gras ou d'un italique (sans retour en arrière : linéaire).</summary>
        private static readonly Regex InlineCode = new("`([^`]+)`", RegexOptions.None, RegexTimeout);

        /// <summary>
        /// Gras, italique, code inline et liens. Comme en CommonMark, les tirets bas ne marquent l'emphase
        /// qu'en début et fin de mot : DONT_REQ_PREAUTH ou svc_sql restent du texte.
        /// </summary>
        internal static readonly Regex InlinePattern = new(
            @"(\*\*\*(.+?)\*\*\*)|(\*\*(.+?)\*\*)|(\*(.+?)\*)" +
            @"|((?<![\p{L}\p{N}_])__(?=\S)(.+?)(?<=\S)__(?![\p{L}\p{N}_]))" +
            @"|((?<![\p{L}\p{N}_])_(?=\S)(.+?)(?<=\S)_(?![\p{L}\p{N}_]))" +
            @"|(`(.+?)`)|\[([^\]]+)\]\(((?:[^()\s]|\([^()\s]*\))+)\)",
            RegexOptions.Compiled, RegexTimeout);

        /// <summary>Le motif trouvé dans la ligne, ou false s'il a dépassé son délai.</summary>
        private static bool IsMatch(Regex regex, string text)
        {
            try { return regex.IsMatch(text); }
            catch (RegexMatchTimeoutException) { return false; }
        }

        /// <summary>La correspondance du motif, ou un échec s'il a dépassé son délai.</summary>
        private static Match FirstMatch(Regex regex, string text)
        {
            try { return regex.Match(text); }
            catch (RegexMatchTimeoutException) { return Match.Empty; }
        }

        /// <summary>
        /// La mise en forme d'une ligne (gras, italique, code, liens), ou null pour la rendre en texte brut : ligne de plus
        /// de <see cref="MaxInlineLength"/> caractères, motif qui dépasse son délai, ou temps du texte épuisé.
        /// </summary>
        private static System.Collections.Generic.List<Match>? InlineMatches(string text, Budget budget)
        {
            if (text.Length > MaxInlineLength || budget.Exhausted)
                return null;

            var start = Stopwatch.GetTimestamp();
            try
            {
                var matches = new System.Collections.Generic.List<Match>();
                foreach (Match match in InlinePattern.Matches(text))
                {
                    matches.Add(match);
                    if (budget.Spent + Stopwatch.GetTimestamp() - start > InlineBudget)
                        return null;
                }
                return matches;
            }
            catch (RegexMatchTimeoutException)
            {
                return null;
            }
            finally
            {
                budget.Spent += Stopwatch.GetTimestamp() - start;
            }
        }

        /// <summary>Le TextBlock d'un paragraphe ou d'une citation, sans texte.</summary>
        private static TextBlock NewTextBlock(bool isQuote)
        {
            var textBlock = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Avalonia.Thickness(0, 2, 0, 2),
                Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#E0E0E0" : "#1A1A1A"))
            };

            if (isQuote)
            {
                textBlock.FontStyle = FontStyle.Italic;
                textBlock.Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#A8C7E8" : "#555555"));
            }
            return textBlock;
        }

        /// <summary>Le texte tel quel, sans mise en forme.</summary>
        private static TextBlock PlainTextBlock(string text, bool isQuote)
        {
            var textBlock = NewTextBlock(isQuote);
            textBlock.Text = text;
            return textBlock;
        }

        /// <summary>
        /// Crée un TextBlock avec support du formatage inline (gras, italique, code)
        /// </summary>
        private TextBlock CreateInlineTextBlock(string text, bool isQuote, Budget budget)
        {
            if (InlineMatches(text, budget) is not { } matches)
                return PlainTextBlock(text, isQuote);

            var textBlock = NewTextBlock(isQuote);

            // Utiliser Inlines pour supporter le formatage riche
            var inlines = new Avalonia.Controls.Documents.InlineCollection();

            int lastIndex = 0;

            foreach (var match in matches)
            {
                // Ajouter le texte avant le match
                if (match.Index > lastIndex)
                {
                    var normalText = text.Substring(lastIndex, match.Index - lastIndex);
                    inlines.Add(new Avalonia.Controls.Documents.Run(normalText)
                    {
                        Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#E0E0E0" : "#1A1A1A"))
                    });
                }

                // ***gras et italique***
                if (match.Groups[1].Success)
                    AddEmphasis(inlines, match.Groups[2].Value, FontWeight.Bold, FontStyle.Italic, IsDark ? "#F0F0F0" : "#1A1A1A");
                // **gras**
                else if (match.Groups[3].Success)
                    AddEmphasis(inlines, match.Groups[4].Value, FontWeight.Bold, FontStyle.Normal, IsDark ? "#F0F0F0" : "#1A1A1A");
                // *italique*
                else if (match.Groups[5].Success)
                    AddEmphasis(inlines, match.Groups[6].Value, FontWeight.Normal, FontStyle.Italic, IsDark ? "#E0E0E0" : "#1A1A1A");
                // __gras__
                else if (match.Groups[7].Success)
                    AddEmphasis(inlines, match.Groups[8].Value, FontWeight.Bold, FontStyle.Normal, IsDark ? "#F0F0F0" : "#1A1A1A");
                // _italique_
                else if (match.Groups[9].Success)
                    AddEmphasis(inlines, match.Groups[10].Value, FontWeight.Normal, FontStyle.Italic, IsDark ? "#E0E0E0" : "#1A1A1A");
                // `code inline`
                else if (match.Groups[11].Success)
                    inlines.Add(CodeRun(match.Groups[12].Value, FontWeight.Normal));
                // [lien](url)
                else if (match.Groups[13].Success)
                {
                    inlines.Add(new Avalonia.Controls.Documents.Run(match.Groups[13].Value)
                    {
                        Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#5BB8FF" : "#0066CC")),
                        TextDecorations = Avalonia.Media.TextDecorations.Underline
                    });
                }

                lastIndex = match.Index + match.Length;
            }

            // Ajouter le texte restant
            if (lastIndex < text.Length)
            {
                inlines.Add(new Avalonia.Controls.Documents.Run(text.Substring(lastIndex)));
            }

            // Si aucun formatage, utiliser le texte brut
            if (inlines.Count == 0)
            {
                textBlock.Text = text;
            }
            else
            {
                textBlock.Inlines = inlines;
            }

            return textBlock;
        }

        /// <summary>Du code dans une phrase : police à chasse fixe, sur fond, dans la couleur du code.</summary>
        private static Avalonia.Controls.Documents.Run CodeRun(string code, FontWeight weight) => new(code)
        {
            FontFamily = new FontFamily("Consolas, Courier New, monospace"),
            FontSize = 13,
            FontWeight = weight,
            Background = new SolidColorBrush(Color.Parse(IsDark ? "#2D2D30" : "#F5F5F5")),
            Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#FF7EB3" : "#B3124A"))
        };

        /// <summary>
        /// Un gras ou un italique, et le code qu'il contient : **`&lt;h1&gt;Titre&lt;/h1&gt;`** s'affiche comme du code en
        /// gras, et non avec ses accents graves.
        /// </summary>
        private static void AddEmphasis(Avalonia.Controls.Documents.InlineCollection inlines, string text, FontWeight weight, FontStyle style, string color)
        {
            var last = 0;
            foreach (Match code in InlineCode.Matches(text))
            {
                if (code.Index > last) inlines.Add(EmphasisRun(text[last..code.Index]));
                inlines.Add(CodeRun(code.Groups[1].Value, weight));
                last = code.Index + code.Length;
            }
            if (last < text.Length) inlines.Add(EmphasisRun(text[last..]));

            Avalonia.Controls.Documents.Run EmphasisRun(string part) => new(part)
            {
                FontWeight = weight,
                FontStyle = style,
                Foreground = new SolidColorBrush(Color.Parse(color))
            };
        }

        /// <summary>Un bloc de code, et à sa droite le bouton qui le copie dans le presse-papiers.</summary>
        private static Control CodeWithCopy(string code)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            grid.Children.Add(new ScrollViewer
            {
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                Content = new TextBlock
                {
                    Text = code,
                    FontFamily = new FontFamily("Consolas, Courier New, monospace"),
                    FontSize = 13,
                    TextWrapping = TextWrapping.NoWrap,
                    Foreground = new SolidColorBrush(Color.Parse(IsDark ? "#D4D4D4" : "#1E1E1E"))
                }
            });
            var copy = new SMADX.Controls.CopyButton { Text = code };
            Grid.SetColumn(copy, 1);
            grid.Children.Add(copy);
            return grid;
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Du Markdown rendu, qui se redessine quand le thème change. Ses couleurs sont fixées au rendu : sans cela, un énoncé
    /// ouvert en thème sombre garderait son texte gris clair, et son code sur fond noir, après le passage au thème clair.
    /// </summary>
    public sealed class MarkdownView : Decorator
    {
        private readonly MarkdownConverter _converter;
        private bool _dark;

        /// <summary>Le texte Markdown affiché.</summary>
        public string Markdown { get; }

        internal MarkdownView(MarkdownConverter converter, string markdown)
        {
            _converter = converter;
            Markdown = markdown;
            _dark = ThemeService.Instance.CurrentTheme == AppTheme.Dark;
            Child = converter.Render(markdown, _dark);
            ActualThemeVariantChanged += (_, _) => Refresh();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            Refresh();
        }

        /// <summary>Le rendu refait si le thème de la fenêtre n'est plus celui des couleurs affichées.</summary>
        private void Refresh()
        {
            var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
            if (dark == _dark) return;
            _dark = dark;
            Child = _converter.Render(Markdown, dark);
        }
    }
}
