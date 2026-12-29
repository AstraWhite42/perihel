using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

namespace Perihel;

public sealed partial class Panel
{
    private void SelectClick(object sender, RoutedEventArgs e)
    {
        var service = ReferenceEquals(sender, CodexTab) ? Service.Codex : Service.Antigravity;
        if (First)
        {
            settings = settings with { MenuSource = service, CodexEnabled = service == Service.Codex, AgyEnabled = service == Service.Antigravity };
            SyncServices();
        }
        SelectService(service);
    }
    private void SyncServices()
    {
        foreach (var service in Enum.GetValues<Service>())
        {
            if (!settings.Enabled(service))
            {
                if (states.Remove(service, out var old)) old.Cancel();
            }
            else if (!states.ContainsKey(service)) states.Add(service, new(service, version, Changed));
        }
        SyncFeed();
    }
    private void SelectService(Service service)
    {
        if (service != selected)
        {
            selected = service;
            manualSetup = showingHistory = false;
            actionError = null;
            Cards.Children.Clear();
            HistoryPicker.Items.Clear();
            Scroller.ChangeView(null, 0, null, true);
        }
        UpdateCards();
        RenderState();
        Refresh(service, 15);
    }
    private void ToggleService(Service service)
    {
        var enable = !settings.Enabled(service);
        if (First || (!enable && !Both)) return;
        var next = service == Service.Codex ? settings with { CodexEnabled = enable } : settings with { AgyEnabled = enable };
        if (!Save(next.Normalize())) return;
        SyncServices();
        SelectService(enable ? service : settings.MenuSource);
    }
    private void Pin(Service service, string? key)
    {
        if (!states.TryGetValue(service, out var state)) return;
        var pin = settings.AntigravityGroup;
        if (service == Service.Antigravity && key != null)
        {
            if (state.Groups.FirstOrDefault(g => g.Key == key).Value is not { } group) return;
            pin = group.GroupId ?? key;
        }
        if (Save(settings with { MenuSource = service, AntigravityGroup = pin }))
        {
            UpdateCards();
            RenderState();
        }
    }
    private void MenuOpening(object sender, object e)
    {
        ServicesMenu.IsEnabled = !First;
        ServicesMenu.Items.Clear();
        SourceMenu.Items.Clear();
        foreach (var service in Enum.GetValues<Service>())
        {
            var enabled = settings.Enabled(service);
            var toggle = new ToggleMenuFlyoutItem { Text = service.ToString(), IsChecked = enabled, IsEnabled = !enabled || Both };
            toggle.Click += (_, _) => ToggleService(service);
            ServicesMenu.Items.Add(toggle);
            if (!enabled) continue;
            var state = states[service];
            void Source(string label, string? key)
            {
                var source = new RadioMenuFlyoutItem { GroupName = "Source", Text = label,
                    IsChecked = settings.MenuSource == service && (key == null || key == state.ActiveKey(settings.AntigravityGroup)) };
                source.Click += (_, _) => Pin(service, key);
                SourceMenu.Items.Add(source);
            }
            if (service == Service.Antigravity && state.Groups.Any())
                foreach (var (key, group) in state.Groups) Source("Antigravity · " + (group.LimitName ?? key), key);
            else Source(service.ToString(), null);
        }
        SourceMenu.IsEnabled = SourceMenu.Items.Count > 1;
        RetryMenu.Text = $"刷新 {selected}";
        RetryMenu.IsEnabled = !ActiveState.Loading;
        SetupMenu.Text = $"{selected} 连接与登录";
        PickMenu.Text = selected == Service.Codex ? "选择 Codex CLI…" : "选择 agy.exe…";
    }
    private void SetupClick(object sender, RoutedEventArgs e)
    {
        manualSetup = true;
        showingHistory = false;
        RenderState();
        Refresh(selected);
    }
    private void StartClick(object sender, RoutedEventArgs e)
    {
        if (First && (ActiveState.Data == null || ActiveState.Error != null || !Save(settings with { HasCompletedSetup = true }))) return;
        manualSetup = false;
        RenderState();
    }
    private async void PickClick(object sender, RoutedEventArgs e)
    {
        if (picking) return;
        picking = true;
        var service = selected;
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".exe");
            if (service == Service.Codex) picker.FileTypeFilter.Add(".cmd");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            if (await picker.PickSingleFileAsync() is not { } file || closing || !states.ContainsKey(service)) return;
            if (!Save(service == Service.Codex ? settings with { CliPath = file.Path } : settings with { AgyPath = file.Path })) return;
            if (service == Service.Codex) temporaryCli = null; else temporaryAgy = null;
            ResetService(service);
            picking = false;
            Refresh(service);
        }
        catch (Exception) { actionError = "无法选择 CLI，请重试。"; RenderState(); }
        finally { picking = false; }
    }
    private void ResetService(Service service)
    {
        states[service].Cancel();
        states[service] = new(service, version, Changed);
        if (selected != service) return;
        showingHistory = false;
        HistoryPicker.Items.Clear();
        Cards.Children.Clear();
        RenderState();
    }
    private void CopyClick(object sender, RoutedEventArgs e)
    {
        try { var data = new DataPackage(); data.SetText(LoginCommand.Text); Clipboard.SetContent(data); }
        catch (Exception) { actionError = "无法复制，请手动复制登录命令。"; RenderState(); }
    }
    private void ReconnectClick(object sender, RoutedEventArgs e)
    {
        if (ActiveState.SignedOut && ActiveState.Path != null) LoginClick(sender, e);
        else SetupClick(sender, e);
    }
    private void LoginClick(object sender, RoutedEventArgs e)
    {
        if (ActiveState.Path is not { } path) return;
        try
        {
            if (selected == Service.Codex) Cli.Login(path); else Antigravity.Login(path);
            actionError = "请在终端完成登录，然后返回这里重新检测额度。";
            ResetService(selected);
        }
        catch (Exception) { actionError = "无法打开终端，请手动运行登录命令。"; RenderState(); }
    }
    private void RefreshClick(object sender, RoutedEventArgs e)
    {
        actionError = null;
        Refresh(selected);
    }
}
