using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Button = System.Windows.Controls.Button;
using Path = System.IO.Path;

public class ListInfo
{
    public string Name,
        Color;
    public List<int> Items = new List<int>();
}

public class State
{
    public int? LastPlacement;
    public List<int> Removed = new List<int>();
    public Dictionary<string, Track> Replacements = new Dictionary<string, Track>();
    public List<int> Queue = new List<int>();
    public List<ListInfo> Lists = new List<ListInfo>();
}

public class Track
{
    public string Title,
        Artist,
        Id;
    public bool LinkOnly;

    [System.Web.Script.Serialization.ScriptIgnore]
    public string Line
    {
        get
        {
            return LinkOnly ? "https://music.youtube.com/watch?v=" + Id
                : Id.StartsWith("txt:") ? Artist + " - " + Title
                : Artist.Contains("unconfirmed") || Artist.Contains(" - ")
                    ? "https://music.youtube.com/watch?v=" + Id
                : Artist + " - " + Title;
        }
    }
}

partial class Sorter : Window
{
    static bool test = false;
    static string dir;
    string save;
    static JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 16000000 };
    List<Track> songs = new List<Track>();
    List<State> history = new List<State>();
    State S
    {
        get { return history.Last(); }
    }
    const string bg = "#101116",
        surface = "#1B1D25",
        dim = "#A3A6B7",
        mint = "#9AF2CC";
    string[] colors =
    {
        mint,
        "#AFA0FF",
        "#FF987F",
        "#F6CC72",
        "#77BEFF",
        "#F28FCA",
        "#C1DE70",
        "#6DDFEB",
    };

    static Brush B(string c)
    {
        return (Brush)new BrushConverter().ConvertFromString(c);
    }

    static TextBlock T(string s, double size = 14, string color = "#F6F6FA", bool bold = false)
    {
        return new TextBlock
        {
            Text = s,
            FontSize = size,
            Foreground = B(color),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
    }

    static StackPanel Row()
    {
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    static Button Btn(string s, Action action, bool bright = false)
    {
        var b = new Button
        {
            Content = s,
            Background = B(bright ? mint : "#292C36"),
            Foreground = B(bright ? bg : "#F4F5FA"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Height = 38,
            Padding = new Thickness(16, 0, 16, 0),
            Cursor = Cursors.Hand,
            Margin = new Thickness(4, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var f = new FrameworkElementFactory(typeof(Border));
        f.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        f.SetBinding(
            Border.BackgroundProperty,
            new System.Windows.Data.Binding("Background")
            {
                RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
            }
        );
        f.SetBinding(
            Border.PaddingProperty,
            new System.Windows.Data.Binding("Padding")
            {
                RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
            }
        );
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        f.AppendChild(cp);
        b.Template = new ControlTemplate(typeof(Button)) { VisualTree = f };
        b.MouseEnter += (o, e) => b.Opacity = .78;
        b.MouseLeave += (o, e) => b.Opacity = 1;
        b.Click += (o, e) => action();
        return b;
    }

    static void Add(Grid g, UIElement x, int r)
    {
        Grid.SetRow(x, r);
        g.Children.Add(x);
    }

    static Grid Rows(params double[] sizes)
    {
        var g = new Grid();
        foreach (var n in sizes)
            g.RowDefinitions.Add(
                new RowDefinition
                {
                    Height = n < 0 ? new GridLength(-n, GridUnitType.Star) : new GridLength(n),
                }
            );
        return g;
    }

    void ValidateHistory(List<State> list)
    {
        if (
            list.Count < 1
            || list.Any(x =>
                !x
                    .Queue.Concat(x.Removed)
                    .Concat(x.Lists.SelectMany(p => p.Items))
                    .OrderBy(i => i)
                    .SequenceEqual(Enumerable.Range(0, songs.Count))
            )
        )
            throw new Exception("Invalid project. Your files have been preserved.");
        State prior = null;
        foreach (var x in list)
        {
            ValidateReplacements(x);
            if (!x.LastPlacement.HasValue)
            {
                int last = -1;
                if (prior != null)
                {
                    int previous = prior.LastPlacement ?? -1;
                    if (previous >= 0 && previous < prior.Lists.Count)
                    {
                        last =
                            x.Lists.Count == prior.Lists.Count
                                ? previous
                                : x.Lists.FindIndex(p => p.Name == prior.Lists[previous].Name);
                    }
                    if (prior.Queue.Count == x.Queue.Count + 1)
                    {
                        int placed = x.Lists.FindIndex(p =>
                            p.Items.Count > 0 && p.Items.Last() == prior.Queue[0]
                        );
                        if (placed >= 0)
                            last = placed;
                    }
                }
                x.LastPlacement = last;
            }
            prior = x;
        }
        history = list;
    }

    void Change(Action<State> edit)
    {
        var prev = history.ToList();
        if (edit == null)
        {
            if (history.Count < 2)
                return;
            history.RemoveAt(history.Count - 1);
        }
        else
        {
            var next = json.Deserialize<State>(json.Serialize(S));
            edit(next);
            history.Add(next);
            if (history.Count > 51)
                history.RemoveAt(0);
        }
        try
        {
            SaveWithPlaylists(prev.Last());
        }
        catch (Exception ex)
        {
            history = prev;
            string msg = "Change cancelled. " + ex.Message;
            try
            {
                Sync(S);
            }
            catch (Exception repair)
            {
                msg +=
                    "\nCheck the Playlists folder and restart Crate to refresh it. "
                    + repair.Message;
            }
            if (test)
                throw;
            MessageBox.Show(msg);
            return;
        }
        Render();
    }

    void Assign(int index)
    {
        Change(x =>
        {
            x.LastPlacement = index;
            x.Lists[index].Items.Add(x.Queue[0]);
            x.Queue.RemoveAt(0);
        });
    }

    void Skip()
    {
        if (S.Queue.Count > 1)
            Change(x =>
            {
                x.Queue.Add(x.Queue[0]);
                x.Queue.RemoveAt(0);
            });
    }

    void Return(int index, int id)
    {
        Change(x =>
        {
            x.Lists[index].Items.Remove(id);
            x.Queue.Insert(0, id);
        });
    }

    int ActiveCount
    {
        get { return songs.Count - S.Removed.Count; }
    }

    void RemoveSong(int id)
    {
        if (S.Removed.Contains(id))
            return;
        Change(x =>
        {
            x.Queue.Remove(id);
            foreach (var p in x.Lists)
                p.Items.Remove(id);
            x.Removed.Add(id);
        });
    }

    Button DeleteSongButton(Window owner, int id, bool compact)
    {
        var button = Btn(
            compact ? "\uE74D" : "Delete song",
            () =>
            {
                var song = Song(S, id);
                string text =
                    "Delete “"
                    + song.Title
                    + "” by "
                    + song.Artist
                    + " from Crate?\n\nThis removes it from the sorting project and any linked playlist TXT file. Your original file and YouTube Music are unchanged.\n\nUse Ctrl+Z in the main window to undo.";
                if (
                    MessageBox.Show(
                        owner,
                        text,
                        "Delete song",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question,
                        MessageBoxResult.No
                    ) == MessageBoxResult.Yes
                )
                    RemoveSong(id);
            }
        );
        button.Foreground = B("#FFAAAA");
        button.ToolTip = "Delete song from Crate";
        System.Windows.Automation.AutomationProperties.SetName(button, "Delete song");
        if (compact)
        {
            button.FontFamily = new FontFamily("Segoe MDL2 Assets");
            button.Width = 34;
            button.FontSize = 15;
            button.FontWeight = FontWeights.Normal;
        }
        else
            button.Padding = new Thickness(9, 0, 9, 0);
        return button;
    }

    void Delete(int index)
    {
        Change(x =>
        {
            x.Queue.InsertRange(0, x.Lists[index].Items);
            x.Lists.RemoveAt(index);
            if (x.LastPlacement == index)
                x.LastPlacement = -1;
            else if (x.LastPlacement > index)
                x.LastPlacement--;
        });
    }

    string Export(string root)
    {
        string folder = Path.Combine(
            root,
            "Playlists " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff")
        );
        Directory.CreateDirectory(folder);
        foreach (var p in S.Lists.Where(a => a.Items.Count > 0))
        {
            string name = Safe(p.Name);
            string file = Path.Combine(folder, name + ".txt");
            int n = 2;
            while (File.Exists(file))
                file = Path.Combine(folder, name + " (" + (n++) + ").txt");
            File.WriteAllLines(
                file,
                p.Items.Select(i => OutputLine(S, i)),
                new System.Text.UTF8Encoding(false)
            );
        }
        return folder;
    }

    void ExportUI()
    {
        if (S.Queue.Count == ActiveCount)
        {
            MessageBox.Show("Drop a song into a playlist before exporting.");
            return;
        }
        using (
            var d = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Choose where to create a new folder of Soundiiz text files",
            }
        )
        {
            if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                return;
            try
            {
                var folder = Export(d.SelectedPath);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + folder + "\"");
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message);
            }
        }
    }

    static SemaphoreSlim gate = new SemaphoreSlim(5);
    Dictionary<string, Task<BitmapSource>> pending = new Dictionary<string, Task<BitmapSource>>();

    static BitmapSource Decode(byte[] data)
    {
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.StreamSource = new MemoryStream(data);
        b.EndInit();
        if (b.PixelWidth < 240)
            throw new Exception();
        int side = Math.Min(b.PixelWidth, b.PixelHeight * 3 / 4);
        var crop = new CroppedBitmap(
            b,
            new Int32Rect((b.PixelWidth - side) / 2, (b.PixelHeight - side) / 2, side, side)
        );
        crop.Freeze();
        return crop;
    }

    async Task<BitmapSource> Fetch(string id)
    {
        string key = id;
        string path = Path.Combine(dir, key + ".jpg");
        await gate.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                if (File.Exists(path))
                    try
                    {
                        return Decode(File.ReadAllBytes(path));
                    }
                    catch { }
                var request = WebRequest.Create("https://i.ytimg.com/vi/" + key + "/hqdefault.jpg");
                request.Timeout = 7000;
                using (var response = request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    var bytes = ms.ToArray();
                    var pic = Decode(bytes);
                    try
                    {
                        File.WriteAllBytes(path, bytes);
                    }
                    catch { }
                    return pic;
                }
            });
        }
        catch
        {
            return null;
        }
        finally
        {
            gate.Release();
            pending.Remove(id);
        }
    }

    Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>();

    async void Fill(Image target, string id)
    {
        Task<BitmapSource> task;
        if (cache.ContainsKey(id))
        {
            target.Source = cache[id];
            return;
        }
        if (!pending.TryGetValue(id, out task))
            pending[id] = task = Fetch(id);
        var pic = await task;
        if (pic != null)
        {
            if (cache.Count >= 120)
                cache.Remove(cache.Keys.First());
            cache[id] = pic;
            target.Source = pic;
        }
    }

    Grid Art(int id, double size)
    {
        var g = new Grid
        {
            Width = size,
            Height = size,
            Background = B("#303340"),
            Clip = new RectangleGeometry(new Rect(0, 0, size, size), size * .05, size * .05),
        };
        var note = T("♫", size * .27, "#777C94", true);
        note.HorizontalAlignment = HorizontalAlignment.Center;
        g.Children.Add(note);
        if (!test && id >= 0 && ValidId(Song(S, id).Id))
        {
            var img = new Image { Stretch = Stretch.UniformToFill };
            g.Children.Add(img);
            Fill(img, Song(S, id).Id);
        }
        return g;
    }

    WrapPanel tiles = new WrapPanel();
    ScrollViewer scroll = new ScrollViewer
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };
    Grid main = Rows(70, 3, -1.8, 60, -1);
    TextBlock progress = T("", 14, dim),
        count = T("", 14, dim);
    Border bar = new Border
    {
        Background = B(mint),
        HorizontalAlignment = HorizontalAlignment.Left,
    };
    Grid stage = new Grid();
    Button undo,
        skip;

    void Resize()
    {
        double width = scroll.ViewportWidth;
        if (width < 120)
            return;
        int cols = Math.Max(1, (int)(width / 196));
        tiles.ItemWidth = Math.Floor(width / cols);
        bar.Width = Math.Max(
            0,
            main.ActualWidth * (ActiveCount == 0 ? 0 : 1.0 - S.Queue.Count / (double)ActiveCount)
        );
    }

    public Sorter()
    {
        history.Add(new State());
        Title = "Crate";
        Width = 1120;
        Height = 820;
        MinWidth = 760;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        MaxHeight = SystemParameters.WorkArea.Height;
        Background = B(bg);
        Foreground = Brushes.White;
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        main.Margin = new Thickness(28, 0, 28, 18);
        var layout = new Grid();
        layout.Children.Add(main);
        layout.Children.Add(overlay);
        Content = layout;
        Deactivated += (o, e) => CancelCover();
        var head = new Grid();
        var logo = Row();
        logo.HorizontalAlignment = HorizontalAlignment.Left;
        foreach (int h in new[] { 12, 24, 32, 18, 10 })
            logo.Children.Add(
                new Border
                {
                    Height = h,
                    Width = 4,
                    CornerRadius = new CornerRadius(2),
                    Background = B(mint),
                    Margin = new Thickness(1.5, 0, 1.5, 0),
                }
            );
        logo.Children.Add(T("  Crate", 24, "#FFFFFF", true));
        var projects = Btn("Projects", Home);
        projects.Margin = new Thickness(14, 0, 0, 0);
        logo.Children.Add(projects);
        head.Children.Add(logo);
        var right = Row();
        right.HorizontalAlignment = HorizontalAlignment.Right;
        progress.Margin = new Thickness(0, 0, 18, 0);
        right.Children.Add(progress);
        right.Children.Add(
            Btn(
                "Playlists folder",
                () => System.Diagnostics.Process.Start("explorer.exe", "\"" + live + "\"")
            )
        );
        right.Children.Add(Btn("Export TXT  ↗", ExportUI));
        head.Children.Add(right);
        Add(main, head, 0);
        Add(main, new Border { Background = B("#292C36"), Child = bar }, 1);
        Add(main, stage, 2);
        SetupDeck();
        var section = new Grid();
        var label = Row();
        label.HorizontalAlignment = HorizontalAlignment.Left;
        label.Children.Add(T("Playlists   ", 21, "#FFFFFF", true));
        label.Children.Add(count);
        section.Children.Add(label);
        var add = Btn("＋  New playlist", () => Edit(-1), true);
        add.HorizontalAlignment = HorizontalAlignment.Right;
        section.Children.Add(add);
        Add(main, section, 3);
        scroll.Content = tiles;
        Add(main, scroll, 4);
        scroll.ScrollChanged += (o, e) => Resize();
        main.SizeChanged += (o, e) => Resize();
        PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control)
            {
                PickProject();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control)
            {
                PickText();
                e.Handled = true;
                return;
            }
            if (home.Visibility == Visibility.Visible)
                return;
            if (origin != null)
            {
                if (e.Key == Key.Escape)
                    CancelCover();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Space)
            {
                if (!e.IsRepeat)
                    TogglePreview();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Change(null);
                e.Handled = true;
            }
        };
        SetupProjects(layout);
    }

    Button repeat;

    Button RepeatPlacementButton(int id)
    {
        int index = S.LastPlacement ?? -1;
        var p = index >= 0 && index < S.Lists.Count ? S.Lists[index] : null;
        var b = Btn(
            "",
            () =>
            {
                if (
                    p != null
                    && S.Queue.Count > 0
                    && S.Queue[0] == id
                    && S.LastPlacement == index
                    && S.Lists[index] == p
                )
                    Assign(index);
            }
        );
        b.HorizontalAlignment = HorizontalAlignment.Center;
        b.Margin = new Thickness(0, 0, 0, 12);
        b.Height = 36;
        b.IsEnabled = p != null;
        if (p == null)
        {
            b.Content = "Repeat placement";
            b.Opacity = .45;
            b.ToolTip = "Drag a song to a playlist first";
            ToolTipService.SetShowOnDisabled(b, true);
            return b;
        }
        var row = Row();
        row.Children.Add(T("↻   Add to  ", 15, "#EAEAF2", true));
        var name = T(p.Name, 15, p.Color, true);
        name.MaxWidth = 210;
        row.Children.Add(name);
        b.Content = row;
        b.ToolTip = "Repeat last placement • " + p.Name;
        System.Windows.Automation.AutomationProperties.SetName(b, "Add to " + p.Name);
        return b;
    }

    void Render()
    {
        EndPreview(false);
        int done = ActiveCount - S.Queue.Count;
        progress.Text = done.ToString("N0") + " / " + ActiveCount.ToString("N0") + " sorted";
        progress.ToolTip = save;
        count.Text = S.Lists.Count.ToString();
        stage.Children.Clear();
        var stack = new StackPanel { Width = 680, Margin = new Thickness(0, 22, 0, 6) };
        if (S.Queue.Count > 0)
        {
            int id = S.Queue[0];
            var song = Song(S, id);
            var card = new StackPanel { Cursor = Cursors.Hand };
            var cover = Art(id, 282);
            card.Children.Add(cover);
            var title = T(song.Title, 26, "#FFFFFF", true);
            title.TextWrapping = TextWrapping.Wrap;
            title.MaxHeight = 74;
            title.TextAlignment = TextAlignment.Center;
            title.Margin = new Thickness(0, 13, 0, 3);
            title.ToolTip = song.Title;
            card.Children.Add(title);
            var artist = T(song.Artist, 18, dim);
            artist.TextWrapping = TextWrapping.Wrap;
            artist.MaxHeight = 54;
            artist.TextAlignment = TextAlignment.Center;
            artist.ToolTip = song.Artist;
            ResolveLink(song, title, artist);
            card.Children.Add(artist);
            stack.Children.Add(card);
            repeat = RepeatPlacementButton(id);
            stack.Children.Insert(0, repeat);
            WireCover(card, cover, id);
        }
        else
        {
            var end = T(ActiveCount == 0 ? "No songs left" : "All songs sorted", 32, mint, true);
            end.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(end);
        }
        var controls = Row();
        controls.HorizontalAlignment = HorizontalAlignment.Center;
        controls.Margin = new Thickness(0, 9, 0, 0);
        undo = Btn("↶  Undo", () => Change(null));
        undo.ToolTip = "Ctrl + Z";
        undo.IsEnabled = history.Count > 1;
        if (!undo.IsEnabled)
            undo.Opacity = .42;
        skip = Btn("Skip  →", Skip);
        skip.IsEnabled = S.Queue.Count > 1;
        if (!skip.IsEnabled)
            skip.Opacity = .42;
        controls.Children.Add(undo);
        preview = Btn("▶  Preview", TogglePreview, true);
        preview.ToolTip = "Play up to 30 seconds • Space";
        if (S.Queue.Count > 0 && ValidId(Song(S, S.Queue[0]).Id))
            controls.Children.Add(preview);
        controls.Children.Add(skip);
        if (S.Queue.Count > 0)
            controls.Children.Add(Btn("Replace", () => ReplaceSong(this, S.Queue[0])));
        if (S.Queue.Count > 0)
            controls.Children.Add(DeleteSongButton(this, S.Queue[0], true));
        foreach (Button control in controls.Children)
        {
            control.Padding = new Thickness(6, 0, 6, 0);
            control.Margin = new Thickness(3, 0, 3, 0);
        }
        stack.Children.Add(controls);
        stage.Children.Add(
            new Viewbox { Child = stack, StretchDirection = StretchDirection.DownOnly }
        );
        tiles.Children.Clear();
        if (S.Lists.Count == 0)
        {
            var box = new Border
            {
                Background = B(surface),
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(0, 4, 0, 4),
            };
            var empty = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var hint = T("Create your first playlist", 19, "#FFFFFF", true);
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(hint);
            empty.Children.Add(
                T("Then drag the song above onto its playlist to sort it.", 15, dim)
            );
            box.Child = empty;
            box.Cursor = Cursors.Hand;
            box.MouseLeftButtonUp += (o, e) => Edit(-1);
            scroll.Content = box;
        }
        else
        {
            scroll.Content = tiles;
            foreach (
                int i in Enumerable
                    .Range(0, S.Lists.Count)
                    .OrderBy(n =>
                        System.Drawing.ColorTranslator.FromHtml(S.Lists[n].Color).GetHue()
                    )
                    .ThenBy(n => S.Lists[n].Color, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(n => S.Lists[n].Name, StringComparer.CurrentCultureIgnoreCase)
            )
                Tile(i);
        }
        Resize();
        PreparePreview();
    }

    void Tile(int i)
    {
        var p = S.Lists[i];
        var tile = new Border
        {
            Tag = i,
            Margin = new Thickness(4),
            BorderBrush = B(p.Color),
            BorderThickness = new Thickness(1.5),
            Background = B(surface),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10),
            Cursor = Cursors.Hand,
            ToolTip = p.Name + " • Click to manage",
        };
        var dock = new DockPanel();
        var mosaic = new System.Windows.Controls.Primitives.UniformGrid
        {
            Rows = 2,
            Columns = 2,
            Width = 56,
            Height = 56,
            Margin = new Thickness(0, 0, 11, 0),
            Clip = new RectangleGeometry(new Rect(0, 0, 56, 56), 6, 6),
        };
        for (int j = 0; j < 4; j++)
            mosaic.Children.Add(Art(j < p.Items.Count ? p.Items[j] : -1, 27));
        dock.Children.Add(mosaic);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(T(p.Name, 15, "#FFFFFF", true));
        info.Children.Add(T(p.Items.Count + (p.Items.Count == 1 ? " song" : " songs"), 13, dim));
        dock.Children.Add(info);
        tile.Child = dock;
        tile.MouseLeftButtonUp += (o, e) => Edit(i);
        tile.MouseEnter += (o, e) => tile.Background = B("#292C37");
        tile.MouseLeave += (o, e) => tile.Background = B(surface);
        tiles.Children.Add(tile);
    }

    void Edit(int i)
    {
        EndPreview();
        bool fresh = i < 0;
        var p = fresh
            ? new ListInfo { Name = "", Color = colors[S.Lists.Count % colors.Length] }
            : S.Lists[i];
        var w = new Window
        {
            Title = fresh ? "New playlist" : "Manage playlist",
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Width = fresh ? 520 : Math.Min(720, SystemParameters.WorkArea.Width),
            Height = fresh ? 315 : 580,
            Background = B(bg),
            FontFamily = FontFamily,
        };
        var g = Rows(42, 46, 38, 44, -1, 50);
        g.Margin = new Thickness(22, 8, 22, 14);
        w.Content = g;
        Add(g, T(fresh ? "New playlist" : "Manage playlist", 21, "#FFFFFF", true), 0);
        var name = new TextBox
        {
            Text = p.Name,
            MaxLength = 72,
            Background = B(surface),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderBrush = B("#484B58"),
            FontSize = 17,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(10, 0, 10, 0),
            ToolTip = "Playlist title",
        };
        Add(g, name, 1);
        Add(g, T("Border colour", 14, dim), 2);
        var row = Row();
        Add(g, row, 3);
        string chosen = p.Color;
        foreach (string color in colors)
        {
            var b = Btn(
                color == chosen ? "✓" : "",
                () =>
                {
                    chosen = color;
                    foreach (Button item in row.Children)
                        item.Content = (string)item.Tag == chosen ? "✓" : "";
                },
                true
            );
            b.Tag = color;
            b.Width = 38;
            b.Padding = new Thickness(0);
            b.Background = B(color);
            row.Children.Add(b);
        }
        var actions = Row();
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        Add(g, actions, 5);
        if (!fresh)
        {
            var body = new StackPanel();
            var viewer = new ScrollViewer
            {
                Content = body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(0, 12, 0, 8),
            };
            Add(g, viewer, 4);
            Action populate = () =>
            {
                body.Children.Clear();
                body.Children.Add(T(S.Lists[i].Items.Count + " songs", 14, dim, true));
                foreach (int id in S.Lists[i].Items)
                {
                    var line = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
                    var back = Btn(
                        "Return to queue",
                        () =>
                        {
                            Return(i, id);
                        },
                        false
                    );
                    var remove = DeleteSongButton(w, id, false);
                    DockPanel.SetDock(remove, Dock.Right);
                    line.Children.Add(remove);
                    DockPanel.SetDock(back, Dock.Right);
                    line.Children.Add(back);
                    var replace = Btn("Replace", () => ReplaceSong(w, id));
                    DockPanel.SetDock(replace, Dock.Right);
                    line.Children.Add(replace);
                    var txt = new StackPanel();
                    txt.Children.Add(T(Song(S, id).Title, 15, "#FFFFFF", true));
                    txt.Children.Add(T(Song(S, id).Artist, 13, dim));
                    txt.ToolTip = OutputLine(S, id);
                    line.Children.Add(txt);
                    body.Children.Add(line);
                }
            };
            populate();
            body.AddHandler(Button.ClickEvent, new RoutedEventHandler((o, e) => populate()));
            var del = Btn(
                "Delete playlist",
                () =>
                {
                    if (
                        MessageBox.Show(
                            w,
                            "Delete this playlist and return all its songs to the queue?",
                            "Delete playlist",
                            MessageBoxButton.YesNo
                        ) == MessageBoxResult.Yes
                    )
                    {
                        Delete(i);
                        w.Close();
                    }
                }
            );
            del.Foreground = B("#FFA69D");
            del.HorizontalAlignment = HorizontalAlignment.Left;
            Add(g, del, 5);
        }
        actions.Children.Add(Btn(fresh ? "Cancel" : "Close", () => w.Close()));
        var ok = Btn(
            fresh ? "Create" : "Save",
            () =>
            {
                var title = name.Text.Trim();
                if (
                    title.Length == 0
                    || S.Lists.Where((x, n) => n != i)
                        .Any(x => string.Equals(title, x.Name, StringComparison.OrdinalIgnoreCase))
                )
                {
                    MessageBox.Show(w, "Enter a unique playlist title.");
                    return;
                }
                Change(x =>
                {
                    var item = fresh ? new ListInfo() : x.Lists[i];
                    item.Name = title;
                    item.Color = chosen;
                    if (fresh)
                        x.Lists.Add(item);
                });
                w.Close();
                var selected = tiles
                    .Children.OfType<Border>()
                    .FirstOrDefault(t => S.Lists[(int)t.Tag].Name == title);
                if (selected != null)
                {
                    tiles.UpdateLayout();
                    selected.BringIntoView();
                }
            },
            true
        );
        ok.IsDefault = true;
        actions.Children.Add(ok);
        w.Loaded += (o, e) =>
        {
            name.Focus();
            name.SelectAll();
        };
        w.PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.Escape)
                w.Close();
        };
        w.ShowDialog();
    }
}
