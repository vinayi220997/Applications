using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;
using Material.Icons.Avalonia;

namespace Ledge.App.Ui;

// =========================================================================== Copy Deck
/// <summary>
/// Copy Deck on the bar: a media-style chip (collect on/off, item count, paste all) and a popup that manages decks
/// and their items. All state lives in <see cref="CopyDeckService"/>.
/// </summary>
public sealed class CopyDeckSill : Sill
{
    public override string Id => "deck";
    public override string Title => "Copy Deck";
    public override MaterialIconKind Icon => MaterialIconKind.CardsOutline;
    public override string Description => "Collect several copies into a deck, reorder them, and paste them all in order.";
    public override bool SensitivePanel => true;
    public override bool IsLive => CopyDeckService.Store.Collecting || CopyDeckService.IsPasting;

    static DeckStore Store => CopyDeckService.Store;
    static readonly IBrush OnBrush = new SolidColorBrush(Color.Parse("#E5484D"));
    static IBrush ErrorBrush => Win11.Brush("LedgeDanger", new SolidColorBrush(Color.Parse("#D13438")));
    const string DragFormat = "ledge-deck-item";

    static string Count(int n) => $"{n} item{(n == 1 ? "" : "s")}";

    // ------------------------------------------------------------------ bar chip

    public override Control CreateInline(bool vertical)
    {
        var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = OnBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0) };
        var count = new TextBlock { FontSize = Ty.X(12), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(2, 0) };
        var toggleIcon = U.Icon(MaterialIconKind.RecordCircleOutline, 16);
        var toggle = new Button { Content = toggleIcon, Padding = new Thickness(6), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        toggle.Click += (_, _) => U.Safe(CopyDeckService.ToggleCollecting);
        var paste = U.IconButton(MaterialIconKind.ContentPaste, "Paste entire deck into the app you were using", () => _ = CopyDeckService.PasteAllAsync(false), 16);
        var panel = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(dot);
        panel.Children.Add(count);
        panel.Children.Add(toggle);
        panel.Children.Add(paste);
        foreach (var b in panel.Children.OfType<Button>()) b.Classes.Add("bar");

        void Refresh()
        {
            var on = Store.Collecting;
            var deck = Store.Current;
            dot.IsVisible = on;
            count.Text = deck.Items.Count.ToString();
            toggleIcon.Kind = on ? MaterialIconKind.StopCircleOutline : MaterialIconKind.RecordCircleOutline;
            if (on) toggleIcon.Foreground = OnBrush; else toggleIcon.ClearValue(MaterialIcon.ForegroundProperty);
            var tip = on ? $"Collecting into {deck.Name}. Click to stop." : $"Start collecting copies into {deck.Name}";
            ToolTip.SetTip(toggle, tip);
            Avalonia.Automation.AutomationProperties.SetName(toggle, tip);
            ToolTip.SetTip(count, $"{deck.Name}: {Count(deck.Items.Count)}");
            paste.IsEnabled = deck.Items.Count > 0 && !CopyDeckService.IsPasting;
        }
        Refresh();
        U.WhileAttached(panel, () => CopyDeckService.Changed += Refresh, () => CopyDeckService.Changed -= Refresh);
        return U.Live(panel, Refresh);
    }

    public override string? BarText => null;

    // ------------------------------------------------------------------ popup

    public override Control CreatePanel()
    {
        var root = new StackPanel { Spacing = 8 };
        var prompt = new StackPanel { Spacing = 6 };      // inline rename / confirm strip
        var list = new StackPanel { Spacing = 6 };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = Ty.X(12) };
        var deckBox = new ComboBox { MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Stretch };
        var collect = new ToggleSwitch { OnContent = "Collecting", OffContent = "Not collecting", MinWidth = 0 };
        var collectNote = U.Caption("");
        var summary = U.Caption("");
        var pasteAll = U.Btn("Paste Entire Deck", () => _ = CopyDeckService.PasteAllAsync(false), MaterialIconKind.ContentPaste, accent: true);
        var pasteNext = U.Btn("Paste next", () => _ = CopyDeckService.PasteNextAsync(false), MaterialIconKind.ArrowRightBoldBoxOutline);
        var asText = U.Btn("Copy all as text", () => _ = CopyDeckService.CopyAllAsTextAsync(), MaterialIconKind.TextBoxMultipleOutline);
        var clear = U.Btn("Clear deck", () => Confirm($"Remove all {Count(Store.Current.Items.Count)} from {Store.Current.Name}?", "Clear", () => Store.Clear(Store.Current.Id)), MaterialIconKind.DeleteSweepOutline);
        var updating = false;
        string? draggingId = null;

        void Confirm(string question, string verb, Action action)
        {
            if (!AppHost.Settings.DeckConfirmDelete) { action(); return; }
            prompt.Children.Clear();
            var yes = U.Btn(verb, () => { prompt.Children.Clear(); action(); }, MaterialIconKind.DeleteOutline);
            yes.Foreground = ErrorBrush;
            var no = U.Btn("Cancel", () => prompt.Children.Clear());
            prompt.Children.Add(U.Card(U.Col(6, U.Text(question + " This can't be undone."), U.Row(6, yes, no))));
        }

        void Rename()
        {
            prompt.Children.Clear();
            var deck = Store.Current;
            var box = U.Input("Deck name", deck.Name);
            void Save() { U.Safe(() => { Store.Rename(deck.Id, box.Text ?? ""); prompt.Children.Clear(); }); }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); else if (e.Key == Key.Escape) prompt.Children.Clear(); };
            prompt.Children.Add(U.Card(U.Col(6, U.Caption("Rename deck"), box, U.Row(6, U.Btn("Save", Save, accent: true), U.Btn("Cancel", () => prompt.Children.Clear())))));
            box.AttachedToVisualTree += (_, _) => { box.Focus(); box.SelectAll(); };
        }

        deckBox.SelectionChanged += (_, _) =>
        {
            if (updating || deckBox.SelectedIndex < 0 || deckBox.SelectedIndex >= Store.Decks.Count) return;
            U.Safe(() => Store.Select(Store.Decks[deckBox.SelectedIndex].Id));
        };
        collect.IsCheckedChanged += (_, _) =>
        {
            if (updating) return;
            if (collect.IsChecked == true != Store.Collecting) U.Safe(CopyDeckService.ToggleCollecting);
        };

        // Only "new deck" stays visible; everything used less often lives in the "…" menu.
        var moreBtn = U.IconButton(MaterialIconKind.DotsHorizontal, "More deck actions", () => { }, 18);
        moreBtn.Click += (_, _) =>
        {
            MenuItem Mi(string header, Action a, bool enabled = true) { var m = new MenuItem { Header = header, IsEnabled = enabled }; m.Click += (_, _) => U.Safe(a); return m; }
            var deck = Store.Current;
            var has = deck.Items.Count > 0 && !CopyDeckService.IsPasting;
            new ContextMenu
            {
                Items =
                {
                    Mi("Rename deck…", Rename),
                    Mi(Store.DefaultId == deck.Id ? "Stop using as default deck" : "Use as default deck", () => Store.SetDefault(Store.DefaultId == deck.Id ? null : deck.Id)),
                    Mi("Delete deck…", () => Confirm(Store.Decks.Count == 1 ? $"{deck.Name} is your only deck, so it will be emptied instead of deleted." : $"Delete {deck.Name} and its {Count(deck.Items.Count)}?",
                        "Delete", () => Store.Delete(deck.Id))),
                    new Separator(),
                    Mi("Copy all as text", () => _ = CopyDeckService.CopyAllAsTextAsync(), has),
                    Mi("Clear deck…", () => Confirm($"Remove all {Count(deck.Items.Count)} from {deck.Name}?", "Clear", () => Store.Clear(deck.Id)), has),
                },
            }.Open(moreBtn);
        };
        var deckButtons = U.Row(0, U.IconButton(MaterialIconKind.Plus, "New deck", () => U.Safe(() => Store.Create()), 18), moreBtn);

        Control ItemCard(ClipItem item, int index, int total, int next)
        {
            Control preview;
            if (item.Kind == ClipKind.Image && item.ImageFile != null)
                preview = U.Col(2,
                    new Image { Source = U.ImageFile(Path.Combine(Store.ImageDir, item.ImageFile)), MaxHeight = 72, MaxWidth = 240, HorizontalAlignment = HorizontalAlignment.Left },
                    U.Caption($"Image {item.ImageWidth}×{item.ImageHeight}"));
            else if (item.Kind == ClipKind.Files)
                preview = U.Col(0, (item.Files ?? new()).Take(3).Select(f => (Control)U.Row(4, U.Icon(Directory.Exists(f) ? MaterialIconKind.FolderOutline : MaterialIconKind.FileOutline, 14),
                    new TextBlock { Text = Path.GetFileName(f.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : f, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 250 })).ToArray()
                    .Concat(item.Files?.Count > 3 ? new Control[] { U.Caption($"+{item.Files.Count - 3} more") } : Array.Empty<Control>()).ToArray());
            else if (item.Kind == ClipKind.Url)
                preview = U.Row(4, U.Icon(MaterialIconKind.Link, 14), new TextBlock { Text = item.Text, Foreground = Win11.Brush("LedgeAccent"), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 250 });
            else
                preview = new TextBlock { Text = item.Preview(item.Sensitive && AppHost.Settings.HideSensitiveClips, 240), TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis };

            var kind = item.Kind switch
            {
                ClipKind.Html => "Formatted text", ClipKind.Rtf => "Formatted text", ClipKind.Url => "Link", ClipKind.Files => item.Files?.Count == 1 ? "File" : $"{item.Files?.Count} files",
                ClipKind.Image => "Image", ClipKind.Color => "Colour", _ => "Text",
            };
            var badge = new Border
            {
                MinWidth = 22, Height = 22, CornerRadius = new CornerRadius(11), Padding = new Thickness(5, 0),
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)), VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = (index + 1).ToString(), FontSize = Ty.X(11), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            ToolTip.SetTip(badge, index == next ? $"Item {index + 1}. Paste next starts here." : $"Item {index + 1}");
            if (index == next && next > 0) badge.BorderBrush = OnBrush;
            badge.BorderThickness = new Thickness(index == next && next > 0 ? 1.5 : 0);

            var handle = new Border { Child = U.Icon(MaterialIconKind.DragVertical, 16), Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeAll), VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0, 4) };
            ToolTip.SetTip(handle, "Drag to reorder");
            var deckId = Store.Current.Id;
            var actions = U.Row(0,
                U.IconButton(MaterialIconKind.ChevronUp, "Move up", () => Store.MoveBy(deckId, item.Id, -1), 16).Also(b => b.IsEnabled = index > 0),
                U.IconButton(MaterialIconKind.ChevronDown, "Move down", () => Store.MoveBy(deckId, item.Id, 1), 16).Also(b => b.IsEnabled = index < total - 1),
                U.IconButton(MaterialIconKind.ContentPaste, "Paste this item", () => _ = CopyDeckService.PasteItemAsync(item), 16),
                U.IconButton(MaterialIconKind.DeleteOutline, "Remove from deck", () => Store.RemoveItem(deckId, item.Id), 16));

            var head = new DockPanel();
            DockPanel.SetDock(actions, Dock.Right);
            head.Children.Add(actions);
            head.Children.Add(U.Row(6, U.Caption(kind), U.Caption("· " + item.Copied.ToString("t"))).Also(r => r.VerticalAlignment = VerticalAlignment.Center));
            var body = U.Col(2, head, preview);
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), ColumnSpacing = 8 };
            grid.Children.Add(handle);
            grid.Children.Add(badge.Also(b => Grid.SetColumn(b, 1)));
            grid.Children.Add(body.Also(b => Grid.SetColumn(b, 2)));
            var card = U.Card(grid);
            card.Padding = new Thickness(8, 6);
            Motion.RevealOnHover(card, actions);
            card.BorderThickness = new Thickness(0, 2, 0, 0);
            card.BorderBrush = Brushes.Transparent;

            // drag-and-drop reordering: drag the handle, drop on another card to take its place
            handle.PointerPressed += async (_, e) =>
            {
                if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
                draggingId = item.Id;
                var data = new DataObject();
                data.Set(DragFormat, item.Id);
                try { await DragDrop.DoDragDrop(e, data, DragDropEffects.Move); }
                catch (Exception ex) { Log.Error("deck drag", ex); }
                finally { draggingId = null; }
            };
            DragDrop.SetAllowDrop(card, true);
            card.AddHandler(DragDrop.DragOverEvent, (_, e) =>
            {
                var ok = e.Data.Contains(DragFormat) && e.Data.Get(DragFormat) as string != item.Id;
                e.DragEffects = ok ? DragDropEffects.Move : DragDropEffects.None;
                card.BorderBrush = ok ? OnBrush : Brushes.Transparent;
                e.Handled = true;
            });
            card.AddHandler(DragDrop.DragLeaveEvent, (_, _) => card.BorderBrush = Brushes.Transparent);
            card.AddHandler(DragDrop.DropEvent, (_, e) =>
            {
                card.BorderBrush = Brushes.Transparent;
                if (e.Data.Get(DragFormat) is string id && id != item.Id) U.Safe(() => Store.Move(deckId, id, index));
                e.Handled = true;
            });
            card.DoubleTapped += (_, _) => _ = CopyDeckService.PasteItemAsync(item);
            return card;
        }

        void Render()
        {
            updating = true;
            try
            {
                var deck = Store.Current;
                var on = Store.Collecting;
                var names = Store.Decks.Select(d => $"{d.Name} ({d.Items.Count}){(d.Id == Store.DefaultId ? " ★" : "")}").ToList();
                deckBox.ItemsSource = names;
                deckBox.SelectedIndex = Store.Decks.ToList().FindIndex(d => d.Id == deck.Id);
                collect.IsChecked = on;
                collect.IsEnabled = CopyDeckService.DeckOn;
                collectNote.Text = !CopyDeckService.DeckOn ? "Copy Deck is turned off in Settings › Extensions."
                    : on ? $"ON: every copy also goes into {deck.Name}. Your normal clipboard and history work as usual."
                         : $"OFF: copies are not collected. Turn on, or press {Hk(AppHost.Settings.DeckToggleHotkey)}.";
                if (on) collectNote.Foreground = OnBrush; else collectNote.ClearValue(TextBlock.ForegroundProperty);
                summary.Text = $"{deck.Name} · {Count(deck.Items.Count)}" + (Store.DefaultId == deck.Id ? " · default deck" : "");

                var busy = CopyDeckService.IsPasting;
                var has = deck.Items.Count > 0;
                pasteAll.IsEnabled = has || busy;
                ((pasteAll.Content as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault())!.Text = busy ? "Stop pasting" : "Paste Entire Deck";
                var next = CopyDeckService.NextIndex(deck);
                ((pasteNext.Content as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault())!.Text = has ? $"Paste next ({next + 1})" : "Paste next";
                pasteNext.IsEnabled = has && !busy;
                asText.IsEnabled = has && !busy;
                clear.IsEnabled = has && !busy;

                status.Text = CopyDeckService.Status ?? "";
                status.IsVisible = !string.IsNullOrEmpty(CopyDeckService.Status);
                if (CopyDeckService.StatusIsError) status.Foreground = ErrorBrush; else status.ClearValue(TextBlock.ForegroundProperty);

                if (draggingId != null) return; // don't rebuild under an active drag
                list.Children.Clear();
                if (!has)
                    list.Children.Add(U.Card(U.Col(6,
                        U.Text("This deck is empty."),
                        U.Caption($"1. Turn on collecting (or press {Hk(AppHost.Settings.DeckToggleHotkey)}).\n2. Copy text, links, images or files in any app as usual.\n3. Click where they should go and press {Hk(AppHost.Settings.DeckPasteAllHotkey)} to paste them all in order."))));
                for (var i = 0; i < deck.Items.Count; i++) list.Children.Add(ItemCard(deck.Items[i], i, deck.Items.Count, next));
            }
            finally { updating = false; }
        }

        CopyDeckService.ClearStatus();
        Render();

        var deckRow = new DockPanel();
        DockPanel.SetDock(deckButtons, Dock.Right);
        deckRow.Children.Add(deckButtons);
        deckRow.Children.Add(deckBox);
        root.Children.Add(deckRow);
        root.Children.Add(prompt);
        root.Children.Add(U.Col(2, collect, collectNote));
        root.Children.Add(U.Wrap(pasteAll, pasteNext));
        root.Children.Add(status);
        root.Children.Add(list);
        var tips = U.Caption($"{Hk(AppHost.Settings.DeckPasteAllHotkey)} pastes the deck · {Hk(AppHost.Settings.DeckToggleHotkey)} starts or stops collecting");
        ToolTip.SetTip(tips, $"Paste next {Hk(AppHost.Settings.DeckPasteNextHotkey)}, new deck {Hk(AppHost.Settings.DeckNewHotkey)}, switch deck {Hk(AppHost.Settings.DeckSwitchHotkey)}, open {Hk(AppHost.Settings.DeckOpenHotkey)}. If an app misses items, use Paste next or Copy all as text (in the … menu).");
        root.Children.Add(tips);
        return U.WhileAttached(root, () => CopyDeckService.Changed += Render, () => CopyDeckService.Changed -= Render);
    }

    static string Hk(string hk) => string.IsNullOrWhiteSpace(hk) ? "(no shortcut)" : HotkeyConflicts.Normalize(hk);
}
