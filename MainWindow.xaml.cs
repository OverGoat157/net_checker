using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NetChecker;

public partial class MainWindow : Window
{
    private readonly List<string> _history = new();

    public MainWindow()
    {
        InitializeComponent();
        LoadInterfaces();
    }

    // ================================================================
    //  Сетевые интерфейсы
    // ================================================================

    private void LoadInterfaces()
    {
        InterfacesList.Items.Clear();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            InterfacesList.Items.Add(ni);
    }

    private void RefreshInterfaces_Click(object sender, RoutedEventArgs e)
    {
        LoadInterfaces();
        ClearInterfaceDetails();
    }

    private void InterfacesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (InterfacesList.SelectedItem is NetworkInterface ni)
            ShowInterfaceDetails(ni);
        else
            ClearInterfaceDetails();
    }

    private void ShowInterfaceDetails(NetworkInterface ni)
    {
        TxtIfName.Text   = ni.Name;
        TxtIfMac.Text    = FormatMac(ni.GetPhysicalAddress().ToString());
        TxtIfStatus.Text = TranslateStatus(ni.OperationalStatus);
        TxtIfType.Text   = ni.NetworkInterfaceType.ToString();
        TxtIfSpeed.Text  = ni.Speed > 0 ? FormatSpeed(ni.Speed) : "Н/Д";

        var ipProps = ni.GetIPProperties();

        var ipv4 = ipProps.UnicastAddresses
            .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);

        if (ipv4 != null)
        {
            TxtIfIp.Text     = ipv4.Address.ToString();
            TxtIfSubnet.Text = ipv4.IPv4Mask?.ToString() ?? "Н/Д";
        }
        else
        {
            var any = ipProps.UnicastAddresses.FirstOrDefault();
            TxtIfIp.Text     = any?.Address.ToString() ?? "Н/Д";
            TxtIfSubnet.Text = "Н/Д";
        }
    }

    private void ClearInterfaceDetails()
    {
        TxtIfName.Text = TxtIfIp.Text = TxtIfSubnet.Text =
        TxtIfMac.Text  = TxtIfStatus.Text = TxtIfSpeed.Text =
        TxtIfType.Text = string.Empty;
    }

    private static string FormatMac(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length < 2) return "Н/Д";
        return string.Join(":", Enumerable.Range(0, raw.Length / 2)
            .Select(i => raw.Substring(i * 2, 2)));
    }

    private static string FormatSpeed(long bps)
    {
        if (bps >= 1_000_000_000) return $"{bps / 1_000_000_000.0:F1} Гбит/с";
        if (bps >= 1_000_000)     return $"{bps / 1_000_000.0:F0} Мбит/с";
        if (bps >= 1_000)         return $"{bps / 1_000.0:F0} Кбит/с";
        return $"{bps} бит/с";
    }

    private static string TranslateStatus(OperationalStatus s) => s switch
    {
        OperationalStatus.Up             => "Подключено",
        OperationalStatus.Down           => "Отключено",
        OperationalStatus.Testing        => "Тестирование",
        OperationalStatus.Unknown        => "Неизвестно",
        OperationalStatus.Dormant        => "Неактивно",
        OperationalStatus.NotPresent     => "Отсутствует",
        OperationalStatus.LowerLayerDown => "Нижний уровень отключён",
        _                                => s.ToString()
    };

    // ================================================================
    //  Анализатор URL / URI
    // ================================================================

    private void UrlInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) AnalyzeUrl();
    }

    private void AnalyzeUrl_Click(object sender, RoutedEventArgs e) => AnalyzeUrl();

    private void AnalyzeUrl()
    {
        string input = UrlInput.Text.Trim();
        if (string.IsNullOrEmpty(input)) return;

        ClearUrlResults();

        if (!Uri.TryCreate(input, UriKind.Absolute, out Uri? uri))
        {
            ShowError("Некорректный URL. Убедитесь, что указан протокол, например: https://example.com");
            return;
        }

        TxtScheme.Text   = uri.Scheme;
        TxtHost.Text     = uri.Host;
        TxtPort.Text     = uri.IsDefaultPort
            ? $"{uri.Port} (стандартный для {uri.Scheme})"
            : uri.Port.ToString();
        TxtPath.Text     = uri.AbsolutePath;
        TxtQuery.Text    = string.IsNullOrEmpty(uri.Query)    ? "—" : uri.Query;
        TxtFragment.Text = string.IsNullOrEmpty(uri.Fragment) ? "—" : uri.Fragment;

        TxtAddressType.Text = GetAddressType(uri.Host);

        AddToHistory(input);
    }

    private async void PingHost_Click(object sender, RoutedEventArgs e)
    {
        string input = UrlInput.Text.Trim();
        if (!Uri.TryCreate(input, UriKind.Absolute, out Uri? uri))
        {
            TxtPing.Text = "Введите корректный URL перед выполнением ping.";
            return;
        }

        var btn = (Button)sender;
        btn.IsEnabled = false;
        TxtPing.Text  = "Выполняется...";

        try
        {
            using var ping  = new Ping();
            var reply = await Task.Run(() => ping.Send(uri.Host, 3000));

            TxtPing.Text = reply.Status == IPStatus.Success
                ? $"Доступен  |  Задержка: {reply.RoundtripTime} мс  |  TTL: {reply.Options?.Ttl}"
                : $"Недоступен  ({reply.Status})";
        }
        catch (Exception ex)
        {
            TxtPing.Text = $"Ошибка: {ex.Message}";
        }
        finally
        {
            btn.IsEnabled = true;
        }
    }

    private async void DnsLookup_Click(object sender, RoutedEventArgs e)
    {
        string input = UrlInput.Text.Trim();
        if (!Uri.TryCreate(input, UriKind.Absolute, out Uri? uri))
        {
            TxtDns.Text = "Введите корректный URL перед DNS-запросом.";
            return;
        }

        var btn = (Button)sender;
        btn.IsEnabled = false;
        TxtDns.Text   = "Выполняется...";

        try
        {
            var entry = await Dns.GetHostEntryAsync(uri.Host);
            var sb    = new StringBuilder();

            sb.Append("Хост: ").AppendLine(entry.HostName);
            sb.Append("IP-адреса: ")
              .AppendLine(string.Join(", ", entry.AddressList.Select(a => a.ToString())));

            if (entry.Aliases.Length > 0)
                sb.Append("Псевдонимы: ")
                  .AppendLine(string.Join(", ", entry.Aliases));

            TxtDns.Text = sb.ToString().TrimEnd();
        }
        catch (Exception ex)
        {
            TxtDns.Text = $"Ошибка: {ex.Message}";
        }
        finally
        {
            btn.IsEnabled = true;
        }
    }

    private static string GetAddressType(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return "Loopback (локальный)";

        if (!IPAddress.TryParse(host, out IPAddress? ip))
            return "Публичный (доменное имя)";

        if (IPAddress.IsLoopback(ip))
            return "Loopback (127.x.x.x / ::1)";

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] b = ip.GetAddressBytes();
            if (b[0] == 10)
                return "Частный (класс A — 10.x.x.x)";
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                return "Частный (класс B — 172.16–31.x.x)";
            if (b[0] == 192 && b[1] == 168)
                return "Частный (класс C — 192.168.x.x)";
            if (b[0] == 169 && b[1] == 254)
                return "Link-local (169.254.x.x)";
            return "Публичный";
        }

        return ip.AddressFamily == AddressFamily.InterNetworkV6
            ? "IPv6"
            : "Неизвестный тип";
    }

    private void ClearUrlResults()
    {
        TxtScheme.Text = TxtHost.Text = TxtPort.Text =
        TxtPath.Text   = TxtQuery.Text = TxtFragment.Text =
        TxtAddressType.Text = TxtDns.Text = TxtPing.Text =
        TxtError.Text = string.Empty;
        LblError.Visibility = Visibility.Collapsed;
    }

    private void ShowError(string msg)
    {
        TxtError.Text       = msg;
        LblError.Visibility = Visibility.Visible;
    }

    // ================================================================
    //  История URL
    // ================================================================

    private void AddToHistory(string url)
    {
        if (_history.Contains(url)) return;
        _history.Insert(0, url);
        HistoryList.Items.Insert(0, url);
    }

    private void HistoryList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (HistoryList.SelectedItem is string url)
        {
            UrlInput.Text = url;
            AnalyzeUrl();
        }
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        _history.Clear();
        HistoryList.Items.Clear();
    }
}
