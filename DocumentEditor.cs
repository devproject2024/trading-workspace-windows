using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TradingWorkspace;

internal sealed class DocumentEditor : DockPanel
{
    private readonly RichTextBox editor;
    private readonly TextBox title;
    private readonly TextBlock status;
    private readonly Action<string, string> save;
    private readonly Func<System.Threading.Tasks.Task<byte[]?>> capture;
    private readonly Action<byte[]> saveImage;
    private string lastTitle;
    private bool changed;

    public DocumentEditor(Note note, Action<string, string> save, Func<System.Threading.Tasks.Task<byte[]?>> capture, Action<byte[]> saveImage)
    {
        this.save = save;
        this.capture = capture;
        this.saveImage = saveImage;
        lastTitle = note.Title;
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        var identity = new StackPanel();
        header.Children.Add(identity);
        title = new TextBox { Text = note.Title, FontSize = 24, FontWeight = FontWeights.SemiBold, MaxLength = 200, BorderThickness = new Thickness(0), Padding = new Thickness(4) };
        identity.Children.Add(title);
        status = new TextBlock { Text = "Created " + DateTimeOffset.Parse(note.Created).ToLocalTime().ToString("d MMM yyyy, HH:mm") + "  ·  Edited " + DateTimeOffset.Parse(note.Updated).ToLocalTime().ToString("d MMM yyyy, HH:mm"), FontSize = 12, Margin = new Thickness(4, 4, 0, 0) };
        status.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        identity.Children.Add(status);
        SetDock(header, Dock.Top);
        Children.Add(header);

        var toolbar = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 7, 2, 1), Margin = new Thickness(0, 0, 0, 14) };
        toolbar.SetResourceReference(BackgroundProperty, "Side");
        var ribbon = new WrapPanel();
        toolbar.Child = ribbon;
        SetDock(toolbar, Dock.Top);
        Children.Add(toolbar);
        editor = new RichTextBox
        {
            Document = Load(note), AcceptsTab = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            BorderThickness = new Thickness(0), Padding = new Thickness(32, 20, 32, 28), IsDocumentEnabled = true,
            SelectionBrush = new SolidColorBrush(Color.FromArgb(90, 59, 130, 246))
        };
        editor.SetResourceReference(BackgroundProperty, "Card");
        editor.SetResourceReference(Control.ForegroundProperty, "Ink");
        editor.Document.FontFamily = new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Inter");
        editor.Document.FontSize = 16;
        editor.Document.ColumnWidth = double.PositiveInfinity;
        editor.Document.PagePadding = new Thickness(8);
        editor.Document.LineHeight = 25;
        editor.TextChanged += (_, _) => { changed = true; status.Text = "Unsaved changes · Ctrl+S to save"; };

        Command(ribbon, "↶", ApplicationCommands.Undo, "Undo");
        Command(ribbon, "↷", ApplicationCommands.Redo, "Redo");
        Command(ribbon, "B", EditingCommands.ToggleBold, "Bold · Ctrl+B");
        Command(ribbon, "I", EditingCommands.ToggleItalic, "Italic · Ctrl+I");
        Command(ribbon, "U", EditingCommands.ToggleUnderline, "Underline · Ctrl+U");
        Command(ribbon, "• List", EditingCommands.ToggleBullets, "Bullet list");
        Command(ribbon, "1. List", EditingCommands.ToggleNumbering, "Numbered list");
        Command(ribbon, "Left", EditingCommands.AlignLeft, "Align left");
        Command(ribbon, "Center", EditingCommands.AlignCenter, "Align center");
        Command(ribbon, "Right", EditingCommands.AlignRight, "Align right");
        Command(ribbon, "Indent", EditingCommands.IncreaseIndentation, "Increase indent");
        Command(ribbon, "Outdent", EditingCommands.DecreaseIndentation, "Decrease indent");
        var family = new ComboBox { ItemsSource = new[] { "Inter", "Segoe UI", "Georgia", "JetBrains Mono", "Consolas" }, SelectedIndex = 0, Width = 122, Margin = new Thickness(0, 0, 8, 8) };
        family.SelectionChanged += (_, _) => Apply(TextElement.FontFamilyProperty, new FontFamily((string)family.SelectedItem));
        ribbon.Children.Add(family);
        var size = new ComboBox { ItemsSource = new[] { 12, 14, 16, 18, 20, 24, 30, 36, 48 }, SelectedItem = 16, Width = 60, Margin = new Thickness(0, 0, 8, 8) };
        size.SelectionChanged += (_, _) => Apply(TextElement.FontSizeProperty, Convert.ToDouble(size.SelectedItem));
        ribbon.Children.Add(size);
        var heading = new ComboBox { ItemsSource = new[] { "Paragraph", "Heading 1", "Heading 2", "Heading 3" }, SelectedIndex = 0, Width = 116, Margin = new Thickness(0, 0, 8, 8) };
        heading.SelectionChanged += (_, _) =>
        {
            var paragraph = editor.CaretPosition.Paragraph;
            if (paragraph is null) return;
            paragraph.FontSize = heading.SelectedIndex switch { 1 => 34, 2 => 26, 3 => 20, _ => 16 };
            paragraph.FontWeight = heading.SelectedIndex == 0 ? FontWeights.Normal : FontWeights.SemiBold;
            changed = true;
            editor.Focus();
        };
        ribbon.Children.Add(heading);
        var colors = new ComboBox { ItemsSource = new[] { "Text color", "Ink", "Orange", "Green", "Blue" }, SelectedIndex = 0, Width = 108, Margin = new Thickness(0, 0, 8, 8) };
        colors.SelectionChanged += (_, _) =>
        {
            if (colors.SelectedIndex == 0) return;
            var color = colors.SelectedIndex switch { 2 => "#ea2804", 3 => "#2b9a66", 4 => "#2563eb", _ => ((SolidColorBrush)FindResource("Ink")).Color.ToString() };
            Apply(TextElement.ForegroundProperty, new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)));
        };
        ribbon.Children.Add(colors);
        Button(ribbon, "Highlight", () => Apply(TextElement.BackgroundProperty, new SolidColorBrush(Color.FromRgb(255, 222, 130))));
        Button(ribbon, "Table", InsertTable);
        Button(ribbon, "Image", InsertFile);
        Button(ribbon, "Paste image", () => { if (Clipboard.GetImage() is BitmapSource image) AddImage(Encode(image)); });
        Button(actions, "Capture", async () =>
        {
            try { var bytes = await this.capture(); if (bytes is not null) AddImage(bytes); }
            catch (Exception error) when (error is System.Runtime.InteropServices.ExternalException or IOException)
            { MessageBox.Show("Capture could not finish. " + error.Message, "Trading Workspace"); }
        });
        Button(ribbon, "Print / PDF", Print);
        if (Uri.TryCreate(note.Source, UriKind.Absolute, out var source) && source.Scheme == "https")
            Button(ribbon, "Source chat", () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(source.AbsoluteUri) { UseShellExecute = true }));
        Button(actions, "Save", Save);

        var canvas = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 16, 0) };
        canvas.SetResourceReference(BackgroundProperty, "Side");
        var sheet = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), MaxWidth = 870, ClipToBounds = true, Child = editor };
        sheet.SetResourceReference(Border.BorderBrushProperty, "Line");
        sheet.SetResourceReference(BackgroundProperty, "Card");
        canvas.Child = sheet;
        Children.Add(canvas);
        DataObject.AddPastingHandler(editor, (_, args) =>
        {
            if (!args.SourceDataObject.GetDataPresent(DataFormats.Bitmap)) return;
            if (args.SourceDataObject.GetData(DataFormats.Bitmap) is not BitmapSource bitmap) return;
            AddImage(Encode(bitmap));
            args.CancelCommand();
        });
    }

    private static FlowDocument Load(Note note)
    {
        if (note.Body.StartsWith("rtf:v1:"))
        {
            try
            {
                var doc = new FlowDocument();
                using var stream = new MemoryStream(Convert.FromBase64String(note.Body[7..]));
                new TextRange(doc.ContentStart, doc.ContentEnd).Load(stream, DataFormats.Rtf);
                return doc;
            }
            catch (Exception error) when (error is FormatException or ArgumentException or IOException) { }
        }
        var document = note.Rich.Length > 0 ? RichNote.Render(note.Rich) : new FlowDocument();
        if (note.Body.Length > 0 && !note.Body.StartsWith("rtf:v1:")) document.Blocks.Add(new Paragraph(new Run(note.Body)));
        return document;
    }

    private void Apply(DependencyProperty property, object value)
    {
        editor.Selection.ApplyPropertyValue(property, value);
        editor.Focus();
    }

    private void Command(Panel ribbon, string label, RoutedCommand command, string tooltip)
    {
        var button = new Button { Content = label, Command = command, CommandTarget = editor, ToolTip = tooltip, Focusable = false, Margin = new Thickness(0, 0, 5, 6), Padding = new Thickness(9, 6, 9, 6), FontSize = 13 };
        if (label == "B") button.FontWeight = FontWeights.Bold;
        if (label == "I") button.FontStyle = FontStyles.Italic;
        ribbon.Children.Add(button);
    }

    private static void Button(Panel ribbon, string label, Action action)
    {
        var button = new Button { Content = label, Focusable = false, Margin = new Thickness(0, 0, 5, 6), Padding = new Thickness(10, 6, 10, 6), FontSize = 13 };
        if (label == "Save")
        {
            button.SetResourceReference(BackgroundProperty, "Accent");
            button.Foreground = Brushes.White;
        }
        button.Click += (_, _) => action();
        ribbon.Children.Add(button);
    }

    public void Save()
    {
        var nextTitle = string.IsNullOrWhiteSpace(title.Text) ? "Untitled note" : title.Text.Trim();
        if (!changed && nextTitle == lastTitle) return;
        using var stream = new MemoryStream();
        new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd).Save(stream, DataFormats.Rtf);
        var body = "rtf:v1:" + Convert.ToBase64String(stream.ToArray());
        save(nextTitle, body);
        lastTitle = nextTitle;
        changed = false;
        status.Text = "Saved " + DateTime.Now.ToString("d MMM yyyy, HH:mm");
    }

    private void InsertTable()
    {
        var table = new Table { CellSpacing = 0 };
        var rows = new TableRowGroup();
        for (int row = 0; row < 3; row++)
        {
            var item = new TableRow();
            for (int col = 0; col < 3; col++) item.Cells.Add(new TableCell(new Paragraph(new Run(row == 0 ? "Heading" : "Text"))) { Padding = new Thickness(8), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0.5) });
            rows.Rows.Add(item);
        }
        table.RowGroups.Add(rows);
        var anchor = editor.CaretPosition.Paragraph;
        if (anchor?.Parent is FlowDocument) editor.Document.Blocks.InsertAfter(anchor, table);
        else editor.Document.Blocks.Add(table);
        changed = true;
    }

    private void InsertFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog() == true)
        {
            var bitmap = new BitmapImage(new Uri(dialog.FileName));
            AddImage(Encode(bitmap));
        }
    }

    private static byte[] Encode(BitmapSource source)
    {
        using var stream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        encoder.Save(stream);
        return stream.ToArray();
    }

    private void AddImage(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var source = new BitmapImage();
        source.BeginInit(); source.StreamSource = stream; source.CacheOption = BitmapCacheOption.OnLoad; source.EndInit();
        var image = new Image { Source = source, Width = Math.Min(640, source.Width), Stretch = Stretch.Uniform };
        new InlineUIContainer(image, editor.CaretPosition);
        saveImage(bytes);
        changed = true;
        editor.Focus();
    }

    private void Print()
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return;
        // Print a detached copy so pagination does not resize the live editor.
        using var stream = new MemoryStream();
        new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd).Save(stream, DataFormats.Rtf);
        stream.Position = 0;
        var copy = new FlowDocument { PageWidth = dialog.PrintableAreaWidth, PageHeight = dialog.PrintableAreaHeight, PagePadding = new Thickness(36), ColumnWidth = double.PositiveInfinity };
        new TextRange(copy.ContentStart, copy.ContentEnd).Load(stream, DataFormats.Rtf);
        dialog.PrintDocument(((IDocumentPaginatorSource)copy).DocumentPaginator, title.Text);
    }
}
