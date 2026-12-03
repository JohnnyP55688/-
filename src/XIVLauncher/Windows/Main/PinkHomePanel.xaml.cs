using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using XIVLauncher.Core;
using XIVLauncher.Core.Constants;

namespace XIVLauncher.Windows.Main;

public partial class PinkHomePanel
{
    private const string MaintainerURL = "https://github.com/JohnnyP55688";
    private const string SponsorFeedURL = "https://raw.githubusercontent.com/JohnnyP55688/-/main/src/XIVLauncher/PinkSponsors.json";
    private static readonly HttpClient sponsorClient = new() { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 16_384 };
    private readonly DispatcherTimer refreshTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private AppPaths? paths;
    private Func<DirectoryInfo?>? getGamePath;

    public PinkHomePanel()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            LoadSponsors();
            Refresh();
            refreshTimer.Start();
        };
        Unloaded += (_, _) => refreshTimer.Stop();
        refreshTimer.Tick += (_, _) => Refresh();
    }

    internal void Initialize(AppPaths appPaths, Func<DirectoryInfo?> gamePath)
    {
        paths = appPaths;
        getGamePath = gamePath;
    }

    private void Refresh()
    {
        if (paths == null) return;
        var snapshot = PinkPluginSetup.ReadStatus(paths, getGamePath?.Invoke());
        GameVersionText.Text = snapshot.GameVersion is { Length: > 0 } version
            ? $"本机客户端 · {version}"
            : "请先选择游戏安装目录";
        FeatureRows.ItemsSource = snapshot.Features;
    }

    private async void LoadSponsors()
    {
        var defaults = Path.Combine(AppContext.BaseDirectory, "PinkSponsors.json");
        var custom = paths == null ? defaults : Path.Combine(paths.RoamingPath, "PinkSponsors.json");
        var sponsors = ReadSponsors(File.Exists(custom) ? custom : defaults) ?? ReadSponsors(defaults);
        ShowSponsors(sponsors);
        if (custom != defaults && File.Exists(custom)) return;
        try
        {
            var remote = JsonSerializer.Deserialize<Sponsor[]>(await sponsorClient.GetStringAsync(SponsorFeedURL));
            if (remote is { Length: > 0 }) ShowSponsors(remote);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // Keep the bundled slots available during the first run and offline.
        }
    }

    private void ShowSponsors(Sponsor[]? sponsors) =>
        SponsorRows.ItemsSource = sponsors?.Where(item =>
                !string.IsNullOrWhiteSpace(item.Label) && !string.IsNullOrWhiteSpace(item.Title))
            .Take(3).ToArray();

    private static Sponsor[]? ReadSponsors(string file)
    {
        try
        {
            return new FileInfo(file).Length <= 16_384
                ? JsonSerializer.Deserialize<Sponsor[]>(File.ReadAllText(file))
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private async void InstallPlugin_OnClick(object sender, RoutedEventArgs e)
    {
        if (paths == null || sender is not Button button) return;
        button.IsEnabled = false;
        try
        {
            InstallStatus.Text = "正在准备首日组件…";
            InstallStatus.Text = await Task.Run(() => PinkPluginSetup.Install(paths));
            Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
        {
            InstallStatus.Text = ex.Message;
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private void Services_OnClick(object sender, RoutedEventArgs e) => ShowServices();

    private void Sponsor_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Sponsor sponsor } && TryOpen(sponsor.URL)) return;
        ShowServices();
    }

    private void ShowServices()
    {
        var panel = new StackPanel { Margin = new Thickness(22) };
        var dialog = new Window
        {
            Title = "粉卫月 · 服务与赞助",
            Owner = Window.GetWindow(this),
            SizeToContent = SizeToContent.Height,
            Width = 525,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.FromRgb(37, 25, 39)),
            Foreground = Brushes.White,
            Content = panel,
        };
        void AddService(string title, string detail)
        {
            panel.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold });
            panel.Children.Add(new TextBlock
            {
                Text = detail, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 12),
                Foreground = new SolidColorBrush(Color.FromRgb(222, 193, 213)),
            });
        }
        AddService("自愿赞助", "支持维护、测试和兼容更新。赞助渠道待开通。");
        AddService("按次技术服务", "配置迁移、更新故障排查和插件冲突诊断，按问题单独报价。");
        AddService("配置服务 · 筹备中", "跨设备配置备份与团队模板管理，服务开通后再接受订阅。");
        AddService("赞助广告合作", "登录页预留三个展示位，可按期刊登工作室或社区的合规服务。联系维护者确认内容、档期和报价。");
        var actions = new WrapPanel();
        var contact = new Button { Content = "维护者主页", Margin = new Thickness(0, 0, 8, 0) };
        contact.Click += (_, _) => TryOpen(MaintainerURL);
        var updates = new Button { Content = "GitHub 发布页" };
        updates.Click += (_, _) => TryOpen(Links.REPO_URL + "/releases");
        actions.Children.Add(contact);
        actions.Children.Add(updates);
        panel.Children.Add(actions);
        dialog.ShowDialog();
    }

    private static bool TryOpen(string? destination)
    {
        if (!Uri.TryCreate(destination, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || uri.Host.Length == 0 || uri.UserInfo.Length != 0) return false;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private sealed record Sponsor(string Label, string Title, string? URL);
}
