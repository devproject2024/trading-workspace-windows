using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;

namespace TradingWorkspace;

internal static class RichNote
{
    public static FlowDocument Render(string xml)
    {
        var doc = new FlowDocument { FontSize = 15, PagePadding = new Thickness(0) };
        try
        {
            using var input = new StringReader(xml);
            using var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 12_000_000 });
            var root = XElement.Load(reader, LoadOptions.PreserveWhitespace);
            if (root.Descendants().Any(element => element.Ancestors().Skip(50).Any()))
                throw new XmlException("Imported content is nested too deeply.");
            AddBlocks(doc.Blocks, root);
        }
        catch (XmlException)
        {
            doc.Blocks.Clear();
            doc.Blocks.Add(new Paragraph(new Run("This import could not be displayed. Open the source chat to view it.")));
        }
        return doc;
    }

    private static void AddBlocks(BlockCollection blocks, XElement element)
    {
        Paragraph? paragraph = null;
        foreach (var node in element.Nodes())
        {
            if (node is XElement child && child.Name.LocalName is "article" or "section" or "div" or "p" or "h1" or "h2" or "h3"
                or "h4" or "pre" or "blockquote" or "ul" or "ol" or "table" or "hr" or "figure")
            {
                paragraph = null;
                AddBlock(blocks, child);
                continue;
            }
            if (paragraph is null && node is XText text && string.IsNullOrWhiteSpace(text.Value)) continue;
            if (paragraph is null)
            {
                paragraph = new Paragraph();
                blocks.Add(paragraph);
            }
            AddInline(paragraph.Inlines, node);
        }
    }

    private static void AddBlock(BlockCollection blocks, XElement child)
    {
        switch (child.Name.LocalName)
        {
            case "ul":
            case "ol":
                var list = new List { MarkerStyle = child.Name.LocalName == "ol" ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc };
                foreach (var entry in child.Elements("li"))
                {
                    var item = new ListItem();
                    AddBlocks(item.Blocks, entry);
                    list.ListItems.Add(item);
                }
                blocks.Add(list);
                break;
            case "table":
                var table = new Table { CellSpacing = 1 };
                var group = new TableRowGroup();
                foreach (var row in child.Descendants("tr"))
                {
                    var tableRow = new TableRow();
                    foreach (var entry in row.Elements().Where(e => e.Name.LocalName is "td" or "th"))
                    {
                        var cell = new TableCell { Padding = new Thickness(10), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = new SolidColorBrush(Color.FromRgb(175, 168, 160)) };
                        if (entry.Name.LocalName == "th") cell.FontWeight = FontWeights.SemiBold;
                        AddBlocks(cell.Blocks, entry);
                        tableRow.Cells.Add(cell);
                    }
                    group.Rows.Add(tableRow);
                }
                table.RowGroups.Add(group);
                blocks.Add(table);
                break;
            case "pre":
                blocks.Add(new Paragraph(new Run(child.Value)) { FontFamily = new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#JetBrains Mono"), FontSize = 14, Foreground = new SolidColorBrush(Color.FromRgb(252,252,252)), Background = new SolidColorBrush(Color.FromRgb(32,32,32)), Padding = new Thickness(20), Margin = new Thickness(0,12,0,20) });
                break;
            case "article":
            case "section":
            case "div":
            case "figure":
            case "blockquote":
                var section = new Section();
                if (child.Name.LocalName == "article")
                {
                    section.Padding = new Thickness(16);
                    section.Margin = new Thickness(0, 8, 0, 20);
                    section.BorderBrush = new SolidColorBrush(Color.FromArgb(70, 140, 130, 120));
                    section.BorderThickness = new Thickness(0, 0, 0, 1);
                    if ((string?)child.Attribute("data-role") == "user")
                    {
                        section.Background = new SolidColorBrush(Color.FromArgb(25, 140, 130, 120));
                        section.Padding = new Thickness(20);
                    }
                }
                if ((string?)child.Attribute("data-callout") == "true")
                {
                    section.Padding = new Thickness(16);
                    section.BorderBrush = Brushes.Gray;
                    section.BorderThickness = new Thickness(1);
                }
                if (child.Name.LocalName == "blockquote")
                {
                    section.Padding = new Thickness(12, 0, 0, 0);
                    section.BorderBrush = new SolidColorBrush(Color.FromRgb(234,40,4));
                    section.BorderThickness = new Thickness(2, 0, 0, 0);
                }
                AddBlocks(section.Blocks, child);
                blocks.Add(section);
                break;
            default:
                var paragraph = new Paragraph { Margin = new Thickness(0, 3, 0, 10) };
                if (child.Name.LocalName is "h1" or "h2" or "h3" or "h4")
                {
                    paragraph.FontWeight = FontWeights.SemiBold;
                    paragraph.FontSize = child.Name.LocalName == "h1" ? 26 : 20;
                }
                if (child.Name.LocalName == "hr") paragraph.Inlines.Add(new Run("────────"));
                foreach (var node in child.Nodes()) AddInline(paragraph.Inlines, node);
                blocks.Add(paragraph);
                break;
        }
    }

    private static void AddInline(InlineCollection inlines, XNode node)
    {
        if (node is XText text) { inlines.Add(new Run(text.Value)); return; }
        if (node is not XElement element) return;
        switch (element.Name.LocalName)
        {
            case "br":
                inlines.Add(new LineBreak());
                return;
            case "img":
                var src = (string?)element.Attribute("src") ?? "";
                var alt = (string?)element.Attribute("alt") ?? "Image";
                var separator = src.IndexOf(',');
                if (separator > 0 && src[..separator] is "data:image/png;base64" or "data:image/jpeg;base64" &&
                    src.Length < 5_500_000)
                {
                    try
                    {
                        using var stream = new MemoryStream(Convert.FromBase64String(src[(separator + 1)..]));
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.StreamSource = stream;
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.DecodePixelWidth = 960;
                        bitmap.EndInit();
                        var image = new Image { Source = bitmap, Width = Math.Min(640, bitmap.Width), Stretch = Stretch.Uniform, ToolTip = alt + " · Click to enlarge", Cursor = System.Windows.Input.Cursors.Hand };
                        image.MouseLeftButtonUp += (_, _) => new Window { Title = alt, Width = 1000, Height = 720, Content = new Image { Source = bitmap, Stretch = Stretch.Uniform } }.Show();
                        inlines.Add(new InlineUIContainer(image));
                        return;
                    }
                    catch (Exception error) when (error is FormatException or NotSupportedException or IOException or ArgumentException) { }
                }
                inlines.Add(new Run("[" + alt + "]"));
                return;
            default:
                Span span = element.Name.LocalName switch
                {
                    "b" or "strong" => new Bold(),
                    "i" or "em" => new Italic(),
                    "u" => new Underline(),
                    "code" => new Span { FontFamily = new FontFamily("Consolas") },
                    _ => new Span()
                };
                if (element.Name.LocalName == "a" && Uri.TryCreate((string?)element.Attribute("href"), UriKind.Absolute, out var url) && url.Scheme is "http" or "https")
                {
                    var link = new Hyperlink { NavigateUri = url };
                    link.RequestNavigate += (_, args) =>
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
                        args.Handled = true;
                    };
                    span = link;
                }
                foreach (var child in element.Nodes()) AddInline(span.Inlines, child);
                inlines.Add(span);
                break;
        }
    }
}
