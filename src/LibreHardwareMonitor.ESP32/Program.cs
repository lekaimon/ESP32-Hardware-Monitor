using LibreHardwareMonitor.Hardware;

namespace LibreHardwareMonitor.ESP32;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--self-test", StringComparer.OrdinalIgnoreCase))
        {
            string packet = Telemetry.FormatPacket([45, 62, 4200, 75, 58, 2100, 48, 15.4, 32]);
            bool valid = packet == "M,45.00,62.00,4200.00,75.00,58.00,2100.00,48.00,15.40,32.00\n"
                && packet.TrimEnd('\n').Split(',').Length == 10;
            Console.WriteLine(valid ? "Formato M correcto." : "Formato M incorrecto.");
            return valid ? 0 : 1;
        }
        if (args.Contains("--diagnose", StringComparer.OrdinalIgnoreCase))
        {
            int outputIndex = Array.IndexOf(args, "--output");
            using TextWriter? output = outputIndex >= 0 && outputIndex + 1 < args.Length
                ? File.CreateText(args[outputIndex + 1]) : null;
            return Diagnose(output ?? Console.Out);
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MonitorForm());
        return 0;
    }

    private static int Diagnose(TextWriter output)
    {
        var computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
        try
        {
            computer.Open();
            foreach (var hardware in computer.Hardware)
                Telemetry.Update(hardware);
            Thread.Sleep(1000);
            foreach (var hardware in computer.Hardware)
                Telemetry.Update(hardware);
            output.WriteLine(Telemetry.Describe(computer.Hardware));
            output.WriteLine("Paquete: " + Telemetry.Packet(computer.Hardware).TrimEnd('\n'));
            return 0;
        }
        catch (Exception ex)
        {
            output.WriteLine("Diagnóstico incompleto: " + ex.Message);
            return 1;
        }
        finally
        {
            computer.Close();
        }
    }
}
