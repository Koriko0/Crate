using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Path = System.IO.Path;

public class ProjectData
{
    public int Version;
    public string Key;
    public List<Track> Tracks;
    public List<State> History;
}

partial class Sorter
{
    Grid home = new Grid { Background = B(bg) };
    string projectKey;
    static string[] arguments;
    static string RecentFile
    {
        get { return Path.Combine(dir, "recent.txt"); }
    }

    static bool ValidKey(string id)
    {
        return ValidId(id) || (id != null && Regex.IsMatch(id, @"\Atxt:[a-f0-9]{32}\z"));
    }

    static bool Clean(string text)
    {
        return !string.IsNullOrWhiteSpace(text) && text.Length < 3000 && !text.Any(char.IsControl);
    }

    static string Encode(ProjectData data)
    {
        return json.Serialize(data);
    }

    void SaveWithPlaylists(State previous)
    {
        var data = new ProjectData
        {
            Version = 1,
            Key = projectKey,
            Tracks = songs,
            History = history,
        };
        string encoded = Encode(data);
        Sync(S, previous);
        Atomic(save, encoded, save + ".bak");
    }

    static string IndexPath(string path, string key)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            var hash = BitConverter
                .ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant() + key)))
                .Replace("-", "");
            return Path.Combine(dir, hash + ".index");
        }
    }

    void OpenFile(string path)
    {
        path = Path.GetFullPath(path);
        if (!path.EndsWith(".crate", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a .crate project file.");
        if (new FileInfo(path).Length > 64000000)
            throw new IOException("Project too large to open.");
        var data = json.Deserialize<ProjectData>(File.ReadAllText(path));
        if (
            data == null
            || data.Version != 1
            || data.Key == null
            || !Regex.IsMatch(data.Key, @"\A[a-f0-9]{32}\z")
            || data.Tracks == null
            || data.Tracks.Count == 0
            || data.History == null
            || data.History.Count > 51
        )
            throw new IOException("This file is not a supported Crate project.");
        var ids = new HashSet<string>();
        foreach (var t in data.Tracks)
            if (
                t == null
                || !ValidKey(t.Id)
                || !ids.Add(t.Id)
                || !Clean(t.Artist)
                || !Clean(t.Title)
                || (!ValidId(t.Id) && t.LinkOnly)
            )
                throw new IOException("Invalid song data in project.");
        foreach (var s in data.History)
        {
            if (
                s.Lists.Any(p =>
                    !Clean(p.Name)
                    || p.Name.Length > 72
                    || !Regex.IsMatch(p.Color, @"\A#[A-Fa-f0-9]{6}\z")
                )
                || s.LastPlacement >= s.Lists.Count
                || s.Replacements.Any(k =>
                    !ids.Contains(k.Key) || !Clean(k.Value.Title) || !Clean(k.Value.Artist)
                )
            )
                throw new IOException("Invalid playlist or replacement.");
        }
        var oldSongs = songs;
        var oldHistory = history;
        string oldLive = live,
            oldManifest = manifest;
        try
        {
            songs = data.Tracks;
            ValidateHistory(data.History);
            live = Path.Combine(
                Path.GetDirectoryName(path),
                Path.GetFileNameWithoutExtension(path) + " - Playlists"
            );
            manifest = IndexPath(path, data.Key);
            if (
                !File.Exists(manifest)
                && Directory.Exists(live)
                && Directory.EnumerateFileSystemEntries(live).Any()
            )
            {
                string chosen = live + " (" + data.Key.Substring(0, 8) + ")";
                if (!Directory.Exists(chosen))
                    Atomic(manifest + ".separate", "1");
            }
            if (File.Exists(manifest + ".separate"))
                live += " (" + data.Key.Substring(0, 8) + ")";
            var config = Path.Combine(dir, "original.txt");
            if (File.Exists(config))
            {
                var original = File.ReadAllLines(config);
                if (
                    original.Length == 2
                    && names.Equals(original[0], path)
                    && original[1] == data.Key
                )
                {
                    live = Path.Combine(Path.GetDirectoryName(path), "Playlists");
                    manifest = Path.Combine(dir, "original.index");
                }
            }
            Sync(S);
        }
        catch
        {
            songs = oldSongs;
            history = oldHistory;
            live = oldLive;
            manifest = oldManifest;
            throw;
        }
        save = path;
        projectKey = data.Key;
        try
        {
            Atomic(
                RecentFile,
                string.Join("\n", new[] { path }.Concat(Recents()).Distinct(names).Take(10))
            );
        }
        catch { }
        ShowProject();
    }

    void ShowProject()
    {
        if (save == null)
            return;
        Title = "Crate  |  " + Path.GetFileNameWithoutExtension(save);
        home.Visibility = Visibility.Collapsed;
        main.Visibility = Visibility.Visible;
        scroll.ScrollToTop();
        Render();
    }

    static IEnumerable<string> Recents()
    {
        try
        {
            return File.Exists(RecentFile)
                ? File.ReadAllLines(RecentFile)
                    .Where(p =>
                        p.EndsWith(".crate", StringComparison.OrdinalIgnoreCase) && File.Exists(p)
                    )
                    .Take(10)
                    .ToArray()
                : new string[0];
        }
        catch
        {
            return new string[0];
        }
    }

    async void ResolveLink(Track song, TextBlock title, TextBlock artist)
    {
        if (!song.LinkOnly || song.Title != "YouTube • " + song.Id || test)
            return;
        var info = await Lookup(song.Id);
        if (info == null)
            return;
        if (Clean(info.Title) && Clean(info.Artist))
        {
            song.Title = info.Title;
            song.Artist = info.Artist;
            title.Text = info.Title;
            title.ToolTip = info.Title;
            artist.Text = info.Artist;
            artist.ToolTip = info.Artist;
            FitDeck();
        }
    }

    class Import
    {
        public List<Track> Tracks = new List<Track>();
        public int Duplicates,
            Invalid;
        public List<string> Problems = new List<string>();
    }

    static Import ParseText(string[] lines, bool reverse)
    {
        var parsed = new Import();
        var ids = new HashSet<string>();
        int n = 0;
        foreach (var raw in lines)
        {
            n++;
            string line = raw.Trim().Trim('\uFEFF');
            if (line == "")
                continue;
            string key = null,
                meta = line,
                title = "",
                artist = "";
            var m = Regex.Match(line, @"https?://\S+\s*$", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                key = VideoId(m.Value);
                meta = line.Substring(0, m.Index).Trim();
                if (meta.EndsWith(" -"))
                    meta = meta.Substring(0, meta.Length - 2).Trim();
            }
            bool valid = !Regex.IsMatch(line, @"https?://", RegexOptions.IgnoreCase) || key != null;
            bool linkOnly = key != null && meta.Length == 0;
            if (linkOnly)
            {
                title = "YouTube • " + key;
                artist = "YouTube";
            }
            else
            {
                bool titleFirst = (key != null) ^ reverse;
                int split = titleFirst
                    ? meta.LastIndexOf(" - ", StringComparison.Ordinal)
                    : meta.IndexOf(" - ", StringComparison.Ordinal);
                int sep = 3;
                if (meta.Contains("\t"))
                {
                    split = meta.IndexOf('\t');
                    sep = 1;
                }
                if (split > 0)
                {
                    string a = meta.Substring(0, split).Trim(),
                        b = meta.Substring(split + sep).Trim();
                    title = titleFirst ? a : b;
                    artist = titleFirst ? b : a;
                }
                else if (key != null)
                {
                    title = meta;
                    artist = "YouTube";
                }
            }
            if (!valid || !Clean(title) || !Clean(artist))
            {
                parsed.Invalid++;
                if (parsed.Problems.Count < 4)
                    parsed.Problems.Add(n.ToString());
                continue;
            }
            if (
                !ids.Add(
                    key ?? ("text:" + artist.ToUpperInvariant() + "\t" + title.ToUpperInvariant())
                )
            )
            {
                parsed.Duplicates++;
                continue;
            }
            parsed.Tracks.Add(
                new Track
                {
                    Title = title,
                    Artist = artist,
                    Id = key ?? ("txt:" + Guid.NewGuid().ToString("N")),
                    LinkOnly = linkOnly,
                }
            );
        }
        return parsed;
    }

    void CreateProject(string path, List<Track> tracks)
    {
        if (tracks.Count == 0)
            throw new IOException("No songs to import.");
        path = Path.GetFullPath(path);
        if (!path.EndsWith(".crate", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Save the project with a .crate extension.");
        if (File.Exists(path))
            throw new IOException("A project already exists here. Choose a new name to keep both.");
        var first = new State
        {
            Queue = Enumerable.Range(0, tracks.Count).ToList(),
            LastPlacement = -1,
        };
        var data = new ProjectData
        {
            Version = 1,
            Key = Guid.NewGuid().ToString("N"),
            Tracks = tracks,
            History = new List<State> { first },
        };
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, Encode(data));
            File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
        OpenFile(path);
    }

    void PickText()
    {
        var d = new OpenFileDialog
        {
            Filter = "Song lists (*.txt)|*.txt",
            Multiselect = true,
            Title = "New project • Choose song lists",
        };
        if (d.ShowDialog(this) == true)
            HandleFiles(d.FileNames);
    }

    void PickProject()
    {
        var d = new OpenFileDialog
        {
            Filter = "Crate project (*.crate)|*.crate",
            Title = "Open project",
        };
        if (d.ShowDialog(this) == true)
            HandleFiles(d.FileNames);
    }

    static string[] ReadText(string path)
    {
        try
        {
            return File.ReadAllLines(path, new UTF8Encoding(false, true));
        }
        catch (DecoderFallbackException)
        {
            return File.ReadAllLines(path, Encoding.Default);
        }
    }

    void HandleFiles(string[] files)
    {
        if (files == null || files.Length == 0)
            return;
        EndPreview(false);
        try
        {
            if (
                files.Length == 1
                && files[0].EndsWith(".crate", StringComparison.OrdinalIgnoreCase)
            )
            {
                OpenFile(files[0]);
                return;
            }
            if (files.Any(p => !p.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Drop one .crate project or one or more .txt song lists.");
            var lines = files.SelectMany(p => ReadText(p)).ToArray();
            ImportDialog(lines, Path.GetFileNameWithoutExtension(files[0]));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not open project");
        }
        finally
        {
            PreparePreview();
        }
    }

    void ImportDialog(string[] lines, string name, bool online = false)
    {
        var win = new Window
        {
            Owner = this,
            Title = online ? "Review YouTube import" : "New project",
            Background = B(bg),
            FontFamily = FontFamily,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 650,
            Height = 514,
            ResizeMode = ResizeMode.NoResize,
        };
        var g = Rows(42, 34, 38, 34, -1, 39, 54);
        g.Margin = new Thickness(24, 14, 24, 14);
        win.Content = g;
        Add(g, T("Check your song list", 23, "#FFFFFF", true), 0);
        var totals = T("", 14, mint, true);
        Add(g, totals, 1);
        var flip = new CheckBox
        {
            Content = "Swap title and artist",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brushes.White,
            FontSize = 14,
        };
        Add(g, flip, 2);
        Add(g, T("First five tracks in queue order", 14, dim), 3);
        var rows = new StackPanel();
        Add(g, rows, 4);
        var info = T("", 13, dim);
        Add(g, info, 5);
        var actions = Row();
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        Add(g, actions, 6);
        actions.Children.Add(Btn("Cancel", () => win.Close()));
        Import parsed = null;
        if (online)
            actions.Children.Add(Btn("Save source TXT…", () => SaveSource(win, lines, name)));
        var create = Btn(
            "Create project…",
            () =>
            {
                var d = new SaveFileDialog
                {
                    FileName = Safe(name),
                    Filter = "Crate project (*.crate)|*.crate",
                    DefaultExt = ".crate",
                    AddExtension = true,
                    OverwritePrompt = false,
                };
                if (demoMode)
                    d.InitialDirectory = dir;
                if (d.ShowDialog(win) != true)
                    return;
                try
                {
                    CreateProject(d.FileName, parsed.Tracks);
                    win.Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(win, ex.Message, "Could not create project");
                }
            },
            true
        );
        actions.Children.Add(create);
        Action refresh = () =>
        {
            parsed = ParseText(lines, flip.IsChecked == true);
            rows.Children.Clear();
            totals.Text =
                parsed.Tracks.Count
                + (parsed.Tracks.Count == 1 ? " song" : " songs")
                + "   •   "
                + parsed.Duplicates
                + (parsed.Duplicates == 1 ? " duplicate" : " duplicates")
                + "   •   "
                + parsed.Invalid
                + (parsed.Invalid == 1 ? " unreadable line" : " unreadable lines");
            foreach (var t in parsed.Tracks.Take(5))
            {
                var row = T(t.Title + "    /    " + t.Artist, 14);
                row.Height = 31;
                row.ToolTip = row.Text;
                rows.Children.Add(row);
            }
            if (parsed.Tracks.Count == 0)
                rows.Children.Add(
                    T(
                        "Use Artist - Title, a YouTube link, or Title - Artist - Link.",
                        15,
                        "#FFAAAA"
                    )
                );
            info.Text =
                parsed.Invalid > 0
                    ? "Skipped line numbers   "
                        + string.Join(", ", parsed.Problems)
                        + (parsed.Invalid > 4 ? " …" : "")
                : online
                    ? "YouTube may list channel names as artists. Check the track count before saving."
                : "Tracks without a link can be sorted and linked later with Replace.";
            create.IsEnabled = parsed.Tracks.Count > 0;
            create.Opacity = create.IsEnabled ? 1 : .4;
        };
        flip.Checked += (o, e) => refresh();
        flip.Unchecked += (o, e) => refresh();
        refresh();
#if PROJECT_TEST
        win.ContentRendered += (o, e) =>
        {
            if (test)
            {
                var pic = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    (int)win.ActualWidth,
                    (int)win.ActualHeight,
                    96,
                    96,
                    PixelFormats.Pbgra32
                );
                pic.Render(win);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(pic));
                using (var f = File.Create(Path.Combine(dir, "import.png")))
                    enc.Save(f);
                win.Close();
            }
        };
#endif
        win.ShowDialog();
    }

    void SetupProjects(Grid layout)
    {
        layout.Children.Add(home);
        AllowDrop = true;
        Background = B(bg);
        PreviewDragOver += (o, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        };
        PreviewDrop += (o, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                e.Handled = true;
                Dispatcher.BeginInvoke(new Action(() => HandleFiles(paths)));
            }
        };
        PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.Escape && home.Visibility == Visibility.Visible && save != null)
            {
                ShowProject();
                e.Handled = true;
            }
        };
        Home();
        Loaded += (o, e) =>
        {
            if (arguments.Length > 0)
                HandleFiles(arguments);
        };
    }

    void Home()
    {
        CancelCover();
        EndPreview(false);
        main.Visibility = Visibility.Collapsed;
        home.Visibility = Visibility.Visible;
        Title = demoMode ? "Crate 1.1 • Playlist import demo" : "Crate  |  Projects";
        home.Children.Clear();
        var page = Rows(68, 274, 52, -1);
        page.MaxWidth = 790;
        page.Margin = new Thickness(40, 10, 40, 30);
        page.MaxHeight = 680;
        home.Children.Add(page);
        var header = Row();
        foreach (int h in new[] { 12, 24, 32, 18, 10 })
            header.Children.Add(
                new Border
                {
                    Height = h,
                    Width = 4,
                    CornerRadius = new CornerRadius(2),
                    Background = B(mint),
                    Margin = new Thickness(1.5, 0, 1.5, 0),
                }
            );
        header.Children.Add(
            T(demoMode ? "  Crate   ·   Import demo" : "  Crate", 25, "#FFFFFF", true)
        );
        Add(page, header, 0);
        if (save != null)
        {
            var resume = Btn("Return to project", ShowProject);
            resume.HorizontalAlignment = HorizontalAlignment.Right;
            Add(page, resume, 0);
        }
        var intro = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var headline = T("Import a playlist", 26, "#FFFFFF", true);
        headline.HorizontalAlignment = HorizontalAlignment.Center;
        intro.Children.Add(headline);
        var sub = T("Paste a public or unlisted YouTube or YouTube Music playlist link.", 15, dim);
        sub.Margin = new Thickness(0, 8, 0, 24);
        intro.Children.Add(sub);
        AddUrlInput(intro);
        var actions = Row();
        actions.HorizontalAlignment = HorizontalAlignment.Center;
        actions.Children.Add(Btn("Import TXT…", PickText));
        actions.Children.Add(Btn("Open project…", PickProject));
        intro.Children.Add(actions);
        Add(
            page,
            new Border
            {
                Background = B(surface),
                CornerRadius = new CornerRadius(18),
                BorderBrush = B("#43695F"),
                BorderThickness = new Thickness(1),
                Child = intro,
            },
            1
        );
        var recents = Recents().ToList();
        Add(
            page,
            T(
                recents.Count == 0 ? "Supported TXT formats" : "Recent projects",
                17,
                "#FFFFFF",
                true
            ),
            2
        );
        var list = new StackPanel();
        Add(
            page,
            new ScrollViewer
            {
                Content = list,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
            3
        );
        if (recents.Count == 0)
        {
            foreach (
                string line in new[]
                {
                    "Title - Artist - YouTube link",
                    "Artist - Title",
                    "YouTube or YouTube Music link",
                }
            )
            {
                var row = T("•    " + line, 15);
                row.Height = 28;
                list.Children.Add(row);
            }
            var foot = T("Use one song per line. Links enable cover art and previews.", 14, dim);
            foot.Margin = new Thickness(0, 12, 0, 0);
            list.Children.Add(foot);
        }
        foreach (var path in recents)
        {
            var box = new Border
            {
                Background = B(surface),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16, 10, 16, 10),
                Margin = new Thickness(0, 0, 6, 6),
                Cursor = Cursors.Hand,
                ToolTip = path,
            };
            var content = new StackPanel();
            content.Children.Add(T(Path.GetFileNameWithoutExtension(path), 16, "#FFFFFF", true));
            content.Children.Add(T(path, 12, dim));
            box.Child = content;
            box.MouseEnter += (o, e) => box.Background = B("#2B2D37");
            box.MouseLeave += (o, e) => box.Background = B(surface);
            box.MouseLeftButtonUp += (o, e) => HandleFiles(new[] { path });
            list.Children.Add(box);
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        demoMode = args.Length == 1 && args[0] == "--demo";
        arguments = demoMode ? new string[0] : args;
        dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CrateMusic",
            "Desktop"
        );
        if (demoMode)
            dir = Path.Combine(Path.GetTempPath(), "CrateImport-" + Guid.NewGuid().ToString("N"));
        using (
            var mutex = new Mutex(
                false,
                demoMode ? "Local\\CrateImportDemo" : "Local\\CrateMusicDesktop"
            )
        )
        {
            bool acquired;
            try
            {
                acquired = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }
            if (!acquired)
            {
                MessageBox.Show("Crate is already open. Drop files into the open window.");
                return;
            }
            try
            {
                Directory.CreateDirectory(dir);
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                var app = new Application();
                SynchronizationContext.SetSynchronizationContext(
                    new System.Windows.Threading.DispatcherSynchronizationContext(app.Dispatcher)
                );
                var window = new Sorter();
#if PROJECT_TEST
                window.ContentRendered += (o, e) => window.ProjectChecks();
#endif
                app.Run(window);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Crate");
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }
    }
}
