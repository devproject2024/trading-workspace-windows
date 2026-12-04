using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.AspNetCore.Builder;

namespace TradingWorkspace;

public partial class MainWindow : Window
{
    private readonly Store store = new();
    private readonly Dictionary<string, Button> nav = new();
    private Preferences settings;
    private WebApplication? bridge;
    private string page = "Home";
    private string batchId = "inbox";
    private string? noteId;
    private StackPanel? noteList;
    private ComboBox? batchPicker;
    private bool refreshing;
    private bool compact;
    private double normalWidth;
    private double normalHeight;
    private WindowState normalState;
    private Action? saveDraft;

    public MainWindow(bool startBridge = true)
    {
        InitializeComponent();
        settings = Store.LoadPreferences();
        ApplyTheme(settings.Theme);
        Topmost = settings.Floating;
        foreach (var (name, icon) in new[] { ("Home","⌂"), ("Notes","▤"), ("Calculators","⊞"), ("Strategies","◇"), ("Saved Img","▧"), ("AI","✦"), ("Settings","⚙") })
        {
            var button = MakeButton(icon + "    " + name, () => Navigate(name));
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Margin = new Thickness(0, 2, 0, 2);
            button.Padding = new Thickness(12, 10, 8, 10);
            Navigation.Children.Add(button);
            nav.Add(name, button);
        }
        Navigate("Home");
        Loaded += async (_, _) =>
        {
            if (!startBridge) return;
            try
            {
                bridge = Bridge.Create(store, settings.PairingKey, () => Dispatcher.BeginInvoke(RefreshFromChrome));
                await bridge.StartAsync();
                StatusLabel.Text = "Chrome bridge ready";
            }
            catch (IOException) { StatusLabel.Text = "Chrome bridge port is in use"; }
        };
        Closing += (_, _) => saveDraft?.Invoke();
        Closed += (_, _) => { if (bridge is not null) bridge.DisposeAsync().AsTask().GetAwaiter().GetResult(); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && saveDraft is not null)
            {
                saveDraft();
                e.Handled = true;
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (page != "Saved Img" || e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control) return;
            PasteImage();
            e.Handled = true;
        };
    }

    private void ApplyTheme(string theme)
    {
        var colors = theme switch
        {
            "Dark" or "Slate" => new[] { "#FCFCFC", "#BDB8B4", "#221D1A", "#1A1614", "#2B2622", "#423B35", "#EA2804" },
            _ => new[] { "#202020", "#646464", "#F3F0E8", "#F9F7F3", "#FFFFFF", "#DFDCD7", "#EA2804" }
        };
        var keys = new[] { "Ink", "Muted", "Side", "Surface", "Card", "Line", "Accent" };
        for (int i = 0; i < keys.Length; i++)
            Resources[keys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
    }

    private void UpdateSettings(Preferences value)
    {
        Store.SavePreferences(value);
        settings = value;
    }

    private Button MakeButton(string title, Action action, bool primary = false)
    {
        var button = new Button { Content = title };
        if (primary)
        {
            button.SetResourceReference(BackgroundProperty, "Accent");
            button.Foreground = Brushes.White;
        }
        button.Click += (_, _) => action();
        return button;
    }

    private TextBlock Text(string content, double size = 14, bool muted = false)
    {
        var label = new TextBlock { Text = content, FontSize = size, TextWrapping = TextWrapping.Wrap };
        if (size >= 23) label.FontFamily = new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Bricolage Grotesque");
        label.SetResourceReference(ForegroundProperty, muted ? "Muted" : "Ink");
        return label;
    }

    private StackPanel Stack() => new();
    private static StackPanel Row() => new() { Orientation = Orientation.Horizontal };
    private static ScrollViewer Scroll(UIElement child) => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private static void Space(Panel panel, double height = 14) => panel.Children.Add(new Border { Height = height });

    private Border Card(UIElement element, double padding = 18)
    {
        var card = new Border { Child = element, CornerRadius = new CornerRadius(16), Padding = new Thickness(padding), BorderThickness = new Thickness(1) };
        card.SetResourceReference(BackgroundProperty, "Card");
        card.SetResourceReference(BorderBrushProperty, "Line");
        return card;
    }

    private void Heading(Panel panel, string title, string? detail = null)
    {
        var heading = Text(title, 34);
        heading.FontWeight = FontWeights.SemiBold;
        panel.Children.Add(heading);
        if (detail is not null)
        {
            Space(panel, 6);
            panel.Children.Add(Text(detail, 14, true));
        }
        Space(panel, 18);
    }

    private void Navigate(string name)
    {
        saveDraft?.Invoke();
        saveDraft = null;
        page = name;
        LocationLabel.Text = name;
        foreach (var (key, button) in nav)
        {
            var selected = key == name;
            button.SetResourceReference(BackgroundProperty, selected ? "Card" : "Side");
            button.SetResourceReference(BorderBrushProperty, selected ? "Line" : "Side");
            button.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }
        FrameworkElement view = name switch
        {
            "Home" => Home(),
            "Notes" => Notes(),
            "Saved Img" => Gallery(),
            "Settings" => Settings(),
            _ => Placeholder(name)
        };
        ContentArea.Content = view;
        if (SystemParameters.ClientAreaAnimation)
        {
            var offset = new TranslateTransform();
            view.RenderTransform = offset;
            offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(5, 0, TimeSpan.FromMilliseconds(200))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            view.BeginAnimation(OpacityProperty, new DoubleAnimation(0.66, 1, TimeSpan.FromMilliseconds(230))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
    }

    private FrameworkElement Home()
    {
        var panel = Stack();
        var hour = DateTime.Now.Hour;
        var greeting = Stack();
        greeting.Children.Add(Text(DateTime.Now.ToString("dddd, d MMMM"), 13, true));
        Space(greeting, 6);
        Heading(greeting, hour < 12 ? "Good morning" : hour < 18 ? "Good afternoon" : "Good evening");
        var heroActions = Row();
        heroActions.Children.Add(MakeButton("Open notes", () => Navigate("Notes"), true));
        heroActions.Children.Add(MakeButton("New note", CreateNote));
        greeting.Children.Add(heroActions);
        var hero = Card(greeting, 24);
        hero.Background = new LinearGradientBrush(((SolidColorBrush)Resources["Side"]).Color,
            ((SolidColorBrush)Resources["Card"]).Color, 24);
        panel.Children.Add(hero);
        Space(panel, 18);
        var shortcuts = Stack();
        shortcuts.Children.Add(Text("Quick access", 21));
        Space(shortcuts);
        var actions = new WrapPanel();
        foreach (var shortcut in settings.Shortcuts) actions.Children.Add(MakeButton(shortcut, () => Navigate(shortcut)));
        actions.Children.Add(MakeButton("Edit shortcuts", () => Navigate("Settings")));
        shortcuts.Children.Add(actions);
        panel.Children.Add(Card(shortcuts));
        Space(panel, 24);
        panel.Children.Add(Text("Recent notes", 23));
        Space(panel);
        var recent = store.Notes().Take(8).ToList();
        if (recent.Count == 0) panel.Children.Add(Card(Text("Create a note or send a ChatGPT lesson to see it here.", 14, true)));
        foreach (var note in recent)
        {
            var button = MakeButton(NoteLabel(note), () => { batchId = note.BatchId; noteId = note.Id; Navigate("Notes"); });
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Margin = new Thickness(0, 0, 0, 7);
            panel.Children.Add(button);
        }
        return Scroll(panel);
    }

    private FrameworkElement Placeholder(string name)
    {
        var panel = Stack();
        Heading(panel, name, "Reserved for a future update.");
        return panel;
    }

    private static string LocalTime(string time) => DateTimeOffset.Parse(time).LocalDateTime.ToString("d MMM yyyy, HH:mm");
    private static string NoteLabel(Note note) => note.Title + "\nEdited " + LocalTime(note.Updated);

    private FrameworkElement Notes()
    {
        var dock = new DockPanel();
        var heading = Stack();
        var controls = Row();
        batchPicker = new ComboBox { Width = 170, Margin = new Thickness(0, 0, 8, 0), DisplayMemberPath = "Name", SelectedValuePath = "Id" };
        controls.Children.Add(batchPicker);
        controls.Children.Add(MakeButton("+ Batch", CreateBatch));
        controls.Children.Add(MakeButton("+ Create", CreateNote, true));
        heading.Children.Add(controls);
        Space(heading);
        DockPanel.SetDock(heading, Dock.Top);
        dock.Children.Add(heading);

        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(compact ? 0 : 210) });
        layout.ColumnDefinitions.Add(new ColumnDefinition());
        noteList = Stack();
        var listScroll = Scroll(noteList);
        listScroll.Margin = new Thickness(0, 0, 12, 0);
        layout.Children.Add(listScroll);
        var notes = store.Notes(batchId);
        var note = notes.FirstOrDefault(item => item.Id == noteId) ?? notes.FirstOrDefault();
        noteId = note?.Id;
        UpdateNoteList(notes);
        var editor = note is null ? Card(Text("Create a note in this batch or import a lesson from Chrome.", 16, true)) : EditNote(note);
        Grid.SetColumn(editor, 1);
        layout.Children.Add(editor);
        dock.Children.Add(layout);

        SetBatches();
        batchPicker.SelectionChanged += (_, _) =>
        {
            if (refreshing || batchPicker.SelectedValue is not string selected || selected == batchId) return;
            batchId = selected;
            noteId = null;
            Navigate("Notes");
        };
        return dock;
    }

    private void SetBatches()
    {
        if (batchPicker is null) return;
        refreshing = true;
        batchPicker.ItemsSource = store.Batches();
        batchPicker.SelectedValue = batchId;
        refreshing = false;
    }

    private void UpdateNoteList(List<Note> notes)
    {
        if (noteList is null) return;
        noteList.Children.Clear();
        foreach (var note in notes)
        {
            var label = Text(NoteLabel(note), 13);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.MaxHeight = 52;
            var button = MakeButton("", () => { noteId = note.Id; Navigate("Notes"); });
            button.Content = label;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Margin = new Thickness(0, 0, 0, 6);
            if (note.Id == noteId) button.SetResourceReference(BorderBrushProperty, "Accent");
            noteList.Children.Add(button);
        }
    }

    private void RefreshFromChrome()
    {
        StatusLabel.Text = "Synced from Chrome";
        if (page == "Home") Navigate("Home");
        if (page != "Notes") return;
        if (noteId is null) { Navigate("Notes"); return; }
        SetBatches();
        UpdateNoteList(store.Notes(batchId));
    }

    private void CreateBatch()
    {
        var panel = new StackPanel { Margin = new Thickness(18) };
        var dialog = new Window { Owner = this, Title = "Create batch", Width = 360, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Content = panel };
        var input = new TextBox { MaxLength = 80 };
        panel.Children.Add(Text("Batch name"));
        Space(panel, 6);
        panel.Children.Add(input);
        Space(panel);
        var submit = MakeButton("Create batch", () =>
        {
            if (string.IsNullOrWhiteSpace(input.Text)) return;
            batchId = store.CreateBatch(input.Text).Id;
            noteId = null;
            dialog.DialogResult = true;
        }, true);
        submit.IsDefault = true;
        panel.Children.Add(submit);
        input.Focus();
        if (dialog.ShowDialog() == true) Navigate("Notes");
    }

    private void CreateNote()
    {
        var now = DateTimeOffset.UtcNow.ToString("O");
        noteId = Guid.NewGuid().ToString();
        store.Save(new(noteId, batchId, "Untitled note", "", "", "", now, now));
        Navigate("Notes");
    }

    private FrameworkElement EditNote(Note note)
    {
        var editor = new DocumentEditor(note, (title, body) =>
        {
            var now = DateTimeOffset.UtcNow.ToString("O");
            store.Save(note with { Title = title, Body = body, Updated = now });
            StatusLabel.Text = "Note saved";
            UpdateNoteList(store.Notes(note.BatchId));
        }, CaptureForNote, bytes => store.AddImage("Note image · " + DateTime.Now.ToString("d MMM, HH:mm"), bytes));
        saveDraft = editor.Save;
        return editor;
    }

    private async System.Threading.Tasks.Task<byte[]?> CaptureForNote()
    {
        Hide();
        try
        {
            await System.Threading.Tasks.Task.Delay(220);
            return ScreenCapture.PickRegion();
        }
        finally { Show(); Activate(); }
    }

    private FrameworkElement Gallery()
    {
        var panel = Stack();
        Heading(panel, "Saved Img", "Capture a screen region or paste an image from your clipboard.");
        var actions = Row();
        actions.Children.Add(MakeButton("Capture region", CaptureRegion, true));
        actions.Children.Add(MakeButton("Paste image", PasteImage));
        panel.Children.Add(actions);
        Space(panel);
        var gallery = new WrapPanel();
        foreach (var item in store.Images())
        {
            var tile = Stack();
            var source = DecodeImage(item.Png, 460);
            var preview = new Image { Source = source, Width = 224, Height = 132, Stretch = Stretch.Uniform };
            var button = MakeButton("", () => ShowImage(item));
            button.Content = preview;
            button.Margin = new Thickness(0);
            tile.Children.Add(button);
            Space(tile, 8);
            tile.Children.Add(Text(item.Name, 12, true));
            var card = Card(tile, 10);
            card.Margin = new Thickness(0, 0, 12, 12);
            gallery.Children.Add(card);
        }
        if (gallery.Children.Count == 0) panel.Children.Add(Card(Text("Your captured and pasted images will appear here.", 14, true)));
        panel.Children.Add(gallery);
        return Scroll(panel);
    }

    private static BitmapImage DecodeImage(byte[] bytes, int width = 0)
    {
        using var stream = new MemoryStream(bytes);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.StreamSource = stream;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.DecodePixelWidth = width;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private void ShowImage(GalleryImage item)
    {
        var view = new Window { Owner = this, Title = item.Name, Width = 900, Height = 650, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new Image { Source = DecodeImage(item.Png), Stretch = Stretch.Uniform } };
        view.ShowDialog();
    }

    private void PasteImage()
    {
        try
        {
            var image = Clipboard.GetImage();
            if (image is null) { StatusLabel.Text = "Clipboard has no image"; return; }
            using var stream = new MemoryStream();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            encoder.Save(stream);
            store.AddImage("Pasted · " + DateTime.Now.ToString("d MMM, HH:mm"), stream.ToArray());
            Navigate("Saved Img");
        }
        catch (System.Runtime.InteropServices.ExternalException) { StatusLabel.Text = "Clipboard is busy. Try pasting again."; }
    }

    private async void CaptureRegion()
    {
        Hide();
        try
        {
            await System.Threading.Tasks.Task.Delay(220);
            var data = ScreenCapture.PickRegion();
            if (data is not null)
                store.AddImage("Capture · " + DateTime.Now.ToString("d MMM, HH:mm"), data);
        }
        catch (System.Runtime.InteropServices.ExternalException) { StatusLabel.Text = "Screen capture unavailable"; }
        finally { Show(); Activate(); }
        Navigate("Saved Img");
    }

    private FrameworkElement Settings()
    {
        var panel = Stack();
        Heading(panel, "Settings");
        var appearance = Stack();
        appearance.Children.Add(Text("Appearance", 22));
        Space(appearance);
        var themes = new ComboBox { ItemsSource = new[] { "Light", "Dark" }, SelectedItem = settings.Theme is "Dark" or "Slate" ? "Dark" : "Light", Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
        themes.SelectionChanged += (_, _) =>
        {
            if (themes.SelectedItem is not string theme) return;
            UpdateSettings(settings with { Theme = theme });
            ApplyTheme(theme);
        };
        appearance.Children.Add(themes);
        Space(appearance);
        var floating = new CheckBox { Content = "Always on top", IsChecked = Topmost };
        floating.SetResourceReference(ForegroundProperty, "Ink");
        floating.Click += (_, _) =>
        {
            Topmost = floating.IsChecked == true;
            UpdateSettings(settings with { Floating = Topmost });
        };
        appearance.Children.Add(floating);
        panel.Children.Add(Card(appearance));
        Space(panel);

        var pairing = Stack();
        pairing.Children.Add(Text("Connect Chrome", 22));
        Space(pairing, 6);
        pairing.Children.Add(Text("Copy the pairing key into the Trading Workspace extension.", 14, true));
        Space(pairing);
        pairing.Children.Add(MakeButton("Copy pairing key", () =>
        {
            Clipboard.SetText(settings.PairingKey);
            StatusLabel.Text = "Pairing key copied";
        }, true));
        panel.Children.Add(Card(pairing));
        Space(panel);

        var shortcuts = Stack();
        shortcuts.Children.Add(Text("Home shortcuts", 22));
        Space(shortcuts);
        foreach (var name in new[] { "Notes", "Saved Img", "Calculators", "Strategies", "AI" })
        {
            var check = new CheckBox { Content = name, IsChecked = settings.Shortcuts.Contains(name), Margin = new Thickness(0, 0, 0, 8) };
            check.SetResourceReference(ForegroundProperty, "Ink");
            check.Click += (_, _) =>
            {
                var values = settings.Shortcuts.Where(item => item != name);
                if (check.IsChecked == true) values = values.Append(name);
                UpdateSettings(settings with { Shortcuts = values.ToArray() });
            };
            shortcuts.Children.Add(check);
        }
        panel.Children.Add(Card(shortcuts));
        return Scroll(panel);
    }

    private void ToggleCompact(object sender, RoutedEventArgs e)
    {
        compact = !compact;
        if (compact)
        {
            normalState = WindowState;
            normalWidth = RestoreBounds.Width;
            normalHeight = RestoreBounds.Height;
            WindowState = WindowState.Normal;
            MinWidth = 450;
            MinHeight = 360;
            Width = 500;
            Height = 600;
            Rail.Visibility = Visibility.Collapsed;
            RailColumn.Width = new GridLength(0);
            CompactButton.Content = "Full workspace";
        }
        else
        {
            MinWidth = 850;
            MinHeight = 560;
            Width = Math.Max(MinWidth, normalWidth);
            Height = Math.Max(MinHeight, normalHeight);
            WindowState = normalState;
            Rail.Visibility = Visibility.Visible;
            RailColumn.Width = new GridLength(224);
            CompactButton.Content = "Compact view";
        }
        Navigate(page);
    }
}
