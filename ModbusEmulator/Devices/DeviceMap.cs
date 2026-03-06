namespace Emulator.Devices;

internal static class DeviceMap
{
    // Unit ID constants
    public const byte TSystemUnit  = 1;
    public const byte THeaterUnit  = 2;
    public const byte TAmbientUnit = 3;
    public const byte PressureUnit = 4;
    public const byte PidUnit      = 5;

    // Input register address constants (shared by units 1–4)
    public const int ValueReg  = 0;
    public const int StatusReg = 1;

    // PID unit (5) input register address
    public const int PidMirrorReg = 0;

    // PID unit (5) holding register addresses
    public const int PidSetpointReg = 0;
    public const int PidModeReg     = 1;

    public static IReadOnlyList<DeviceDefinition> All { get; } =
    [
        new DeviceDefinition(TSystemUnit,  "T_system",  InputCount: 2, HoldingCount: 0),
        new DeviceDefinition(THeaterUnit,  "T_heater",  InputCount: 2, HoldingCount: 0),
        new DeviceDefinition(TAmbientUnit, "T_ambient", InputCount: 2, HoldingCount: 0),
        new DeviceDefinition(PressureUnit, "Pressure",  InputCount: 2, HoldingCount: 0),
        new DeviceDefinition(PidUnit,      "PID",       InputCount: 1, HoldingCount: 2),
    ];
}
