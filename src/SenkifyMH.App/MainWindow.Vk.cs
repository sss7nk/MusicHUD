using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text.Json;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using SenkifyMH.Core;
using static SenkifyMH.App.Visual;

namespace SenkifyMH.App;

internal sealed partial class MainWindow
{
    private WebView2? vkBrowser;
    private ContentControl? vkHost;
    private Action<bool, string>? vkPageState;
    private string vkStatus = "";
    private bool vkExpanding;
    private bool vkPolling;
    private long vkPollAt;

    private void DetachVk()
    {
        if (vkHost is not null) vkHost.Content = null;
        vkHost = null;
        vkPageState = null;
    }

    internal void DisposeVk()
    {
        DetachVk();
        vkBrowser?.Dispose();
        vkBrowser = null;
    }

    internal async Task PollVk()
    {
        if (vkPolling || Environment.TickCount64 < vkPollAt || BrowserOnVkMusic() is not { } core) return;
        vkPolling = true;
        vkPollAt = Environment.TickCount64 + 750;
        try
        {
            var json = await core.ExecuteScriptAsync(VkPlayerPage.Read);
            if (ReferenceEquals(core, BrowserOnVkMusic())) model.UpdateVk(VkPlayback.Parse(json));
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException) { }
        finally { vkPolling = false; }
    }

    internal Task ControlVk(string command) => SendVk($"({VkPlayerPage.Controls})({JsonSerializer.Serialize(command)})");

    internal async Task SeekVk(double fraction)
    {
        if (BrowserOnVkMusic() is not { } core) return;
        await ClickVkTarget(core, $"({VkPlayerPage.SeekTarget})({fraction.ToString("R", CultureInfo.InvariantCulture)})");
    }

    private async Task ClickVkTarget(CoreWebView2 core, string script)
    {
        try
        {
            using var target = JsonDocument.Parse(await core.ExecuteScriptAsync(script));
            if (target.RootElement.ValueKind != JsonValueKind.Object || !ReferenceEquals(core, BrowserOnVkMusic())) return;
            var x = target.RootElement.GetProperty("x").GetDouble();
            var y = target.RootElement.GetProperty("y").GetDouble();
            foreach (var type in new[] { "mousePressed", "mouseReleased" })
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
                    JsonSerializer.Serialize(new { type, x, y, button = "left", clickCount = 1 }));
            vkPollAt = 0;
            await PollVk();
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or JsonException) { }
    }

    private async Task SendVk(string script)
    {
        if (BrowserOnVkMusic() is not { } core) return;
        try
        {
            await core.ExecuteScriptAsync(script);
            vkPollAt = 0;
            await PollVk();
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException) { }
    }

    private CoreWebView2? BrowserOnVkMusic()
    {
        var core = vkBrowser?.CoreWebView2;
        if (core is null || !VkPlaylist.IsOfficialNavigation(core.Source) ||
            !Uri.TryCreate(core.Source, UriKind.Absolute, out var uri)) return null;
        return uri.AbsolutePath.StartsWith("/music", StringComparison.Ordinal) ||
            uri.AbsolutePath == "/widget_playlist.php" ? core : null;
    }

    private FrameworkElement VkPage()
    {
        var panel = new DockPanel();
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
        header.Children.Add(Text("VK Музыка", 26, Ink, true));
        var inputRow = new DockPanel();
        var address = Input(model.Settings.VkPlaylistUrl);
        address.Margin = new Thickness(0, 0, 5, 0);
        AutomationProperties.SetName(address, Caption("VK playlist link", "Ссылка на плейлист VK"));
        var message = Text("", 13, Muted);
        message.TextWrapping = TextWrapping.Wrap;
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        VkPlaylist.TryParse(address.Text, out var selected);
        var full = Visual.Button(Caption("Full list", "Полный список"));
        var widget = Visual.Button(Caption("Widget", "Виджет"));
        var expand = Visual.Button(Caption("Load all tracks", "Загрузить все треки"));
        var forget = Visual.Button(Caption("Forget link", "Убрать ссылку"));
        var playAll = Visual.Button(Caption("Play playlist", "Слушать плейлист"), accent: true);
        var bookmarks = new ComboBox { MinWidth = 145, MaxWidth = 340, MinHeight = 32, Margin = new Thickness(0, 0, 5, 0), DisplayMemberPath = nameof(VkBookmark.Name) };
        StyleChoice(bookmarks);
        AutomationProperties.SetName(bookmarks, Caption("Saved VK playlists", "Сохранённые плейлисты VK"));
        var syncingBookmarks = false;
        var browserHost = new ContentControl { Content = vkBrowser };
        vkHost = browserHost;
        var open = Visual.Button(Caption("Open playlist", "Открыть плейлист"));
        open.Click += (_, _) => LoadPlaylist();
        full.Click += (_, _) => Navigate(selected?.FullUrl);
        widget.Click += (_, _) => Navigate(selected?.WidgetUrl);
        actions.Children.Add(open);

        Put(inputRow, actions, Dock.Right);
        inputRow.Children.Add(address);
        header.Children.Add(inputRow);
        var savedRow = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
        savedRow.Children.Add(bookmarks);
        savedRow.Children.Add(forget);
        savedRow.Children.Add(full);
        savedRow.Children.Add(expand);
        savedRow.Children.Add(playAll);
        savedRow.Children.Add(widget);
        header.Children.Add(savedRow);
        header.Children.Add(message);
        Put(panel, header, Dock.Top);
        panel.Children.Add(browserHost);
        void RefreshBookmarks()
        {
            syncingBookmarks = true;
            bookmarks.ItemsSource = model.Settings.VkPlaylists.ToArray();
            bookmarks.SelectedItem = model.Settings.VkPlaylists.Find(save => save.Url == model.Settings.VkPlaylistUrl);
            forget.IsEnabled = bookmarks.SelectedItem is not null;
            syncingBookmarks = false;
        }
        bookmarks.SelectionChanged += (_, _) =>
        {
            if (syncingBookmarks || bookmarks.SelectedItem is not VkBookmark saved || saved.Url == model.Settings.VkPlaylistUrl) return;
            address.Text = saved.Url;
            LoadPlaylist();
        };
        forget.Click += (_, _) =>
        {
            if (bookmarks.SelectedItem is not VkBookmark saved) return;
            model.Settings.VkPlaylists.Remove(saved);
            if (model.Settings.VkPlaylistUrl == saved.Url) model.Settings.VkPlaylistUrl = "";
            model.MarkDirty();
            RefreshBookmarks();
        };
        expand.Click += (_, _) => _ = ExpandVkQueue();
        playAll.Click += (_, _) => _ = PlayVkPlaylist();

        vkPageState = (ready, status) =>
        {
            full.IsEnabled = widget.IsEnabled = ready;
            expand.IsEnabled = playAll.IsEnabled = ready && !vkExpanding && BrowserOnVkMusic() is { } core &&
                !core.Source.Contains("widget_playlist.php", StringComparison.Ordinal);
            RefreshBookmarks();
            open.IsEnabled = ready || vkBrowser is null;
            message.Text = status;
        };
        vkPageState(vkBrowser?.CoreWebView2 is not null, vkStatus);
        panel.Loaded += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(address.Text))
                message.Text = Caption("Paste a VK playlist link to listen online.", "Вставьте ссылку на плейлист VK для прослушивания онлайн.");
            else if (vkBrowser is null)
                LoadPlaylist();
        };
        address.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            LoadPlaylist();
        };
        return panel;

        void LoadPlaylist()
        {
            if (!VkPlaylist.TryParse(address.Text, out var playlist))
            {
                message.Text = Caption("Enter an HTTPS playlist link from vk.ru or vk.com.", "Вставьте HTTPS-ссылку на плейлист с vk.ru или vk.com.");
                return;
            }

            selected = playlist!;
            var canonical = selected.FullUrl.AbsoluteUri;
            address.Text = canonical;
            bool changed = model.Settings.VkPlaylistUrl != canonical;
            model.Settings.VkPlaylistUrl = canonical;
            if (!model.Settings.VkPlaylists.Exists(saved => saved.Url == canonical))
            {
                var name = selected.FullUrl.Segments[^1].Split('_')[1];
                model.Settings.VkPlaylists.Add(new VkBookmark(canonical, $"VK · {name}"));
                changed = true;
            }
            if (changed) model.MarkDirty();
            RefreshBookmarks();
            Navigate(selected.FullUrl);
        }

        async void Navigate(Uri? destination)
        {
            if (destination is null) return;
            if (vkBrowser?.CoreWebView2 is { } existing)
            {
                existing.Navigate(destination.AbsoluteUri);
                return;
            }
            if (vkBrowser is not null) return;

            var view = new WebView2();
            vkBrowser = view;
            browserHost.Content = view;
            UpdatePage(false, Caption("Opening VK Music…", "Открываем VK Музыку…"));
            try
            {
                var environment = await CoreWebView2Environment.CreateAsync(
                    userDataFolder: Path.Combine(model.DataFolder, "VkWebView"));
                if (vkBrowser != view) return;
                await view.EnsureCoreWebView2Async(environment);
                if (vkBrowser != view) return;
                var core = view.CoreWebView2;
                core.Settings.IsWebMessageEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.AreDefaultScriptDialogsEnabled = false;
                core.DownloadStarting += (_, e) => { e.Cancel = true; e.Handled = true; };
                core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
                core.NavigationStarting += (_, e) =>
                {
                    e.Cancel = !VkPlaylist.IsOfficialNavigation(e.Uri);
                    if (!e.Cancel)
                    {
                        model.UpdateVk(null);
                        UpdatePage(false, Caption("Opening VK Music…", "Открываем VK Музыку…"));
                    }
                };
                core.NewWindowRequested += (_, e) =>
                {
                    e.Handled = true;
                    if (VkPlaylist.IsOfficialNavigation(e.Uri)) core.Navigate(e.Uri);
                };
                core.NavigationCompleted += (_, e) =>
                {
                    vkPollAt = 0;
                    UpdatePage(true, e.IsSuccess
                        ? ""
                        : Caption("VK did not load. Check your connection and try again.", "VK не загрузился. Проверьте подключение и повторите попытку."));
                    _ = PollVk();
                    if (e.IsSuccess) _ = UpdateBookmarkName(core);
                };
                UpdatePage(true, vkStatus);
                core.Navigate(destination.AbsoluteUri);
            }
            catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or InvalidOperationException or IOException)
            {
                if (vkBrowser != view) return;
                vkBrowser = null;
                if (vkHost is not null) vkHost.Content = null;
                view.Dispose();
                UpdatePage(false, ex is WebView2RuntimeNotFoundException
                    ? Caption("Install Microsoft Edge WebView2 Runtime to open VK Music.", "Для VK Музыки установите Microsoft Edge WebView2 Runtime.")
                    : Caption("Could not start the VK player. Try opening the playlist again.", "Не удалось запустить плеер VK. Попробуйте открыть плейлист ещё раз."));
            }
        }
    }

    private async Task UpdateBookmarkName(CoreWebView2 core)
    {
        var url = model.Settings.VkPlaylistUrl;
        if (!VkPlaylist.TryParse(core.Source, out var current) || current!.FullUrl.AbsoluteUri != url) return;
        try
        {
            var json = await core.ExecuteScriptAsync(VkPlayerPage.PlaylistTitle);
            if (string.IsNullOrEmpty(JsonSerializer.Deserialize<string>(json)))
            {
                await Task.Delay(750);
                if (!ReferenceEquals(core, BrowserOnVkMusic()) || url != model.Settings.VkPlaylistUrl) return;
                json = await core.ExecuteScriptAsync(VkPlayerPage.PlaylistTitle);
            }
            var name = JsonSerializer.Deserialize<string>(json)?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120 || url != model.Settings.VkPlaylistUrl) return;
            int index = model.Settings.VkPlaylists.FindIndex(save => save.Url == url);
            if (index < 0 || model.Settings.VkPlaylists[index].Name == name) return;
            model.Settings.VkPlaylists[index] = new VkBookmark(url, name);
            model.MarkDirty();
            UpdatePage(true, vkStatus);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or JsonException) { }
    }

    private async Task PlayVkPlaylist()
    {
        if (BrowserOnVkMusic() is not { } core || vkExpanding) return;
        var source = core.Source;
        await ExpandVkQueue();
        if (!ReferenceEquals(core, BrowserOnVkMusic()) || source != core.Source) return;
        if (!model.VkActive) await InvokeVkButton(core, VkPlayerPage.PlayPlaylist);
        else if (!model.TransportPlaying) await ControlVk("toggle");
    }

    private async Task InvokeVkButton(CoreWebView2 core, string expression)
    {
        if (!ReferenceEquals(core, BrowserOnVkMusic())) return;
        try
        {
            await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
                JsonSerializer.Serialize(new { expression, userGesture = true, returnByValue = true }));
            vkPollAt = 0;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { }
    }

    private async Task ExpandVkQueue()
    {
        if (vkExpanding || BrowserOnVkMusic() is not { } core || core.Source.Contains("widget_playlist.php", StringComparison.Ordinal)) return;
        var source = core.Source;
        vkExpanding = true;
        UpdatePage(true, Caption("Loading the complete playlist…", "Загружаем весь плейлист…"));
        try
        {
            using var layout = JsonDocument.Parse(await core.ExecuteScriptAsync(VkPlayerPage.MeasureQueue));
            var hints = layout.RootElement;
            int total = hints.GetProperty("total").GetInt32(), count = hints.GetProperty("count").GetInt32();
            var initial = hints.GetProperty("start").GetDouble();
            if (total <= 0 || count < total)
            {
                await InvokeVkButton(core, VkPlayerPage.ExpandList);
                await Task.Delay(1150);
                if (!SourceIsCurrent()) return;
            }
            int unchanged = 0;
            for (int step = 0; step < 100 && unchanged < 5 && (total <= 0 || count < total) && SourceIsCurrent(); step++)
            {
                await core.ExecuteScriptAsync(VkPlayerPage.LoadNext);
                await Task.Delay(525);
                if (!SourceIsCurrent()) return;
                int next = JsonSerializer.Deserialize<int>(await core.ExecuteScriptAsync(
                    "document.querySelectorAll('[data-testid=MusicTrackRow]').length"));
                unchanged = next == count ? unchanged + 1 : 0;
                count = next;
            }
            if (!SourceIsCurrent()) return;
            await core.ExecuteScriptAsync($"window.scrollTo(0, {initial.ToString("R", CultureInfo.InvariantCulture)})");
            UpdatePage(true, total > 0
                ? Caption($"Loaded {count} of {total} tracks from VK.", $"Загружено {count} из {total} треков VK.")
                : Caption($"Loaded {count} tracks from VK.", $"Загружено треков VK: {count}."));
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or JsonException)
        {
            UpdatePage(true, Caption("Could not expand the list. Open the full playlist or scroll inside VK.", "Не удалось раскрыть список. Откройте полный список или прокрутите страницу VK."));
        }
        finally
        {
            vkExpanding = false;
            vkPageState?.Invoke(vkBrowser?.CoreWebView2 is not null, vkStatus);
        }

        bool SourceIsCurrent() => ReferenceEquals(core, BrowserOnVkMusic()) && source == core.Source;
    }

    private void UpdatePage(bool ready, string status)
    {
        vkStatus = status;
        vkPageState?.Invoke(ready, status);
    }
}
