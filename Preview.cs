using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

partial class Sorter
{
    WebView2 player;
    Button preview;
    Grid deck = Rows(32, -1, 46);
    TextBlock label = T("Preview", 14, mint, true);
    DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
    int current = -1;

    void SetupDeck()
    {
        deck.Visibility = Visibility.Collapsed;
        deck.HorizontalAlignment = HorizontalAlignment.Center;
        deck.VerticalAlignment = VerticalAlignment.Center;
        Add(deck, label, 0);
        var link = Btn(
            "Open in YouTube Music  ↗",
            () =>
            {
                if (current < 0)
                    return;
                string url = "https://music.youtube.com/watch?v=" + Song(S, current).Id;
                EndPreview();
                try
                {
                    System.Diagnostics.Process.Start(url);
                }
                catch (Exception e)
                {
                    MessageBox.Show(e.Message);
                }
            }
        );
        link.HorizontalAlignment = HorizontalAlignment.Left;
        Add(deck, link, 2);
        Add(main, deck, 2);
        stage.SizeChanged += (o, e) => FitDeck();
        main.SizeChanged += (o, e) => FitDeck();
        watch.Tick += (o, e) =>
        {
            watch.Stop();
            label.Text = "Still loading • Try YouTube Music";
        };
        Loaded += (o, e) => PreparePreview();
        Closed += (o, e) => EndPreview(false);
        StateChanged += (o, e) =>
        {
            if (WindowState == WindowState.Minimized)
                EndPreview();
        };
    }

    void FitDeck()
    {
        double width = main.ActualWidth,
            height = stage.ActualHeight;
        if (width <= 0 || height <= 0)
            return;
        deck.Width = Math.Min(500, width * .46);
        deck.Height = Math.Max(278, Math.Min(height, deck.Width * .5625 + 78));
        if (current < 0 || stage.Children.Count == 0)
            return;
        // Keep the combined artwork and player centred in device-independent units.
        const double gap = 36;
        var stack = (StackPanel)((Viewbox)stage.Children[0]).Child;
        stack.Width = 338;
        stack.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double scale = Math.Min(
            1,
            Math.Min(height / stack.DesiredSize.Height, (width - deck.Width - gap) / stack.Width)
        );
        double cover = 282 * scale;
        double lift = Math.Max(
            0,
            (stack.DesiredSize.Height / 2 - stack.Margin.Top - repeat.DesiredSize.Height - 141)
                * scale
        );
        stage.Margin = new Thickness(0, 0, deck.Width + gap, 0);
        deck.Margin = new Thickness(
            cover + gap,
            0,
            0,
            Math.Min(lift * 2, Math.Max(0, height - deck.Height))
        );
    }

    bool ready,
        failed;

    void EndPreview(bool prepare = true)
    {
        watch.Stop();
        current = -1;
        ready = false;
        failed = false;
        deck.Visibility = Visibility.Hidden;
        stage.Margin = new Thickness(0);
        deck.Margin = new Thickness(0);
        if (stage.Children.Count > 0)
            ((StackPanel)((Viewbox)stage.Children[0]).Child).Width = 680;
        if (preview != null)
            preview.Content = "▶  Preview";
        if (player != null)
        {
            var old = player;
            player = null;
            deck.Children.Remove(old);
            old.Dispose();
        }
        if (prepare)
            PreparePreview();
    }

    void PreparePreview()
    {
        if (
            !IsLoaded
            || player != null
            || S.Queue.Count == 0
            || test
            || home.Visibility == Visibility.Visible
            || !ValidId(Song(S, S.Queue[0]).Id)
        )
            return;
        deck.Visibility = Visibility.Hidden;
        FitDeck();
        StartPlayer(S.Queue[0]);
    }

    void PlayReady()
    {
        if (!ready || current < 0 || player == null)
            return;
        try
        {
            deck.UpdateLayout();
            player.CoreWebView2.PostWebMessageAsString("play");
        }
        catch
        {
            label.Text = "Player unavailable • Try YouTube Music";
        }
    }

    void TogglePreview()
    {
        if (current >= 0)
        {
            EndPreview();
            return;
        }
        if (S.Queue.Count == 0 || !ValidId(Song(S, S.Queue[0]).Id))
            return;
        PreparePreview();
        current = S.Queue[0];
        preview.Content = "■  Stop";
        deck.Visibility = Visibility.Visible;
        label.Text = failed ? "Preview unavailable • Try YouTube Music" : "Starting preview…";
        FitDeck();
        if (!failed)
        {
            watch.Start();
            PlayReady();
        }
    }

    async void StartPlayer(int id)
    {
        WebView2 view = null;
        try
        {
            view = new WebView2();
            player = view;
            Add(deck, view, 1);
            var env = await CoreWebView2Environment.CreateAsync(
                null,
                Path.Combine(dir, "PreviewWebView"),
                new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required")
            );
            if (view != player)
                return;
            await view.EnsureCoreWebView2Async(env);
            if (view != player)
                return;
            var core = view.CoreWebView2;
            if (test)
                core.IsMuted = true;
            core.NewWindowRequested += (o, e) =>
            {
                e.Handled = true;
                Uri link;
                if (
                    Uri.TryCreate(e.Uri, UriKind.Absolute, out link)
                    && link.Scheme == "https"
                    && e.IsUserInitiated
                )
                    System.Diagnostics.Process.Start(link.AbsoluteUri);
            };
            core.PermissionRequested += (o, e) =>
            {
                if (e.PermissionKind != CoreWebView2PermissionKind.Autoplay)
                    return;
                Uri origin;
                if (
                    Uri.TryCreate(e.Uri, UriKind.Absolute, out origin)
                    && origin.Scheme == "https"
                    && (origin.Host == "app.crate.local" || origin.Host == "www.youtube.com")
                )
                {
                    e.SavesInProfile = false;
                    e.State = CoreWebView2PermissionState.Allow;
                }
            };
            core.SetVirtualHostNameToFolderMapping(
                "app.crate.local",
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "player"),
                CoreWebView2HostResourceAccessKind.Deny
            );
            string url = "https://app.crate.local/index.html?id=" + Song(S, id).Id;
            core.NavigationStarting += (o, e) =>
            {
                if (e.Uri != url)
                    e.Cancel = true;
            };
            core.WebMessageReceived += (o, e) =>
            {
                if (view != player || e.Source != url)
                    return;
                string msg = e.TryGetWebMessageAsString();
                if (msg == "ready")
                {
                    ready = true;
                    preview.ToolTip = "Ready • Play up to 30 seconds • Space";

                    PlayReady();
                    return;
                }
                if (msg.StartsWith("error"))
                    failed = true;
                if (current != id)
                    return;
                watch.Stop();
                if (msg == "end")
                {
                    Dispatcher.BeginInvoke(
                        new Action(() =>
                        {
                            if (player == view)
                                EndPreview();
                        })
                    );
                    return;
                }
                if (msg.StartsWith("left "))
                    label.Text = "Preview  •  " + msg.Substring(5) + "s remaining";
                else if (msg.StartsWith("error"))
                    label.Text = "Preview unavailable • Try YouTube Music";
                else if (msg == "paused")
                    label.Text = "Paused";
                else if (msg == "playing")
                    label.Text = "Playing preview";
                else if (msg == "click")
                    label.Text = "YouTube requires a click in the player";
            };
            core.Navigate(url);
        }
        catch (Exception)
        {
            if (view == player)
            {
                failed = true;
                watch.Stop();
                label.Text = "Player unavailable • Try YouTube Music";
            }
        }
    }
}
