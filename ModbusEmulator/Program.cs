using Emulator.Config;
using Emulator.Modbus;
using Emulator.ThermalModel;

var config = ConfigLoader.Load(Path.Combine(AppContext.BaseDirectory, "config.json"));

Console.WriteLine("=== Thermal System Emulator ===");
Console.WriteLine($"Modbus TCP: 127.0.0.1:{config.Modbus.Port}");
Console.WriteLine("Press Ctrl+C to stop.");
Console.WriteLine();

var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

double dt = config.Simulation.TickIntervalMs / 1000.0;
var simulator = new ThermalSimulator(dt);
using var server = new ModbusServer(simulator);

simulator.Initialize(config.Simulation.TAmbientCelsius);
server.Start(config.Modbus.Port, config.Simulation.InitialSetpointCelsius);

var tickInterval = TimeSpan.FromMilliseconds(config.Simulation.TickIntervalMs);
var logInterval = TimeSpan.FromSeconds(config.Simulation.LogIntervalSeconds);
var lastLog = DateTime.UtcNow;

try
{
    while (!cts.Token.IsCancellationRequested)
    {
        simulator.Step(dt);
        server.UpdateRegisters();

        if (DateTime.UtcNow - lastLog >= logInterval)
        {
            lastLog = DateTime.UtcNow;
            Console.WriteLine(
                $"[{DateTime.Now:HH:mm:ss}] " +
                $"T_sys={simulator.TSystem:F1}°C  " +
                $"T_heat={simulator.THeater:F1}°C  " +
                $"P={simulator.Pressure:F1}kPa  " +
                $"SP={simulator.Setpoint:F1}°C  " +
                $"Pheat={simulator.LastHeaterPower:F0}W  " +
                $"Mode={(simulator.HeaterEnabled ? "ON" : "OFF")}");
        }

        await Task.Delay(tickInterval, cts.Token);
    }
}
catch (OperationCanceledException)
{
    // Normal shutdown
}

Console.WriteLine("Emulator stopped.");
