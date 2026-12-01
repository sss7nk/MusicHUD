using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using static SenkifyMH.App.Visual;
using Track = SenkifyMH.Core.Track;

namespace SenkifyMH.App;

internal sealed partial class MainWindow
{
    private StackPanel? homeShelves;
    private Track[] homeTracks = [];
    private string[] homeLists = [];

    private FrameworkElement Home()
    {
        homeTracks = [];
        homeLists = [];
        homeShelves = new StackPanel();
        return new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = homeShelves
        };
    }

    private void RefreshHome()
    {
        var state = model.State;
        var recently = state.History.Select(model.Find).OfType<Track>().Distinct().Take(3).ToArray();
        var added = state.Tracks.OrderByDescending(track => track.AddedUtc).Take(3).ToArray();
        var favorites = state.Tracks.Where(track => state.Favorites.Contains(track.Path)).Take(3).ToArray();
        var pinned = state.Pinned.Where(state.Lists.ContainsKey).Order().Take(4).ToArray();
        var snapshot = new[] { model.Current }.OfType<Track>().Concat(recently).Concat(added).Concat(favorites).ToArray();
        var keys = pinned.Prepend($"{recently.Length}/{added.Length}/{favorites.Length}/{model.Current is not null}").ToArray();
        var panel = homeShelves!;
        if (panel.Children.Count > 0 && homeTracks.SequenceEqual(snapshot) && homeLists.SequenceEqual(keys)) return;
        homeTracks = snapshot;
        homeLists = keys;
        panel.Children.Clear();

        var hero = new DockPanel();
        var active = model.Current ?? added.FirstOrDefault();
        if (active is not null)
        {
            var art = new TrackImage { DataContext = active, Width = 94, Height = 94, Margin = new Thickness(12, 0, 0, 0) };
            Put(hero, art, Dock.Right);
        }
        var copy = new StackPanel();
        copy.Children.Add(Text("SenkifyMH", 39, Ink, true));
        var preview = Text(Caption("Early preview. The app is still in development. Bugs and unfinished features are expected.",
            "Ранняя тестовая версия. Приложение ещё в разработке: возможны ошибки и недоработки."), 14, Ink, true);
        preview.TextWrapping = TextWrapping.Wrap;
        preview.TextTrimming = TextTrimming.None;
        preview.Margin = new Thickness(0, 3, 0, 6);
        copy.Children.Add(preview);
        var intro = Text(active is null
            ? Caption("Add your music to start listening.", "Добавьте музыку, чтобы начать слушать.")
            : model.Current is not null ? active.Title + " · " + active.Artist
                : Caption("Your music, ready to play.", "Ваша музыка готова к воспроизведению."), 14, Muted);
        intro.Margin = new Thickness(0, 2, 0, 11);
        copy.Children.Add(intro);
        var actions = new WrapPanel();
        if (model.Current is not null)
            actions.Children.Add(Visual.Button(Caption("Continue listening", "Продолжить слушать"),
                () => { if (!model.Playing) model.TogglePlay(); }, accent: true));
        actions.Children.Add(Visual.Button(Caption("Add files", "Добавить файлы"), () => _ = PickAudio(false), accent: active is null));
        actions.Children.Add(Visual.Button(Caption("Choose folder", "Выбрать папку"), PickFolder));
        actions.Children.Add(Visual.Button(active is null ? Caption("Import collection", "Импортировать коллекцию") : Caption("Open library", "Открыть музыку"),
            () => Go(active is null ? "import" : "library")));
        copy.Children.Add(actions);
        hero.Children.Add(copy);
        var heroCard = Card(hero);
        heroCard.Background = Fade(Surface, .82);
        heroCard.Padding = new Thickness(18, 15, 17, 15);
        panel.Children.Add(heroCard);
        if (active is null) return;

        var shelves = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        AddShelf(Caption("Recently played", "Недавно слушали"), recently, "recent");
        AddShelf(Caption("Recently added", "Недавно добавлено"), added, "library");
        AddShelf(Caption("Favorites", "Любимые"), favorites, "favorites");
        if (pinned.Length > 0)
        {
            var playlists = new StackPanel();
            playlists.Children.Add(SectionLink(Caption("Pinned playlists", "Закреплённые плейлисты"), "playlists"));
            foreach (var name in pinned)
            {
                var item = Visual.Button(name, () => { playlist = name; Go("playlists"); });
                item.HorizontalContentAlignment = HorizontalAlignment.Left;
                item.Margin = new Thickness(0, 2, 0, 1);
                playlists.Children.Add(item);
            }
            shelves.Children.Add(Card(playlists));
        }
        panel.Children.Add(shelves);

        void AddShelf(string name, Track[] tracks, string target)
        {
            if (tracks.Length == 0) return;
            var content = new StackPanel();
            content.Children.Add(SectionLink(name, target));
            foreach (var track in tracks)
            {
                var item = Visual.Button(track.Title, () => model.StartTrack(track, tracks),
                    track.Title + " · " + track.Artist);
                item.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                item.Background = System.Windows.Media.Brushes.Transparent;
                item.BorderBrush = System.Windows.Media.Brushes.Transparent;
                item.Padding = new Thickness(2, 3, 5, 3);
                var row = new DockPanel { LastChildFill = true };
                Put(row, new TrackImage { DataContext = track, Width = 30, Height = 30, Margin = new Thickness(0, 0, 8, 0) }, Dock.Left);
                var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                labels.Children.Add(Text(track.Title, 13, Ink, true));
                labels.Children.Add(Text(track.Artist, 11, Muted));
                row.Children.Add(labels);
                item.Content = row;
                content.Children.Add(item);
            }
            shelves.Children.Add(Card(content));
        }
    }

    private Button SectionLink(string title, string target)
    {
        var label = Visual.Button(title, () => Go(target));
        label.HorizontalContentAlignment = HorizontalAlignment.Left;
        label.Foreground = Ink;
        label.Background = System.Windows.Media.Brushes.Transparent;
        label.BorderBrush = System.Windows.Media.Brushes.Transparent;
        label.Padding = new Thickness(1, 1, 4, 4);
        label.FontSize = 17;
        label.FontWeight = FontWeights.SemiBold;
        return label;
    }

    private static Border Card(UIElement content) => new()
    {
        Background = Surface,
        BorderBrush = Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(14),
        Padding = new Thickness(12, 8, 12, 11),
        Margin = new Thickness(0, 0, 8, 9),
        Child = content
    };
}
