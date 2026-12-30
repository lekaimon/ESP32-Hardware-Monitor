using Microsoft.Win32;
using System.IO.Ports;
using System.Text;

namespace LibreHardwareMonitor.ESP32;

internal static class SerialPortDetector
{
    // Match only USB serial devices used by common ESP32 boards.
    private static readonly string[] UsbIds =
    [
        "VID_303A", "VID_10C4&PID_EA60", "VID_10C4&PID_EA70",
        "VID_1A86&PID_7523", "VID_1A86&PID_5523", "VID_0403&PID_6001"
    ];

    internal static string[] GetCandidates()
    {
        var available = SerialPort.GetPortNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var usb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
            if (usb == null)
                return [];

            foreach (string deviceId in usb.GetSubKeyNames())
            {
                if (!UsbIds.Any(id => deviceId.StartsWith(id, StringComparison.OrdinalIgnoreCase)))
                    continue;

                using var device = usb.OpenSubKey(deviceId);
                if (device == null)
                    continue;

                foreach (string instance in device.GetSubKeyNames())
                {
                    using var parameters = device.OpenSubKey(instance + @"\Device Parameters");
                    if (parameters?.GetValue("PortName") is string port && available.Contains(port))
                        found.Add(port);
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException
            or System.Security.SecurityException)
        {
            // Manual selection remains available if device metadata cannot be read.
        }
        return found.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    // The existing ESP32 sketch replies "OK" to a valid monitoring packet.
    // Keep the verified port open so the board is not reset a second time.
    internal static async Task<SerialPort?> FindAndOpenAsync(string packet, Func<bool> continueScan, CancellationToken token)
    {
        foreach (string port in GetCandidates())
        {
            token.ThrowIfCancellationRequested();
            if (!continueScan()) return null;
            SerialPort? serial = new(port, 115200)
            {
                Encoding = Encoding.ASCII,
                NewLine = "\n",
                WriteTimeout = 1000
            };
            try
            {
                serial.Open();
                await Task.Delay(2000, token);
                serial.DiscardInBuffer();
                var line = new StringBuilder();
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    serial.Write(packet);
                    for (int tick = 0; tick < 10; tick++)
                    {
                        if (!continueScan()) return null;
                        await Task.Delay(100, token);
                        string incoming = serial.ReadExisting();
                        foreach (char ch in incoming)
                        {
                            if (ch == '\n')
                            {
                                if (line.ToString().Trim() == "OK")
                                {
                                    var verified = serial;
                                    serial = null;
                                    return verified;
                                }
                                line.Clear();
                            }
                            else if (ch != '\r' && line.Length < 256)
                                line.Append(ch);
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or InvalidOperationException or ArgumentException or TimeoutException)
            {
                // A busy or disconnected port does not prevent checking the next one.
            }
            finally
            {
                serial?.Dispose();
            }
        }
        return null;
    }
}