using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

partial class Sorter
{
    Track Song(State state, int slot)
    {
        Track item;
        return state.Replacements.TryGetValue(songs[slot].Id, out item) ? item : songs[slot];
    }

    string OutputLine(State state, int slot)
    {
        Track item = Song(state, slot);
        return item == songs[slot] ? item.Line : "https://music.youtube.com/watch?v=" + item.Id;
    }

    static bool ValidId(string id)
    {
        return id != null && Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{11}\z");
    }

    void ValidateReplacements(State state)
    {
        if (
            state.Replacements == null
            || state.Replacements.Any(p =>
                !ValidKey(p.Key)
                || p.Value == null
                || !ValidId(p.Value.Id)
                || string.IsNullOrWhiteSpace(p.Value.Title)
                || string.IsNullOrWhiteSpace(p.Value.Artist)
            )
        )
            throw new IOException("Invalid replacement data. Saved project was left untouched.");
    }

    static string VideoId(string raw)
    {
        Uri u;
        if (
            !Uri.TryCreate(raw.Trim(), UriKind.Absolute, out u)
            || (u.Scheme != "https" && u.Scheme != "http")
        )
            return null;
        string[] parts = u.AbsolutePath.Trim('/').Split('/');
        string id = null;
        if (u.Host == "youtu.be")
            id = parts[0];
        else if (
            u.Host == "youtube.com"
            || u.Host == "www.youtube.com"
            || u.Host == "m.youtube.com"
            || u.Host == "music.youtube.com"
        )
        {
            if (parts[0] == "watch")
                id = System.Web.HttpUtility.ParseQueryString(u.Query)["v"];
            else if (
                parts.Length == 2
                && (parts[0] == "shorts" || parts[0] == "live" || parts[0] == "embed")
            )
                id = parts[1];
        }
        return ValidId(id) ? id : null;
    }

    bool Taken(int slot, string key)
    {
        return Enumerable
            .Range(0, songs.Count)
            .Any(i => i != slot && Song(S, i).Id == key && !S.Removed.Contains(i));
    }

    bool Swap(int slot, Track item)
    {
        if (
            !ValidId(item.Id)
            || string.IsNullOrWhiteSpace(item.Title)
            || string.IsNullOrWhiteSpace(item.Artist)
            || Taken(slot, item.Id)
        )
            return false;
        State old = S;
        Change(x =>
        {
            if (item.Id == songs[slot].Id)
                x.Replacements.Remove(songs[slot].Id);
            else
                x.Replacements[songs[slot].Id] = item;
        });
        return old != S;
    }

    public class Details
    {
        public string title { get; set; }
        public string author_name { get; set; }
    }

    static async Task<Track> Lookup(string key)
    {
        if (!ValidId(key))
            return null;
        return await Task.Run(() =>
        {
            try
            {
                var req = WebRequest.Create(
                    "https://www.youtube.com/oembed?url=https%3A%2F%2Fwww.youtube.com%2Fwatch%3Fv%3D"
                        + key
                        + "&format=json"
                );
                req.Timeout = 9000;
                using (var res = req.GetResponse())
                using (var reader = new StreamReader(res.GetResponseStream()))
                {
                    var info = new JavaScriptSerializer().Deserialize<Details>(reader.ReadToEnd());
                    string artist = Regex.Replace(info.author_name, @" - Topic$", "").Trim(),
                        title = info.title.Trim();
                    if (title.StartsWith(artist + " - ", StringComparison.OrdinalIgnoreCase))
                        title = title.Substring(artist.Length + 3);
                    return new Track
                    {
                        Id = key,
                        Title = title,
                        Artist = artist,
                    };
                }
            }
            catch
            {
                return null;
            }
        });
    }

    static TextBox Field(string value, int limit)
    {
        return new TextBox
        {
            Text = value,
            MaxLength = limit,
            Height = 36,
            VerticalContentAlignment = VerticalAlignment.Center,
            FontSize = 14,
            Background = B("#242731"),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderBrush = B("#474A57"),
            Padding = new Thickness(8, 0, 8, 0),
        };
    }

    void ReplaceSong(Window owner, int slot)
    {
        EndPreview(false);
        var original = Song(S, slot);
        var win = new Window
        {
            Owner = owner,
            Title = "Replace song  |  Crate",
            Background = B(bg),
            FontFamily = FontFamily,
            Width = Math.Min(1080, SystemParameters.WorkArea.Width),
            Height = Math.Min(780, SystemParameters.WorkArea.Height),
            MinWidth = 730,
            MinHeight = 520,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        var layout = Rows(42, 50, -1, 46, 52, 46);
        layout.Margin = new Thickness(20, 8, 20, 12);
        win.Content = layout;
        var heading = T(
            "Replacing   " + original.Title + "   ·   " + original.Artist,
            18,
            "#FFFFFF",
            true
        );
        heading.ToolTip = heading.Text;
        Add(layout, heading, 0);
        var query = Field(original.Title + " " + original.Artist, 350);
        var url = Field("", 2000);
        url.ToolTip = "Paste a YouTube or YouTube Music link";
        var title = Field("", 350);
        var artist = Field("", 200);
        var status = T("Select a video in the results, or paste a YouTube link below.", 13, dim);
        var web = new WebView2();
        Add(layout, web, 2);
        var footer = new DockPanel();
        Add(layout, footer, 5);
        var confirm = Btn("Replace song", () => { }, true);
        Action<bool> enable = on =>
        {
            confirm.IsEnabled = on;
            confirm.Opacity = on ? 1 : .42;
            title.IsEnabled = artist.IsEnabled = on;
        };
        enable(false);
        var cancel = Btn("Cancel", () => win.Close());
        foreach (var b in new[] { confirm, cancel })
        {
            DockPanel.SetDock(b, Dock.Right);
            footer.Children.Add(b);
        }
        footer.Children.Add(status);
        var fields = new Grid();
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        for (int n = 0; n < 2; n++)
        {
            var pair = new DockPanel
            {
                Margin = n == 0 ? new Thickness(0, 0, 8, 0) : new Thickness(8, 0, 0, 0),
            };
            pair.Children.Add(T(n == 0 ? "Title   " : "Artist   ", 14, dim));
            pair.Children.Add(n == 0 ? title : artist);
            Grid.SetColumn(pair, n);
            fields.Children.Add(pair);
        }
        Add(layout, fields, 4);
        var address = new DockPanel();
        address.Children.Add(T("YouTube link   ", 14, dim));
        address.Children.Add(url);
        Add(layout, address, 3);
        bool closed = false,
            fromVideo = false,
            settingLink = false;
        string candidate = null;
        int revision = 0;
        url.TextChanged += async (o, e) =>
        {
            if (!settingLink)
                fromVideo = false;
            int ticket = ++revision;
            candidate = null;
            enable(false);
            title.Clear();
            artist.Clear();
            string key = VideoId(url.Text);
            if (key == null)
            {
                status.Text = "Choose a video or paste a valid YouTube link.";
                return;
            }
            if (key == original.Id)
            {
                status.Text = "This is the current recording. Choose another video.";
                return;
            }
            if (Taken(slot, key))
            {
                status.Text = "This recording is already in your library.";
                return;
            }
            status.Text = "Checking the recording…";
            await Task.Delay(180);
            if (closed || revision != ticket)
                return;
            var data = await Lookup(key);
            if (closed || revision != ticket)
                return;
            if (data == null)
            {
                status.Text =
                    "Could not verify this recording. Check the link or try another video.";
                return;
            }
            candidate = key;
            title.Text = data.Title;
            artist.Text = data.Artist;
            enable(true);
            status.Text = "Check the title and artist. YouTube may show the channel name.";
        };
        confirm.Click += (o, e) =>
        {
            if (candidate == null || title.Text.Trim() == "" || artist.Text.Trim() == "")
            {
                status.Text = "Enter a title and artist.";
                return;
            }
            if (
                Swap(
                    slot,
                    new Track
                    {
                        Id = candidate,
                        Title = title.Text.Trim(),
                        Artist = artist.Text.Trim(),
                    }
                )
            )
                win.Close();
        };
        Func<string> searchUrl = () =>
            "https://www.youtube.com/results?search_query="
            + Uri.EscapeDataString(query.Text.Trim());
        Action search = () =>
        {
            if (web.CoreWebView2 == null || closed)
                return;
            url.Clear();
            web.CoreWebView2.Navigate(searchUrl());
        };
        var top = new DockPanel();
        Add(layout, top, 1);
        var launch = Btn(
            "Browser ↗",
            () =>
            {
                try
                {
                    System.Diagnostics.Process.Start(searchUrl());
                }
                catch
                {
                    status.Text = "Open YouTube in your browser and paste the link below.";
                }
            }
        );
        var go = Btn("Search YouTube", search, true);
        foreach (var b in new[] { launch, go })
        {
            DockPanel.SetDock(b, Dock.Right);
            top.Children.Add(b);
        }
        top.Children.Add(query);
        query.KeyDown += (o, e) =>
        {
            if (e.Key == Key.Enter)
            {
                search();
                e.Handled = true;
            }
        };
        win.Loaded += async (o, e) =>
        {
            try
            {
                var env = await CoreWebView2Environment.CreateAsync(
                    null,
                    Path.Combine(dir, "SearchWebView")
                );
                if (closed)
                    return;
                await web.EnsureCoreWebView2Async(env);
                if (closed)
                    return;
                var core = web.CoreWebView2;
                core.SourceChanged += (s, a) =>
                {
                    if (closed)
                        return;
                    string key = VideoId(core.Source);
                    if (key != null && VideoId(url.Text) != key)
                    {
                        fromVideo = true;
                        settingLink = true;
                        url.Text = "https://www.youtube.com/watch?v=" + key;
                        settingLink = false;
                    }
                    else if (key == null && fromVideo)
                        url.Clear();
                };
                core.NewWindowRequested += (s, a) =>
                {
                    a.Handled = true;
                    string key = VideoId(a.Uri);
                    if (key != null)
                        core.Navigate("https://www.youtube.com/watch?v=" + key);
                };
                search();
            }
            catch
            {
                if (!closed)
                {
                    status.Text = "Use Browser to search, then paste the video link below.";
                    web.Visibility = Visibility.Collapsed;
                }
            }
        };
        win.Closed += (o, e) =>
        {
            closed = true;
            web.Dispose();
        };
        win.ShowDialog();
        PreparePreview();
    }
}
