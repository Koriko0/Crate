using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class Sorter
{
    string live,
        manifest;
    static readonly StringComparer names = StringComparer.OrdinalIgnoreCase;

    static string Safe(string title)
    {
        string name = new string(
            title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()
        ).TrimEnd('.', ' ');
        if (
            name == ""
            || System.Text.RegularExpressions.Regex.IsMatch(
                name,
                @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            )
        )
            name = "_" + name;
        return name;
    }

    static void Atomic(string path, string text, string backup = null)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, text, new System.Text.UTF8Encoding(false));
            if (File.Exists(path))
                File.Replace(temp, path, backup);
            else
                File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    Dictionary<string, ListInfo> FilesFor(State state)
    {
        var result = new Dictionary<string, ListInfo>(names);
        foreach (var p in state.Lists)
        {
            string stem = Safe(p.Name),
                file = stem + ".txt";
            int suffix = 2;
            while (result.ContainsKey(file))
                file = stem + " (" + (suffix++) + ").txt";
            result.Add(file, p);
        }
        return result;
    }

    void Sync(State state, State before = null)
    {
        Directory.CreateDirectory(live);
        var files = FilesFor(state);
        var previous = before == null ? null : FilesFor(before);
        var owned = new HashSet<string>(names);
        if (File.Exists(manifest))
            foreach (var f in File.ReadAllLines(manifest))
            {
                if (
                    f != Path.GetFileName(f)
                    || !f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                    || f.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                )
                    throw new IOException("Invalid playlist index.");
                owned.Add(f);
            }
        foreach (string f in files.Keys)
            if (!owned.Contains(f) && File.Exists(Path.Combine(live, f)))
                throw new IOException(
                    "An unrelated file already exists. Move it or choose a different title. " + f
                );
        if (files.Keys.Any(f => !owned.Contains(f)))
        {
            owned.UnionWith(files.Keys);
            Atomic(manifest, string.Join("\n", owned));
        }
        foreach (var pair in files)
        {
            string path = Path.Combine(live, pair.Key);
            ListInfo old;
            if (
                previous != null
                && previous.TryGetValue(pair.Key, out old)
                && old.Items.SequenceEqual(pair.Value.Items)
                && old.Items.All(i => OutputLine(before, i) == OutputLine(state, i))
                && File.Exists(path)
            )
                continue;
            string data = string.Concat(
                pair.Value.Items.Select(i => OutputLine(state, i) + "\r\n")
            );
            if (!File.Exists(path) || File.ReadAllText(path) != data)
                Atomic(path, data);
        }
        if (owned.Count != files.Count)
        {
            foreach (string f in owned.Except(files.Keys, names))
                File.Delete(Path.Combine(live, f));
            Atomic(manifest, string.Join("\n", files.Keys));
        }
    }

    Canvas overlay = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
    Border ghost,
        hover;
    FrameworkElement sourceCard;
    Point? origin;
    int target = -1;

    void BeginCover(FrameworkElement card, Grid cover)
    {
        sourceCard = card;
        ghost = new Border
        {
            Width = 54,
            Height = 54,
            CornerRadius = new CornerRadius(5),
            Background = new VisualBrush(cover),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1.5),
            Opacity = .97,
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 5,
                Opacity = .6,
            },
        };
        overlay.Children.Add(ghost);
        card.Opacity = .32;
        Mouse.OverrideCursor = Cursors.Hand;
    }

    void MoveCover(Point pt)
    {
        Canvas.SetLeft(ghost, Math.Min(overlay.ActualWidth - 54, pt.X + 6));
        Canvas.SetTop(ghost, Math.Min(overlay.ActualHeight - 54, pt.Y + 8));
        Point local = overlay.TranslatePoint(pt, scroll);
        int index = -1;
        if (new Rect(scroll.RenderSize).Contains(local))
        {
            if (local.Y < 22)
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset - 10);
            else if (local.Y > scroll.ActualHeight - 22)
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 10);
            for (int i = 0; i < tiles.Children.Count; i++)
            {
                var el = tiles.Children[i];
                if (new Rect(el.RenderSize).Contains(overlay.TranslatePoint(pt, el)))
                {
                    index = i;
                    break;
                }
            }
        }
        if (index == target)
            return;
        if (hover != null)
        {
            hover.Background = B(surface);
            hover.BorderThickness = new Thickness(1.5);
        }
        target = index;
        hover = index < 0 ? null : (Border)tiles.Children[index];
        if (hover != null)
        {
            hover.Background = B("#55" + S.Lists[(int)hover.Tag].Color.Substring(1));
            hover.BorderThickness = new Thickness(3);
        }
    }

    void CancelCover()
    {
        origin = null;
        target = -1;
        if (hover != null)
        {
            hover.Background = B(surface);
            hover.BorderThickness = new Thickness(1.5);
            hover = null;
        }
        if (ghost != null)
        {
            overlay.Children.Clear();
            ghost = null;
            sourceCard.Opacity = 1;
            Mouse.OverrideCursor = null;
        }
        var card = sourceCard;
        sourceCard = null;
        if (card != null && card.IsMouseCaptured)
            card.ReleaseMouseCapture();
    }

    void DropCover(int id)
    {
        int index = hover == null ? -1 : (int)hover.Tag;
        CancelCover();
        if (index >= 0 && S.Queue.Count > 0 && S.Queue[0] == id)
            Assign(index);
    }

    void WireCover(StackPanel card, Grid cover, int id)
    {
        card.MouseLeftButtonDown += (o, e) =>
        {
            if (card.CaptureMouse())
            {
                sourceCard = card;
                origin = e.GetPosition(overlay);
                e.Handled = true;
            }
        };
        card.MouseMove += (o, e) =>
        {
            if (origin == null || sourceCard != card)
                return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                CancelCover();
                return;
            }
            var pt = e.GetPosition(overlay);
            if (ghost == null)
            {
                if ((pt - origin.Value).Length < 5)
                    return;
                BeginCover(card, cover);
            }
            MoveCover(pt);
        };
        card.MouseLeftButtonUp += (o, e) =>
        {
            if (sourceCard != card)
                return;
            if (ghost != null)
                MoveCover(e.GetPosition(overlay));
            e.Handled = true;
            DropCover(id);
        };
        card.LostMouseCapture += (o, e) =>
        {
            if (sourceCard == card)
                CancelCover();
        };
        card.MouseWheel += (o, e) =>
        {
            if (ghost != null)
            {
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta * .7);
                e.Handled = true;
            }
        };
    }
}
