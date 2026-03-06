namespace Emulator.Config;

public class EmulatorConfig
{
    public ModbusConfig Modbus { get; set; } = new();
    public SimulationConfig Simulation { get; set; } = new();
}

public class ModbusConfig
{
    public int Port { get; set; } = 21316;
}

public class SimulationConfig
{
    public int TickIntervalMs { get; set; } = 100;
    public int LogIntervalSeconds { get; set; } = 5;
    public double InitialSetpointCelsius { get; set; } = 50.0;
    public double TAmbientCelsius { get; set; } = 20.0;
}
