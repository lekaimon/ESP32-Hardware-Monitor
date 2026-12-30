using System.IO.Ports;
using System.Text;
using LibreHardwareMonitor.Hardware;

namespace LibreHardwareMonitor.ESP32;

internal sealed class MonitorForm : Form
{
    private readonly ComboBox _ports = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly Button _refresh = new() { Text = "Actualizar", AutoSize = true };
    private readonly Button _connect = new() { Text = "Conectar", AutoSize = true };
    private readonly Button _details = new() { Text = "Sensores", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, Text = "Iniciando sensores…" };
    private readonly TextBox _packet = new() { ReadOnly = true, Width = 540 };
    private readonly CancellationTokenSource _stop = new();
    private volatile string? _requestedPort;
    private string _sensorDetails = "";
    private Task? _worker;
    private bool _canClose;
    private bool _started;
    private readonly Icon _appIcon = LoadAppIcon();
    private readonly NotifyIcon _trayIcon = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private volatile bool _autoConnect = true;

    public MonitorForm()
    {
        Text = "LibreHardwareMonitor · ESP32";
        Width = 620;
        Height = 225;
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Minimized;
        ShowInTaskbar = false;
        _trayMenu.Items.Add("Abrir monitor", null, (_, _) => RestoreFromTray());
        _trayMenu.Items.Add("Salir", null, (_, _) => Close());
        Icon = _appIcon;
        _trayIcon.Icon = _appIcon;
        _trayIcon.Text = "Hardware Monitor ESP32";
        _trayIcon.ContextMenuStrip = _trayMenu;
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
        _trayIcon.Visible = true;
        Resize += (_, _) =>
        {
            if (_started && WindowState == FormWindowState.Minimized)
                HideInTray();
        };
        FormClosed += (_, _) =>
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayMenu.Dispose();
            _appIcon.Dispose();
        };
        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(12),
            FlowDirection = FlowDirection.LeftToRight, WrapContents = true
        };
        layout.Controls.Add(new Label { Text = "Puerto COM", AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        layout.Controls.AddRange([_ports, _refresh, _connect, _details]);
        layout.SetFlowBreak(_details, true);
        layout.Controls.Add(_status);
        layout.SetFlowBreak(_status, true);
        layout.Controls.Add(_packet);
        Controls.Add(layout);
        _refresh.Click += (_, _) => RefreshPorts();
        _connect.Click += (_, _) =>
        {
            _autoConnect = false;
            if (_requestedPort != null)
                _requestedPort = null;
            else if (_ports.SelectedItem is string port)
                _requestedPort = port;
            UpdateControls();
        };
        _details.Click += (_, _) =>
        {
            using var window = new Form { Text = "Sensores actuales", Width = 850, Height = 520, StartPosition = FormStartPosition.CenterParent };
            window.Controls.Add(new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
                WordWrap = false, Dock = DockStyle.Fill, Text = _sensorDetails
            });
            window.ShowDialog(this);
        };
        Shown += (_, _) =>
        {
            _started = true;
            BeginInvoke(HideInTray);
            RefreshPorts();
            _worker = Task.Run(() => MonitorAsync(_stop.Token));
        };
        FormClosing += async (_, e) =>
        {
            if (_canClose)
                return;
            e.Cancel = true;
            _stop.Cancel();
            if (_worker != null)
                await _worker;
            _canClose = true;
            Close();
        };
    }

    private static Icon LoadAppIcon()
    {
        using var stream = typeof(MonitorForm).Assembly.GetManifestResourceStream("HardwareMonitorESP32.monitor.ico")
            ?? throw new InvalidOperationException("No se encontró el icono integrado.");
        using var icon = new Icon(stream);
        return (Icon)icon.Clone();
    }
    private void HideInTray()
    {
        Hide();
        ShowInTaskbar = false;
    }

    private void RestoreFromTray()
    {
        ShowInTaskbar = true;
        WindowState = FormWindowState.Normal;
        Show();
        Activate();
    }
    private void RefreshPorts()
    {
        string? selected = _ports.SelectedItem as string;
        try
        {
            string[] ports = SerialPort.GetPortNames().OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
            _ports.Items.Clear();
            _ports.Items.AddRange(ports);
            if (selected != null && ports.Contains(selected))
                _ports.SelectedItem = selected;
            else if (ports.Length > 0)
                _ports.SelectedItem = ports.Contains("COM4") ? "COM4" : ports[0];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status.Text = "No se pudieron enumerar los puertos: " + ex.Message;
        }
        UpdateControls();
    }

    private void UpdateControls()
    {
        bool requested = _requestedPort != null;
        _ports.Enabled = !requested;
        _refresh.Enabled = !requested;
        _connect.Text = requested ? "Desconectar" : "Conectar";
        _connect.Enabled = requested || _ports.SelectedItem != null;
    }

    private void RefreshPortSelection(string? port)
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        try
        {
            BeginInvoke(() =>
            {
                RefreshPorts();
                if (port != null && _ports.Items.Contains(port))
                    _ports.SelectedItem = port;
                UpdateControls();
            });
        }
        catch (InvalidOperationException) { }
    }
    private void Report(string status, string packet, string details)
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        try
        {
            BeginInvoke(() =>
            {
                _status.Text = status;
                _packet.Text = packet.TrimEnd('\n');
                _sensorDetails = details;
            });
        }
        catch (InvalidOperationException) { }
    }

    private async Task MonitorAsync(CancellationToken token)
    {
        var computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
        SerialPort? serial = null;
        string? openPort = null;
        DateTime nextScan = DateTime.MinValue;
        try
        {
            computer.Open();
            while (!token.IsCancellationRequested)
            {
                var sensorErrors = Telemetry.UpdateForDiagnostics(computer.Hardware);
                string details = Telemetry.Describe(computer.Hardware);
                if (sensorErrors.Count > 0)
                    details = string.Join(Environment.NewLine, sensorErrors) + Environment.NewLine + details;
                string packet = "";
                string? error = null;
                try
                {
                    if (sensorErrors.Count > 0)
                        throw new InvalidOperationException(sensorErrors[0]);
                    packet = Telemetry.Packet(computer.Hardware);
                }
                catch (InvalidOperationException ex) { error = ex.Message; }

                if (_autoConnect && _requestedPort != null
                    && !SerialPort.GetPortNames().Contains(_requestedPort, StringComparer.OrdinalIgnoreCase))
                {
                    _requestedPort = null;
                    serial?.Dispose();
                    serial = null;
                    openPort = null;
                    RefreshPortSelection(null);
                }

                if (_autoConnect && _requestedPort == null
                    && DateTime.UtcNow >= nextScan)
                {
                    Report("Buscando ESP32 por USB…", packet, details);
                    string probe = error == null ? packet : "M,0.00,0.00,0.00,0.00,0.00,0.00,0.00,0.00,1.00\n";
                    var detected = await SerialPortDetector.FindAndOpenAsync(probe, () => _autoConnect, token);
                    nextScan = DateTime.UtcNow.AddSeconds(10);
                    if (detected != null)
                    {
                        if (_autoConnect && _requestedPort == null)
                        {
                            serial = detected;
                            openPort = detected.PortName;
                            _requestedPort = openPort;
                            RefreshPortSelection(openPort);
                        }
                        else
                            detected.Dispose();
                    }
                }
                string? requested = _requestedPort;
                if (requested != openPort)
                {
                    serial?.Dispose();
                    serial = null;
                    openPort = null;
                }
                string status = error ?? (_autoConnect ? "Esperando ESP32; reintentando automáticamente." : "Sensores disponibles. Selecciona un puerto.");
                if (requested != null)
                {
                    try
                    {
                        if (serial == null)
                        {
                            serial = new SerialPort(requested, 115200)
                            {
                                Encoding = Encoding.ASCII, NewLine = "\n", WriteTimeout = 1000
                            };
                            serial.Open();
                            openPort = requested;
                            await Task.Delay(2000, token);
                            // Refresh after the board's possible reset.
                            continue;
                        }
                        if (error == null && _requestedPort == openPort)
                        {
                            serial.Write(packet);
                            status = $"Transmitiendo por {openPort} · 115200";
                        }
                        else
                            status = error != null ? $"Conectado a {openPort}; {error}" : "Desconectando…";
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or TimeoutException)
                    {
                        serial?.Dispose();
                        serial = null;
                        openPort = null;
                        status = $"Error en {requested}; se reintentará. {ex.Message}";
                    }
                }
                Report(status, packet, details);
                await Task.Delay(1000, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Report("Error al leer el hardware: " + ex.Message, "", "");
        }
        finally
        {
            serial?.Dispose();
            computer.Close();
        }
    }
}
