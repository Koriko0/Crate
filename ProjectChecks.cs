using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Path = System.IO.Path;

partial class Sorter
{
    bool ran;

    void Capture(string file)
    {
        UpdateLayout();
        var pic = new RenderTargetBitmap(
            (int)ActualWidth,
            (int)ActualHeight,
            96,
            96,
            PixelFormats.Pbgra32
        );
        pic.Render(this);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(pic));
        using (var f = File.Create(Path.Combine(dir, file)))
            enc.Save(f);
    }

    async void ProjectChecks()
    {
        if (ran)
            return;
        ran = true;
        test = true;
        dir = Path.Combine(Environment.CurrentDirectory, "check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Home();
            Capture("welcome.png");
            if (
                PlaylistId("https://music.youtube.com/watch?v=abcdefghijk&list=PLabcd12345&x=1")
                    != "PLabcd12345"
                || PlaylistId("https://youtube.com.example.com/playlist?list=PLabcd12345") != null
                || PlaylistId("https://www.youtube.com/watch?v=abcdefghijk") != null
            )
                throw new Exception("Playlist links");
            if (File.Exists("fixture.txt"))
            {
                var v = new Microsoft.Web.WebView2.Wpf.WebView2 { Width = 450, Height = 260 };
                home.Children.Add(v);
                try
                {
                    var ids = await ReadPlaylist(
                        v,
                        PlaylistId(File.ReadAllText("fixture.txt")),
                        System.Threading.CancellationToken.None
                    );
                    File.WriteAllLines(Path.Combine(dir, "ids.txt"), ids);
                    var keys = ids.Distinct().Take(12).ToArray();
                    var source = await FetchLines(
                        keys,
                        n => { },
                        System.Threading.CancellationToken.None
                    );
                    var loaded = ParseText(source, false);
                    if (
                        !loaded.Tracks.Select(t => t.Id).SequenceEqual(keys)
                        || loaded.Tracks.All(t => t.LinkOnly)
                    )
                        throw new Exception("Failed metadata roundtrip");
                    File.WriteAllLines(Path.Combine(dir, "source.txt"), source);
                    ImportDialog(source, "YouTube playlist", true);
                    File.Copy(Path.Combine(dir, "import.png"), Path.Combine(dir, "online.png"));
                }
                finally
                {
                    v.Dispose();
                    home.Children.Remove(v);
                }
            }

            var file1 = Path.Combine(dir, "List 1.txt");
            var file2 = Path.Combine(dir, "List 2.txt");
            File.WriteAllLines(
                file1,
                new[] { "A Band - Sample One", "Song - Artist - https://youtu.be/abcdefghijk" }
            );
            File.WriteAllLines(
                file2,
                new[] { "A Band - Sample One", "Artist - Sample Two", "invalid" }
            );
            HandleFiles(new[] { file1, file2 });
            if (!File.Exists(Path.Combine(dir, "import.png")))
                throw new Exception("Import dialog");
            var results = ParseText(
                new[]
                {
                    "Sample Artist - Morning",
                    "sample artist - morning",
                    "Track - Live - Example - https://music.youtube.com/watch?v=M7lc1UVf-VE",
                    "https://youtu.be/M7lc1UVf-VE",
                    "https://youtu.be/abcdefghijk",
                    "bad row",
                    "Artist - Café",
                },
                false
            );
            if (
                results.Tracks.Count != 4
                || results.Duplicates != 2
                || results.Invalid != 1
                || results.Tracks[1].Title != "Track - Live"
                || results.Tracks[0].Artist != "Sample Artist"
                || !results.Tracks[2].LinkOnly
            )
                throw new Exception("Parsing");
            if (ParseText(new[] { "Morning - Artist" }, true).Tracks[0].Title != "Morning")
                throw new Exception("Swap");
            string a = Path.Combine(dir, "First.crate"),
                b = Path.Combine(dir, "Second.crate");
            CreateProject(a, results.Tracks);
            Capture("new.png");
            Change(x => x.Lists.Add(new ListInfo { Name = "Mix", Color = mint }));
            Assign(0);
            string first = Path.Combine(live, "Mix.txt");
            if (File.ReadAllLines(first).Single() != "Sample Artist - Morning")
                throw new Exception("Text export");
            CreateProject(b, ParseText(new[] { "Other - Music", "Third - Song" }, false).Tracks);
            Change(x => x.Lists.Add(new ListInfo { Name = "Mix", Color = mint }));
            Assign(0);
            if (
                File.ReadAllLines(Path.Combine(live, "Mix.txt")).Single() != "Other - Music"
                || File.ReadAllLines(first).Single() != "Sample Artist - Morning"
            )
                throw new Exception("Isolation");
            OpenFile(a);
            if (S.Queue.Count != 3 || S.Lists[0].Items.Count != 1)
                throw new Exception("Reload");
            Change(null);
            if (File.ReadAllLines(first).Length != 0)
                throw new Exception("Undo");
            try
            {
                CreateProject(a, results.Tracks);
                throw new Exception("Overwrite");
            }
            catch (IOException) { }
            File.WriteAllText(Path.Combine(dir, "broken.crate"), "{}");
            try
            {
                OpenFile(Path.Combine(dir, "broken.crate"));
                throw new Exception("Invalid file accepted");
            }
            catch (IOException) { }
            if (save != a)
                throw new Exception("Lost active project");
            Swap(
                0,
                new Track
                {
                    Title = "New",
                    Artist = "Group",
                    Id = "a1b2c3d4e5f",
                }
            );
            OpenFile(a);
            if (Song(S, 0).Title != "New")
                throw new Exception("Text replacement");
            for (int i = 0; i < 25; i++)
            {
                OpenFile(b);
                Skip();
                OpenFile(a);
                Assign(0);
                Change(null);
            }
            var demo = ParseText(File.ReadAllLines("Sample.txt"), false);
            CreateProject(Path.Combine(dir, "Demo.crate"), demo.Tracks);
            string[] titles =
            {
                "Late Night",
                "Road Trip",
                "Study",
                "Weekend",
                "Indie",
                "On Repeat",
                "Focus",
                "Morning",
                "Acoustic",
                "Running",
            };
            for (int i = 0; i < titles.Length; i++)
                Change(x =>
                    x.Lists.Add(
                        new ListInfo { Name = titles[i], Color = colors[i % colors.Length] }
                    )
                );
            Assign(0);
            Assign(1);
            Assign(2);
            Assign(0);
            if (
                S.Queue.Count != 2
                || File.ReadAllLines(Path.Combine(live, "Late Night.txt")).Length != 2
            )
                throw new Exception("Playlist contents");
            Capture("Crate.png");
            File.WriteAllText(
                Path.Combine(dir, "result"),
                "PASS: import, switching, undo, reload, isolation, validation, replacement and playlist output"
            );
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(dir, "result"), e.ToString());
        }
        Close();
    }
}
