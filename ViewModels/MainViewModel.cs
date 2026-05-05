using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NetworkAnalyzer.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        [ObservableProperty]
        private ObservableCollection<string> _interfaces = new();

        [ObservableProperty]
        private string? _selectedInterface;

        [ObservableProperty]
        private string _interfaceInfo = string.Empty;

        [ObservableProperty]
        private string _urlInput = string.Empty;

        [ObservableProperty]
        private string _urlInfo = string.Empty;

        [ObservableProperty]
        private string _addressType = string.Empty;

        [ObservableProperty]
        private ObservableCollection<string> _urlHistory = new();

        [ObservableProperty]
        private string _dnsInput = string.Empty;

        [ObservableProperty]
        private string _dnsResult = string.Empty;

        [ObservableProperty]
        private string _statusText = "Готово";

        public MainViewModel()
        {
            LoadInterfaces();
        }

        private void LoadInterfaces()
        {
            Interfaces.Clear();
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                Interfaces.Add(ni.Name);
            }
            StatusText = $"Загружено интерфейсов: {Interfaces.Count}";
        }

        partial void OnSelectedInterfaceChanged(string? value)
        {
            if (string.IsNullOrEmpty(value)) return;

            NetworkInterface? selectedInterface = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(ni => ni.Name == value);

            if (selectedInterface == null) return;

            var info = new System.Text.StringBuilder();
            info.AppendLine($"Имя: {selectedInterface.Name}");
            info.AppendLine($"Состояние: {selectedInterface.OperationalStatus}");
            info.AppendLine($"Тип интерфейса: {selectedInterface.NetworkInterfaceType}");
            info.AppendLine($"Скорость: {selectedInterface.Speed / 1000000} Мбит/с");
            info.AppendLine($"MAC-адрес: {selectedInterface.GetPhysicalAddress()}");

            var ipProps = selectedInterface.GetIPProperties();
            var ipv4Address = ipProps.UnicastAddresses
                .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);

            if (ipv4Address != null)
            {
                info.AppendLine($"IP-адрес: {ipv4Address.Address}");
                info.AppendLine($"Маска подсети: {ipv4Address.IPv4Mask}");
            }
            else
            {
                info.AppendLine("IP-адрес: не назначен");
                info.AppendLine("Маска подсети: не назначена");
            }

            InterfaceInfo = info.ToString();
        }

        [RelayCommand]
        private void AnalyzeUrl()
        {
            if (string.IsNullOrWhiteSpace(UrlInput)) return;

            try
            {
                string url = UrlInput.Trim();
                if (!url.StartsWith("http://") && !url.StartsWith("https://"))
                {
                    url = "https://" + url;
                }

                Uri uri = new Uri(url);
                var info = new System.Text.StringBuilder();
                info.AppendLine($"Схема (протокол): {uri.Scheme}");
                info.AppendLine($"Хост: {uri.Host}");
                info.AppendLine($"Порт: {uri.Port}");
                info.AppendLine($"Путь: {uri.AbsolutePath}");
                info.AppendLine($"Параметры запроса: {uri.Query}");
                info.AppendLine($"Фрагмент: {uri.Fragment}");

                UrlInfo = info.ToString();
                AddressType = $"Тип адреса: {GetAddressType(uri.Host)}";

                if (!UrlHistory.Contains(url))
                {
                    UrlHistory.Insert(0, url);
                    if (UrlHistory.Count > 50) UrlHistory.RemoveAt(UrlHistory.Count - 1);
                }

                StatusText = "URL проанализирован успешно";
            }
            catch (UriFormatException ex)
            {
                UrlInfo = $"Ошибка: {ex.Message}";
            }
        }

        private string GetAddressType(string host)
        {
            try
            {
                IPAddress[] addresses = Dns.GetHostAddresses(host);
                foreach (var addr in addresses)
                {
                    if (IPAddress.IsLoopback(addr)) return "Loopback (петлевой)";
                    if (addr.AddressFamily == AddressFamily.InterNetwork)
                    {
                        byte[] bytes = addr.GetAddressBytes();
                        if (bytes[0] == 10 ||
                            (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                            (bytes[0] == 192 && bytes[1] == 168))
                            return "Локальный (частный)";
                    }
                }
                return "Публичный";
            }
            catch { return "Не удалось определить"; }
        }

        [RelayCommand]
        private async Task PingUrl()
        {
            if (string.IsNullOrWhiteSpace(UrlInput)) return;

            try
            {
                string url = UrlInput.Trim();
                if (!url.StartsWith("http://") && !url.StartsWith("https://"))
                {
                    url = "https://" + url;
                }

                Uri uri = new Uri(url);
                string host = uri.Host;

                StatusText = "Выполняется ping...";
                Ping ping = new Ping();
                PingReply reply = await ping.SendPingAsync(host, 3000);

                if (reply.Status == IPStatus.Success)
                {
                    UrlInfo = $"Ping: {host} доступен\nВремя: {reply.RoundtripTime} мс\nTTL: {reply.Options?.Ttl}";
                }
                else
                {
                    UrlInfo = $"Ping: {host} недоступен: {reply.Status}";
                }
                StatusText = "Ping завершен";
            }
            catch (Exception ex)
            {
                UrlInfo = $"Ошибка ping: {ex.Message}";
                StatusText = "Ошибка ping";
            }
        }

        [RelayCommand]
        private async Task GetDns()
        {
            if (string.IsNullOrWhiteSpace(DnsInput)) return;

            try
            {
                StatusText = "Получение DNS информации...";
                var result = new System.Text.StringBuilder();

                IPAddress[] addresses = await Dns.GetHostAddressesAsync(DnsInput);
                result.AppendLine($"IP адреса для {DnsInput}:");
                foreach (var addr in addresses) result.AppendLine($"  {addr}");

                try
                {
                    IPHostEntry hostEntry = await Dns.GetHostEntryAsync(DnsInput);
                    result.AppendLine($"\nИмя хоста: {hostEntry.HostName}");
                    if (hostEntry.Aliases.Length > 0)
                    {
                        result.AppendLine("Алиасы:");
                        foreach (var alias in hostEntry.Aliases) result.AppendLine($"  {alias}");
                    }
                }
                catch { }

                DnsResult = result.ToString();
                StatusText = "DNS информация получена";
            }
            catch (Exception ex)
            {
                DnsResult = $"Ошибка: {ex.Message}";
                StatusText = "Ошибка DNS";
            }
        }
    }
}
