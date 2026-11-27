using System.Net;
using System.Net.Sockets;

namespace ChatApp.Server
{
    /// <summary>Sunucu penceresi: başlat/durdur, bağlı istemci listesi ve olay günlüğü.</summary>
    public class ServerForm : Form
    {
        private readonly ChatServer _server = new();

        private readonly NumericUpDown _numPort = new() { Minimum = 1024, Maximum = 65535, Value = 5000, Width = 80 };
        private readonly Button _btnStart = new() { Text = "Sunucuyu Başlat", Width = 130, Height = 28 };
        private readonly Button _btnStop = new() { Text = "Durdur", Width = 90, Height = 28, Enabled = false };
        private readonly Label _lblStatus = new() { AutoSize = true, Margin = new Padding(12, 7, 0, 0) };
        private readonly Label _lblClients = new() { Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.BottomLeft, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
        private readonly ListView _lvClients = new()
        {
            Dock = DockStyle.Top,
            Height = 170,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true
        };
        private readonly ListBox _lstLog = new() { Dock = DockStyle.Fill, Font = new Font("Consolas", 9.5f), HorizontalScrollbar = true };

        public ServerForm()
        {
            Text = "Chat Sunucusu - YMH219";
            Size = new Size(640, 520);
            MinimumSize = new Size(520, 400);
            StartPosition = FormStartPosition.CenterScreen;

            BuildUi();

            _btnStart.Click += BtnStart_Click;
            _btnStop.Click += (s, e) => _server.Stop();
            FormClosing += (s, e) => _server.Stop();

            // Sunucu olayları arka plan iş parçacığından gelir → arayüz iş parçacığına aktar
            _server.Log += text => RunOnUi(() => AddLog(text));
            _server.ClientsChanged += () => RunOnUi(RefreshClientList);

            UpdateStatus();
            RefreshClientList();
        }

        private void BuildUi()
        {
            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6) };
            toolbar.Controls.Add(new Label { Text = "Port:", AutoSize = true, Margin = new Padding(0, 7, 0, 0) });
            toolbar.Controls.AddRange(new Control[] { _numPort, _btnStart, _btnStop, _lblStatus });

            _lvClients.Columns.Add("Kullanıcı", 140);
            _lvClients.Columns.Add("Adres (IP:Port)", 170);
            _lvClients.Columns.Add("Bağlanma zamanı", 130);

            var logHeader = new Label
            {
                Text = "Olay günlüğü",
                Dock = DockStyle.Top,
                Height = 24,
                TextAlign = ContentAlignment.BottomLeft,
                Font = new Font("Segoe UI", 9, FontStyle.Bold)
            };

            // Dock sırası: Fill önce eklenir; Top olanlar sondan başa doğru yukarıdan dizilir.
            Controls.Add(_lstLog);
            Controls.Add(logHeader);
            Controls.Add(_lvClients);
            Controls.Add(_lblClients);
            Controls.Add(toolbar);
        }

        private void BtnStart_Click(object? sender, EventArgs e)
        {
            try
            {
                _server.Start((int)_numPort.Value);
                AddLog($"Yerel IP adres(ler)i: {string.Join(", ", GetLocalIPv4Addresses())}");
            }
            catch (SocketException ex)
            {
                MessageBox.Show($"Sunucu başlatılamadı. Port {_numPort.Value} başka bir uygulama tarafından kullanılıyor olabilir.\n\n{ex.Message}",
                    "Sunucu hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            UpdateStatus();
        }

        private void RefreshClientList()
        {
            List<ClientSession> clients = _server.GetClients();

            _lvClients.BeginUpdate();
            _lvClients.Items.Clear();
            foreach (ClientSession client in clients)
            {
                var item = new ListViewItem(client.UserName);
                item.SubItems.Add(client.EndPoint);
                item.SubItems.Add(client.ConnectedAt.ToString("HH:mm:ss"));
                _lvClients.Items.Add(item);
            }
            _lvClients.EndUpdate();

            _lblClients.Text = $"Bağlı istemciler: {clients.Count}";
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            bool running = _server.IsRunning;
            _lblStatus.Text = running ? $"● Çalışıyor (port {_server.Port})" : "● Durduruldu";
            _lblStatus.ForeColor = running ? Color.Green : Color.Gray;
            _btnStart.Enabled = !running;
            _btnStop.Enabled = running;
            _numPort.Enabled = !running;
        }

        private void AddLog(string text)
        {
            _lstLog.Items.Add($"[{DateTime.Now:HH:mm:ss}] {text}");
            _lstLog.TopIndex = _lstLog.Items.Count - 1;
        }

        /// <summary>Başka iş parçacığından geliniyorsa işi arayüz iş parçacığına gönderir.</summary>
        private void RunOnUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(action); } catch (InvalidOperationException) { }
            }
            else
            {
                action();
            }
        }

        /// <summary>Aynı ağdaki başka bilgisayardan bağlanmak için kullanılacak IPv4 adresleri.</summary>
        private static IEnumerable<string> GetLocalIPv4Addresses()
        {
            try
            {
                return Dns.GetHostAddresses(Dns.GetHostName())
                          .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
                          .Select(a => a.ToString())
                          .DefaultIfEmpty("127.0.0.1");
            }
            catch (SocketException)
            {
                return new[] { "127.0.0.1" };
            }
        }
    }
}
