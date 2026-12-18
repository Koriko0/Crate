using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

partial class Sorter
{
    static bool demoMode;

    static string PlaylistId(string input)
    {
        Uri url;
        if (
            !Uri.TryCreate(input.Trim(), UriKind.Absolute, out url)
            || (url.Scheme != "https" && url.Scheme != "http")
        )
            return null;
        string[] hosts =
        {
            "youtube.com",
            "www.youtube.com",
            "music.youtube.com",
            "m.youtube.com",
            "youtu.be",
        };
        if (!hosts.Contains(url.Host) || !url.IsDefaultPort || url.UserInfo != "")
            return null;
        var id = System.Web.HttpUtility.ParseQueryString(url.Query)["list"];
        if (
            id == null
            || !Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{8,160}\z")
            || id.StartsWith("RD", StringComparison.Ordinal)
        )
            return null;
        return id;
    }

    async Task<string[]> ReadPlaylist(WebView2 view, string list, CancellationToken token)
    {
        var env = await CoreWebView2Environment.CreateAsync(
            null,
            Path.Combine(dir, "PlaylistWebView")
        );
        token.ThrowIfCancellationRequested();
        await view.EnsureCoreWebView2Async(env);
        token.ThrowIfCancellationRequested();
        var core = view.CoreWebView2;
        core.IsMuted = true;
        core.SetVirtualHostNameToFolderMapping(
            "app.crate.local",
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "player"),
            CoreWebView2HostResourceAccessKind.Deny
        );
        string url = "https://app.crate.local/playlist.html?list=" + list;
        var message = new TaskCompletionSource<string>();
        core.WebMessageReceived += (o, e) =>
        {
            if (e.Source == url)
                message.TrySetResult(e.TryGetWebMessageAsString());
        };
        core.NavigationStarting += (o, e) =>
        {
            if (e.Uri != url)
                e.Cancel = true;
        };
        core.NewWindowRequested += (o, e) =>
        {
            e.Handled = true;
        };
        core.Navigate(url);
        if (await Task.WhenAny(message.Task, Task.Delay(25000, token)) != message.Task)
        {
            token.ThrowIfCancellationRequested();
            throw new IOException("YouTube did not respond. Check your connection and try again.");
        }
        var result = await message.Task;
        if (!result.StartsWith("ids:"))
            throw new IOException(
                "YouTube returned no tracks. Check that this is a public or unlisted playlist and embedding is allowed."
            );
        var ids = result.Substring(4).Split(',');
        if (ids.Any(i => !ValidId(i)))
            throw new IOException("YouTube returned an invalid track list.");
        return ids;
    }

    void AddUrlInput(StackPanel intro)
    {
        var panel = new DockPanel { Width = 536, HorizontalAlignment = HorizontalAlignment.Center };
        var box = Field("", 3000);
        box.ToolTip = "Paste a playlist URL containing list=";
        var hint = T("youtube.com/playlist?list=…", 14, dim);
        hint.Margin = new Thickness(10, 0, 0, 0);
        hint.IsHitTestVisible = false;
        var shell = new Grid();
        shell.Children.Add(box);
        shell.Children.Add(hint);
        var note = T("Or drop one or more TXT files anywhere in Crate", 13, dim);
        note.HorizontalAlignment = HorizontalAlignment.Center;
        note.Margin = new Thickness(0, 17, 0, 12);
        box.TextChanged += (o, e) =>
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            note.Foreground = B(dim);
            note.Text = "Or drop one or more TXT files anywhere in Crate";
        };
        Action start = () =>
        {
            var id = PlaylistId(box.Text);
            if (id == null)
            {
                note.Foreground = B("#FFAC9D");
                note.Text =
                    "Use a YouTube playlist link with list=, not a single track, Mix or private library.";
                box.Focus();
                return;
            }
            ImportPlaylist(id);
        };
        var button = Btn("Import playlist", start, true);
        button.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(button, Dock.Right);
        panel.Children.Add(button);
        panel.Children.Add(shell);
        intro.Children.Add(panel);
        intro.Children.Add(note);
        box.KeyDown += (o, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                start();
            }
        };
        if (demoMode)
            box.Loaded += (o, e) => box.Focus();
    }

    static void SaveSource(Window parent, string[] lines, string name)
    {
        var d = new SaveFileDialog
        {
            FileName = Safe(name) + " - Source.txt",
            Filter = "Text file (*.txt)|*.txt",
            DefaultExt = ".txt",
            OverwritePrompt = true,
        };
        if (d.ShowDialog(parent) != true)
            return;
        try
        {
            Atomic(d.FileName, string.Join("\r\n", lines) + "\r\n");
        }
        catch (Exception ex)
        {
            MessageBox.Show(parent, ex.Message, "Unable to save TXT");
        }
    }

    static string SourceLine(string key, Track data)
    {
        string link = "https://music.youtube.com/watch?v=" + key;
        if (data == null || !Clean(data.Artist) || !Clean(data.Title))
            return link;
        return data.Title + " - " + data.Artist.Replace(" - ", " – ") + " - " + link;
    }

    static async Task<string[]> FetchLines(
        string[] ids,
        Action<int> progress,
        CancellationToken token
    )
    {
        var result = new string[ids.Length];
        int next = 0,
            completed = 0;
        Func<Task> worker = async () =>
        {
            while (next < ids.Length)
            {
                token.ThrowIfCancellationRequested();
                int i = next++;
                Track t = await Lookup(ids[i]);
                token.ThrowIfCancellationRequested();
                result[i] = SourceLine(ids[i], t);
                progress(++completed);
            }
        };
        await Task.WhenAll(worker(), worker(), worker());
        return result;
    }

    void ImportPlaylist(string id)
    {
        var win = new Window
        {
            Owner = this,
            Title = "Import playlist",
            Background = B(bg),
            FontFamily = FontFamily,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 650,
            Height = 574,
            ResizeMode = ResizeMode.NoResize,
        };
        var layout = Rows(44, 252, 42, 12, 65, 52);
        layout.Margin = new Thickness(24, 12, 24, 14);
        win.Content = layout;
        var status = T("Reading playlist…", 21, "#FFFFFF", true);
        Add(layout, status, 0);
        var web = new WebView2
        {
            Width = 448,
            Height = 252,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        Add(layout, web, 1);
        var line = T("Waiting for YouTube", 14, mint, true);
        Add(layout, line, 2);
        var bar = new ProgressBar
        {
            Minimum = 0,
            Height = 6,
            IsIndeterminate = true,
            Background = B("#30333E"),
            Foreground = B(mint),
            BorderThickness = new Thickness(0),
        };
        Add(layout, bar, 3);
        var note = T(
            "Keep this window open. You can cancel without changing your project.",
            14,
            dim
        );
        note.TextWrapping = TextWrapping.Wrap;
        Add(layout, note, 4);
        var actions = Row();
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        Add(layout, actions, 5);
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        string[] lines = null;
        string[] issues = null;
        bool proceed = false;
        actions.Children.Add(Btn("Cancel", () => win.Close()));
        var report = Btn("Save report…", () => SaveSource(win, issues, "Missing metadata"));
        report.Visibility = Visibility.Collapsed;
        actions.Children.Add(report);
        var review = Btn(
            "Review tracks  →",
            () =>
            {
                proceed = true;
                win.Close();
            },
            true
        );
        review.Visibility = Visibility.Collapsed;
        actions.Children.Add(review);
        win.Closed += (o, e) =>
        {
            cts.Cancel();
            web.Dispose();
        };
        win.Loaded += async (o, e) =>
        {
            try
            {
                var raw = await ReadPlaylist(web, id, token);
                token.ThrowIfCancellationRequested();
                var unique = new HashSet<string>();
                var keys = raw.Where(i => unique.Add(i)).ToArray();
                int duplicates = raw.Length - keys.Length;
                if (raw.Length >= 200)
                {
                    note.Foreground = B("#F6CC72");
                    note.Text =
                        "YouTube returned "
                        + raw.Length
                        + " entries. Check for missing tracks before saving a long playlist.";
                }
                status.Text = "Looking up track details";
                bar.IsIndeterminate = false;
                bar.Maximum = keys.Length;
                Action<int> progress = n =>
                {
                    line.Text = n + " / " + keys.Length + " tracks checked";
                    bar.Value = n;
                };
                progress(0);
                lines = await FetchLines(keys, progress, token);
                token.ThrowIfCancellationRequested();
                issues = lines
                    .Where(l => l.StartsWith("https://music.youtube.com/watch?v="))
                    .ToArray();
                status.Text = keys.Length + (keys.Length == 1 ? " track ready" : " tracks ready");
                line.Text =
                    raw.Length
                    + " entries returned   •   "
                    + duplicates
                    + " duplicates removed   •   "
                    + issues.Length
                    + " missing details";
                note.Text =
                    (
                        raw.Length >= 200
                            ? "Possible partial import. If YouTube shows more entries, use a complete TXT list instead."
                            : "Compare the count with YouTube. Hidden or unavailable videos may be omitted."
                    ) + (issues.Length > 0 ? " Unverified tracks are kept as links." : "");
                if (issues.Length > 0)
                    report.Visibility = Visibility.Visible;
                review.Visibility = Visibility.Visible;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested)
                    return;
                status.Text = "Could not load playlist";
                line.Text = "Check the link or try a TXT file.";
                bar.IsIndeterminate = false;
                note.Text = ex.Message;
            }
        };
        win.ShowDialog();
        if (proceed && lines != null)
            ImportDialog(lines, "YouTube playlist", true);
    }
}
