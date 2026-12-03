using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using XIVLauncher.Core;
using XIVLauncher.Core.Constants;

namespace XIVLauncher.Windows.Main;

public partial class PinkHomePanel
{
    private const string MaintainerURL = "https://github.com/JohnnyP55688";
    private const string SponsorFeedURL = "https://raw.githubusercontent.com/JohnnyP55688/-/main/src/XIVLauncher/PinkSponsors.json";
    private static readonly HttpClient sponsorClient = new() { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 16_384 };
    private static readonly HttpClient artworkClient = new() { Timeout = TimeSpan.FromSeconds(7), MaxResponseContentBufferSize = 4 * 1024 * 1024 };
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(222, 193, 213));
    private Sponsor[] sponsors = [];
    private int sponsorIndex;
    private int artworkRequest;
    private AppPaths? paths;
    private Func<DirectoryInfo?>? getGamePath;

    public PinkHomePanel()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadSponsors();
    }

    internal void Initialize(AppPaths appPaths, Func<DirectoryInfo?> gamePath)
    {
        paths = appPaths;
        getGamePath = gamePath;
    }

    private async void LoadSponsors()
    {
        var defaults = Path.Combine(AppContext.BaseDirectory, "PinkSponsors.json");
        var custom = paths == null ? defaults : Path.Combine(paths.RoamingPath, "PinkSponsors.json");
        var local = ReadSponsors(custom);
        ApplySponsors(local ?? ReadSponsors(defaults));
        if (local?.Any(IsDisplayable) == true) return;

        try
        {
            var remote = JsonSerializer.Deserialize<Sponsor[]>(await sponsorClient.GetStringAsync(SponsorFeedURL));
            if (remote?.Any(IsDisplayable) == true) ApplySponsors(remote);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // Offline startup keeps the bundled advertisements.
        }
    }

    private static bool IsDisplayable(Sponsor? sponsor) =>
        sponsor != null && !string.IsNullOrWhiteSpace(sponsor.Title) && !string.IsNullOrWhiteSpace(sponsor.Label);

    private void ApplySponsors(Sponsor[]? entries)
    {
        sponsors = entries?.Where(IsDisplayable).Take(3).ToArray() ?? [];
        if (sponsors.Length == 0)
            sponsors = [new("合作广告位", "广告位招募中", null, null, "查看合作方式")];
        sponsorIndex = 0;
        Navigation.Visibility = sponsors.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        ShowSponsor();
    }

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

    private async void ShowSponsor()
    {
        var entry = sponsors[sponsorIndex];
        var request = ++artworkRequest;
        SponsorTitle.Text = entry.Title;
        SponsorLabel.Text = entry.Label;
        SponsorDetail.Text = entry.Description ?? (GetHTTPSURI(entry.URL) == null ? "查看合作方式" : string.Empty);
        SponsorImage.Source = null;
        SponsorImage.Visibility = Visibility.Collapsed;
        Placeholder.Visibility = Visibility.Visible;

        if (GetHTTPSURI(entry.ImageURL) is not { } uri) return;
        try
        {
            using var response = await artworkClient.GetAsync(uri);
            response.EnsureSuccessStatusCode();
            var data = await response.Content.ReadAsByteArrayAsync();
            if (request != artworkRequest) return;
            using var stream = new MemoryStream(data, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 1600;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            SponsorImage.Source = image;
            SponsorImage.Visibility = Visibility.Visible;
            Placeholder.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or FormatException
                                   or NotSupportedException or InvalidOperationException or IOException)
        {
            // A missing or unsupported creative leaves the sponsor text visible.
        }
    }

    private void PreviousSponsor_OnClick(object sender, RoutedEventArgs e) => ChangeSponsor(-1);

    private void NextSponsor_OnClick(object sender, RoutedEventArgs e) => ChangeSponsor(1);

    private void ChangeSponsor(int step)
    {
        if (sponsors.Length == 0) return;
        sponsorIndex = (sponsorIndex + step + sponsors.Length) % sponsors.Length;
        ShowSponsor();
    }

    private void Sponsor_OnClick(object sender, RoutedEventArgs e)
    {
        if (sponsors.Length == 0 || !TryOpen(sponsors[sponsorIndex].URL)) ShowServices();
    }

    internal void ShowComponents()
    {
        if (paths == null) return;
        var panel = new StackPanel { Margin = new Thickness(22) };
        var version = new TextBlock { Foreground = Muted, Margin = new Thickness(0, 0, 0, 12) };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 25 };
        var result = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap };
        var install = new Button { Content = "安装首日组件", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 8) };
        void Refresh()
        {
            var snapshot = PinkPluginSetup.ReadStatus(paths, getGamePath?.Invoke());
            version.Text = snapshot.GameVersion.Length > 0
                ? $"本机客户端 · {snapshot.GameVersion}"
                : "请先选择游戏安装目录";
            status.Text = string.Join(Environment.NewLine, snapshot.Features.Select(feature => $"{feature.Name}　{feature.Status}"));
        }
        install.Click += async (_, _) =>
        {
            install.IsEnabled = false;
            result.Text = "正在准备首日组件…";
            try
            {
                result.Text = await Task.Run(() => PinkPluginSetup.Install(paths));
                Refresh();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
            {
                result.Text = ex.Message;
            }
            finally
            {
                install.IsEnabled = true;
            }
        };
        panel.Children.Add(version);
        panel.Children.Add(status);
        panel.Children.Add(install);
        panel.Children.Add(result);
        var dialog = CreateDialog("XIVLauncherCN (Pink） · 插件组件", panel);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => Refresh();
        dialog.Closed += (_, _) => timer.Stop();
        Refresh();
        timer.Start();
        dialog.ShowDialog();
    }

    internal void ShowServices()
    {
        var panel = new StackPanel { Margin = new Thickness(22) };
        void AddService(string title, string detail)
        {
            panel.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold });
            panel.Children.Add(new TextBlock
            {
                Text = detail, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 12), Foreground = Muted,
            });
        }
        AddService("自愿赞助", "支持维护、测试和兼容更新。赞助渠道待开通。");
        AddService("按次技术服务", "配置迁移、更新故障排查和插件冲突诊断，按问题单独报价。");
        AddService("配置服务 · 筹备中", "跨设备配置备份与团队模板管理，服务开通后再接受订阅。");
        AddService("赞助广告合作", "登录页左侧提供三个可切换的大幅广告位。联系维护者确认展示内容、档期和报价。");
        var actions = new WrapPanel();
        var contact = new Button { Content = "维护者主页", Margin = new Thickness(0, 0, 8, 0) };
        contact.Click += (_, _) => TryOpen(MaintainerURL);
        var updates = new Button { Content = "GitHub 发布页" };
        updates.Click += (_, _) => TryOpen(Links.REPO_URL + "/releases");
        actions.Children.Add(contact);
        actions.Children.Add(updates);
        panel.Children.Add(actions);
        CreateDialog("XIVLauncherCN (Pink） · 服务与赞助", panel).ShowDialog();
    }

    private Window CreateDialog(string title, StackPanel panel) => new()
    {
        Title = title,
        Owner = Window.GetWindow(this),
        SizeToContent = SizeToContent.Height,
        Width = 525,
        ResizeMode = ResizeMode.NoResize,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Background = new SolidColorBrush(Color.FromRgb(37, 25, 39)),
        Foreground = Brushes.White,
        Content = panel,
    };

    private static Uri? GetHTTPSURI(string? destination) =>
        Uri.TryCreate(destination, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length != 0 && uri.UserInfo.Length == 0 ? uri : null;

    private static bool TryOpen(string? destination)
    {
        if (GetHTTPSURI(destination) is not { } uri) return false;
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

    private sealed record Sponsor(string Label, string Title, string? URL, string? ImageURL, string? Description);
}
