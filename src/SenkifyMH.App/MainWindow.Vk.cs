using System;
using System.IO;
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
        VkPlaylist? selected = null;
        var full = Visual.Button(Caption("Full list", "Полный список"));
        var widget = Visual.Button(Caption("Widget", "Виджет"));
        WebView2CompositionControl? browser = null;
        var browserHost = new ContentControl();
        var open = Visual.Button(Caption("Open playlist", "Открыть плейлист"));
        open.Click += (_, _) => LoadPlaylist();
        full.Click += (_, _) => Navigate(selected?.FullUrl);
        widget.Click += (_, _) => Navigate(selected?.WidgetUrl);
        actions.Children.Add(open);
        actions.Children.Add(full);
        actions.Children.Add(widget);
        Put(inputRow, actions, Dock.Right);
        inputRow.Children.Add(address);
        header.Children.Add(inputRow);
        header.Children.Add(message);
        Put(panel, header, Dock.Top);
        panel.Children.Add(browserHost);
        full.IsEnabled = widget.IsEnabled = false;
        panel.Loaded += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(address.Text))
                message.Text = Caption("Paste a VK playlist link to listen online.", "Вставьте ссылку на плейлист VK для прослушивания онлайн.");
            else
                LoadPlaylist();
        };
        panel.Unloaded += (_, _) =>
        {
            var current = browser;
            browser = null;
            browserHost.Content = null;
            current?.Dispose();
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
            if (model.Settings.VkPlaylistUrl != canonical)
            {
                model.Settings.VkPlaylistUrl = canonical;
                model.SettingsChanged();
            }
            Navigate(selected.FullUrl);
        }

        async void Navigate(Uri? destination)
        {
            if (destination is null) return;
            if (browser?.CoreWebView2 is { } existing)
            {
                existing.Navigate(destination.AbsoluteUri);
                return;
            }
            if (browser is not null) return;

            var view = new WebView2CompositionControl();
            browser = view;
            browserHost.Content = view;
            open.IsEnabled = false;
            message.Text = Caption("Opening VK Music…", "Открываем VK Музыку…");
            try
            {
                var environment = await CoreWebView2Environment.CreateAsync(
                    userDataFolder: Path.Combine(model.DataFolder, "VkWebView"));
                if (browser != view) return;
                await view.EnsureCoreWebView2Async(environment);
                if (browser != view) return;
                var core = view.CoreWebView2;
                core.Settings.IsWebMessageEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.AreDefaultScriptDialogsEnabled = false;
                core.DownloadStarting += (_, e) => { e.Cancel = true; e.Handled = true; };
                core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
                core.NavigationStarting += (_, e) => e.Cancel = !VkPlaylist.IsOfficialNavigation(e.Uri);
                core.NewWindowRequested += (_, e) =>
                {
                    e.Handled = true;
                    if (VkPlaylist.IsOfficialNavigation(e.Uri)) core.Navigate(e.Uri);
                };
                core.NavigationCompleted += (_, e) =>
                {
                    message.Text = e.IsSuccess
                        ? ""
                        : Caption("VK did not load. Check your connection and try again.", "VK не загрузился. Проверьте подключение и повторите попытку.");
                };
                full.IsEnabled = widget.IsEnabled = true;
                core.Navigate(destination.AbsoluteUri);
            }
            catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or InvalidOperationException or IOException)
            {
                if (browser != view) return;
                browser = null;
                browserHost.Content = null;
                view.Dispose();
                message.Text = ex is WebView2RuntimeNotFoundException
                    ? Caption("Install Microsoft Edge WebView2 Runtime to open VK Music.", "Для VK Музыки установите Microsoft Edge WebView2 Runtime.")
                    : Caption("Could not start the VK player. Try opening the playlist again.", "Не удалось запустить плеер VK. Попробуйте открыть плейлист ещё раз.");
            }
            finally
            {
                if (panel.IsLoaded) open.IsEnabled = true;
            }
        }
    }
}
