using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace PlayniteHome
{
    // Wandelt das HTML einer Beschreibung in Textbloecke und Medien um
    internal sealed class HtmlBlocks
    {
        private sealed class Style
        {
            public string Tag;
            public bool Bold;
            public bool Italic;
            public bool Underline;
            public bool Strike;
            public double Size;
            public Brush Color;
            public string Link;
            public TextAlignment Align;

            public Style Copy(string tag)
            {
                var copy = (Style)MemberwiseClone();
                copy.Tag = tag;
                return copy;
            }
        }

        private static readonly string[] BlockTags =
            { "p", "div", "h1", "h2", "h3", "h4", "h5", "h6", "center", "ul", "ol", "li", "blockquote", "table", "tr", "figure" };

        private static readonly string[] VoidTags = { "br", "hr", "img", "meta", "input", "source", "link", "wbr" };

        private readonly Panel host;
        private readonly List<Style> styles = new List<Style> { new Style() };
        private readonly List<int> lists = new List<int>(); // -1 = ungeordnet, sonst Zaehler
        private TextBlock block;
        private bool hasText;
        private bool space = true;
        private bool afterMedia;
        private string bullet;

        private HtmlBlocks(Panel host)
        {
            this.host = host;
        }

        private Style Current
        {
            get { return styles[styles.Count - 1]; }
        }

        // media(tag, istVideo) liefert das Element fuer ein Bild oder Video, sonst null
        public static void Build(string html, Panel host, Func<string, bool, FrameworkElement> media)
        {
            var builder = new HtmlBlocks(host);
            var start = 0;
            foreach (Match match in Regex.Matches(html,
                @"<!--.*?-->|<(script|style)\b.*?</\1\s*>|<video\b.*?</video\s*>|</?[a-zA-Z](?:""[^""]*""|'[^']*'|[^'"">])*>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                builder.Text(html.Substring(start, match.Index - start));
                start = match.Index + match.Length;
                builder.Tag(match.Value, media);
            }

            builder.Text(html.Substring(start));
            builder.Flush(0);
        }

        public static IEnumerable<string> Attributes(string tag, string name)
        {
            return Regex.Matches(tag, @"(?<![\w-])" + name + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'>]+))", RegexOptions.IgnoreCase)
                .Cast<Match>()
                .Select(m => WebUtility.HtmlDecode(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value));
        }

        public static string Attribute(string tag, string name)
        {
            return Attributes(tag, name).FirstOrDefault();
        }

        private void Tag(string tag, Func<string, bool, FrameworkElement> media)
        {
            var match = Regex.Match(tag, @"^<(/?)([a-zA-Z][a-zA-Z0-9]*)");
            if (!match.Success) { return; }

            var closing = match.Groups[1].Value == "/";
            var name = match.Groups[2].Value.ToLowerInvariant();
            if (name == "script" || name == "style") { return; }

            if (name == "img" || name == "video")
            {
                if (closing) { return; }

                var element = media(tag, name == "video");
                if (element == null) { return; }

                var align = Current.Align;
                Flush(0);
                element.HorizontalAlignment = align == TextAlignment.Center ? HorizontalAlignment.Center
                    : align == TextAlignment.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                host.Children.Add(element);
                afterMedia = true;
                return;
            }

            if (name == "br")
            {
                Ensure().Inlines.Add(new LineBreak());
                space = true;
                return;
            }

            if (name == "hr")
            {
                Flush(0);
                var line = new Border { Height = 1, Margin = new Thickness(0, 10, 0, 10), Opacity = 0.5 };
                line.SetResourceReference(Border.BackgroundProperty, "PhMuted");
                host.Children.Add(line);
                return;
            }

            if ((name == "td" || name == "th") && !closing && hasText)
            {
                Append("   ");
            }

            var isBlock = BlockTags.Contains(name);
            if (isBlock)
            {
                Flush(name == "p" || name.Length == 2 && name[0] == 'h' ? 10 : 0);
            }

            if (closing)
            {
                for (var i = styles.Count - 1; i > 0; i--)
                {
                    if (styles[i].Tag == name)
                    {
                        styles.RemoveRange(i, styles.Count - i);
                        break;
                    }
                }

                if ((name == "ul" || name == "ol") && lists.Count > 0) { lists.RemoveAt(lists.Count - 1); }
                if (name == "li") { bullet = null; }
                return;
            }

            if (VoidTags.Contains(name) || tag.EndsWith("/>")) { return; }

            // Ein neuer Absatz oder Listenpunkt beendet den vorherigen
            if ((name == "p" || name == "li") && Current.Tag == name) { styles.RemoveAt(styles.Count - 1); }

            if (name == "ul") { lists.Add(-1); }
            if (name == "ol") { lists.Add(0); }
            if (name == "li")
            {
                if (lists.Count > 0 && lists[lists.Count - 1] >= 0)
                {
                    lists[lists.Count - 1]++;
                    bullet = lists[lists.Count - 1] + ". ";
                }
                else
                {
                    bullet = "\u2022 ";
                }
            }

            styles.Add(Apply(Current.Copy(name), name, tag));
        }

        private static Style Apply(Style style, string name, string tag)
        {
            if (name == "b" || name == "strong" || name == "th") { style.Bold = true; }
            if (name == "i" || name == "em") { style.Italic = true; }
            if (name == "u" || name == "ins") { style.Underline = true; }
            if (name == "s" || name == "strike" || name == "del") { style.Strike = true; }
            if (name == "center") { style.Align = TextAlignment.Center; }
            if (name == "h1") { style.Bold = true; style.Size = 20; }
            if (name == "h2") { style.Bold = true; style.Size = 17; }
            if (name == "h3") { style.Bold = true; style.Size = 15; }
            if (name == "h4" || name == "h5" || name == "h6") { style.Bold = true; }
            if (name == "a") { style.Link = Attribute(tag, "href"); }
            if (name == "font") { style.Color = Parse(Attribute(tag, "color")) ?? style.Color; }

            var align = (Attribute(tag, "align") ?? "") + ";" + Css(tag, "text-align");
            if (align.IndexOf("center", StringComparison.OrdinalIgnoreCase) >= 0) { style.Align = TextAlignment.Center; }
            else if (align.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0) { style.Align = TextAlignment.Right; }
            else if (align.IndexOf("justify", StringComparison.OrdinalIgnoreCase) >= 0) { style.Align = TextAlignment.Justify; }

            style.Color = Parse(Css(tag, "color")) ?? style.Color;
            if (Css(tag, "font-weight").StartsWith("bold", StringComparison.OrdinalIgnoreCase)) { style.Bold = true; }
            if (Css(tag, "font-style").StartsWith("italic", StringComparison.OrdinalIgnoreCase)) { style.Italic = true; }
            if (Css(tag, "text-decoration").StartsWith("underline", StringComparison.OrdinalIgnoreCase)) { style.Underline = true; }

            return style;
        }

        private static string Css(string tag, string property)
        {
            var match = Regex.Match(Attribute(tag, "style") ?? "", @"(?:^|;)\s*" + property + @"\s*:\s*([^;]+)", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value.Trim() : "";
        }

        private static Brush Parse(string color)
        {
            if (string.IsNullOrEmpty(color)) { return null; }

            try
            {
                return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            }
            catch (FormatException)
            {
                return null;
            }
        }

        private void Text(string html)
        {
            // Mehrere Leerzeichen und Zeilenumbrueche zaehlen wie im Browser als eines
            var text = WebUtility.HtmlDecode(Regex.Replace(html, @"[ \t\r\n\f]+", " "));
            if (space) { text = text.TrimStart(' '); }
            if (text.Length == 0) { return; }

            // Reine Leerzeichen erzeugen keinen eigenen Block
            if (!hasText && text.Trim().Length == 0) { return; }

            Append(text);
        }

        private TextBlock Ensure()
        {
            if (block == null)
            {
                block = new TextBlock { TextWrapping = TextWrapping.Wrap };
            }

            return block;
        }

        private void Append(string text)
        {
            var target = Ensure();
            if (!hasText)
            {
                target.TextAlignment = Current.Align;
                if (lists.Count > 0) { target.Margin = new Thickness(14 * lists.Count, 0, 0, 2); }
                if (bullet != null)
                {
                    target.Inlines.Add(new Run(bullet));
                    bullet = null;
                }
            }

            var style = Current;
            var run = new Run(text);
            if (style.Bold) { run.FontWeight = FontWeights.Bold; }
            if (style.Italic) { run.FontStyle = FontStyles.Italic; }
            if (style.Size > 0) { run.FontSize = style.Size; }
            if (style.Color != null) { run.Foreground = style.Color; }

            var decorations = new TextDecorationCollection();
            if (style.Underline) { decorations.Add(TextDecorations.Underline); }
            if (style.Strike) { decorations.Add(TextDecorations.Strikethrough); }
            if (decorations.Count > 0) { run.TextDecorations = decorations; }

            Uri uri;
            if (style.Link != null && Uri.TryCreate(style.Link, UriKind.Absolute, out uri) && (uri.Scheme == "http" || uri.Scheme == "https"))
            {
                var link = new Hyperlink(run) { ToolTip = uri.AbsoluteUri };
                link.SetResourceReference(TextElement.ForegroundProperty, "PhAccent");
                link.Click += (s, e) =>
                {
                    try
                    {
                        Process.Start(uri.AbsoluteUri);
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, "Playnite Home");
                    }
                };
                target.Inlines.Add(link);
            }
            else
            {
                target.Inlines.Add(run);
            }

            hasText = true;
            space = text.EndsWith(" ");
        }

        private void Flush(double spacing)
        {
            if (block != null)
            {
                // Umbrueche direkt nach oder vor Medien wirken im Browser schmaler
                if (afterMedia && block.Inlines.FirstInline is LineBreak) { block.Inlines.Remove(block.Inlines.FirstInline); }
                if (block.Inlines.LastInline is LineBreak) { block.Inlines.Remove(block.Inlines.LastInline); }

                if (hasText)
                {
                    var margin = block.Margin;
                    margin.Bottom = Math.Max(margin.Bottom, spacing);
                    block.Margin = margin;
                    host.Children.Add(block);
                    afterMedia = false;
                }
                else if (block.Inlines.Count > 0 && host.Children.Count > 0)
                {
                    host.Children.Add(new Border { Height = 8 * Math.Min(block.Inlines.Count, 3) });
                }
            }

            block = null;
            hasText = false;
            space = true;
        }
    }
}
