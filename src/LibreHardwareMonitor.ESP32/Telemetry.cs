using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace LibreHardwareMonitor.ESP32;

internal static class Telemetry
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile;
        public ulong TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    public static IEnumerable<IHardware> HardwareTree(IEnumerable<IHardware> roots)
    {
        foreach (var hardware in roots)
        {
            yield return hardware;
            foreach (var child in HardwareTree(hardware.SubHardware))
                yield return child;
        }
    }

    public static List<string> UpdateForDiagnostics(IEnumerable<IHardware> roots)
    {
        var errors = new List<string>();
        foreach (var hardware in HardwareTree(roots))
        {
            try { hardware.Update(); }
            catch (Exception ex)
            {
                errors.Add($"ERROR {hardware.Name} ({hardware.Identifier}): {ex.GetType().Name}: {ex.Message}");
            }
        }
        return errors;
    }
    public static void Update(IHardware hardware)
    {
        hardware.Update();
        foreach (var child in hardware.SubHardware)
            Update(child);
    }

    private static float Read(IHardware hardware, SensorType type, string name)
    {
        var matches = hardware.Sensors.Where(s => s.SensorType == type && s.Name == name).ToArray();
        if (matches.Length != 1 || matches[0].Value is not float value || !float.IsFinite(value))
            throw new InvalidOperationException($"Sensor no disponible o ambiguo: {hardware.Name} / {type} / {name}");
        return value;
    }

    public static string Packet(IEnumerable<IHardware> roots)
    {
        var all = HardwareTree(roots).ToArray();
        var cpus = all.Where(h => h.HardwareType == HardwareType.Cpu).ToArray();
        if (cpus.Length != 1)
            throw new InvalidOperationException("Se necesita una única CPU identificable.");
        var gpus = all.Where(h => h.HardwareType == HardwareType.GpuAmd).ToArray();
        if (gpus.Length > 1)
            gpus = gpus.Where(h => h.Name.Contains("RX 9070", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (gpus.Length != 1)
            throw new InvalidOperationException("No se pudo identificar una única GPU AMD.");
        var cpu = cpus[0];
        var gpu = gpus[0];
        var clocks = cpu.Sensors.Where(s => s.SensorType == SensorType.Clock &&
            Regex.IsMatch(s.Name, @"^(CPU Core|P-Core|E-Core|Core) #\d+$")).ToArray();
        if (clocks.Length == 0 || clocks.Any(s => s.Value is not float v || !float.IsFinite(v) || v <= 0))
            throw new InvalidOperationException("Frecuencias de núcleo CPU no disponibles.");
        double cpuClock = clocks.Average(s => (double)s.Value!.Value);
        float cpuLoad = Read(cpu, SensorType.Load, "CPU Total");
        float cpuTemp = Read(cpu, SensorType.Temperature, "CPU Package");
        float gpuLoad = Read(gpu, SensorType.Load, "GPU Core");
        float gpuTemp = Read(gpu, SensorType.Temperature, "GPU Core");
        float gpuClock = Read(gpu, SensorType.Clock, "GPU Core");
        if (cpuLoad < 0 || cpuLoad > 100 || gpuLoad < 0 || gpuLoad > 100 ||
            cpuTemp < -50 || cpuTemp > 150 || gpuTemp < -50 || gpuTemp > 150 || gpuClock < 0)
            throw new InvalidOperationException("Lectura de hardware fuera de rango.");
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory) || memory.TotalPhys == 0 || memory.AvailPhys > memory.TotalPhys)
            throw new InvalidOperationException("No se pudo leer la memoria física.");
        double used = memory.TotalPhys - memory.AvailPhys;
        double[] values = [cpuLoad, cpuTemp, cpuClock, gpuLoad, gpuTemp, gpuClock,
            100 * used / memory.TotalPhys, used / 1073741824d, memory.TotalPhys / 1073741824d];
        return FormatPacket(values);
    }

    internal static string FormatPacket(double[] values)
    {
        if (values.Length != 9 || values.Any(v => !double.IsFinite(v)))
            throw new InvalidOperationException("El paquete requiere nueve valores numéricos finitos.");
        return "M," + string.Join(",", values.Select(v => v.ToString("F2", CultureInfo.InvariantCulture))) + "\n";
    }

    public static string Describe(IEnumerable<IHardware> roots)
    {
        var lines = new List<string>();
        foreach (var hardware in HardwareTree(roots))
        {
            try
            {
                foreach (var sensor in hardware.Sensors)
                {
                    string label = $"{hardware.Name} | {sensor.Identifier} | {sensor.SensorType} | {sensor.Name}";
                    try
                    {
                        float? value = sensor.Value;
                        lines.Add(label + " = " + (value is float v && float.IsFinite(v)
                            ? v.ToString("F2", CultureInfo.InvariantCulture)
                            : "N/D (sin lectura válida)"));
                    }
                    catch (Exception ex)
                    {
                        lines.Add(label + $" = ERROR {ex.GetType().Name}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                lines.Add($"ERROR {hardware.Name}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        return string.Join(Environment.NewLine, lines);
    }
}