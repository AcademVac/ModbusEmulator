using Emulator.Devices;

namespace Emulator.Modbus;

/// <summary>
/// Thread-safe storage for Modbus Input Registers and Holding Registers across Unit IDs 1–5.
/// Initialized from a list of <see cref="DeviceDefinition"/> — see <see cref="DeviceMap.All"/>.
/// All input registers are stored as raw <c>ushort</c> to avoid sign-extension at the wire level.
/// </summary>
internal sealed class ModbusRegisterStore
{
    private readonly ushort[][] _rawIr;
    private readonly short[][] _hr;
    private readonly object _lock = new();

    public ModbusRegisterStore(IReadOnlyList<DeviceDefinition> devices)
    {
        int size = devices.Count > 0 ? devices.Max(d => (int)d.UnitId) + 1 : 1;
        _rawIr = new ushort[size][];
        _hr    = new short[size][];
        foreach (var dev in devices)
        {
            if (dev.InputCount   > 0) _rawIr[dev.UnitId] = new ushort[dev.InputCount];
            if (dev.HoldingCount > 0) _hr[dev.UnitId]    = new short[dev.HoldingCount];
        }
    }

    public int InputRegisterCount(byte unitId) =>
        unitId < _rawIr.Length ? (_rawIr[unitId]?.Length ?? 0) : 0;

    public int HoldingRegisterCount(byte unitId) =>
        unitId < _hr.Length ? (_hr[unitId]?.Length ?? 0) : 0;

    public short ReadInputRegister(byte unitId, int addr)
    {
        lock (_lock) { return (short)_rawIr[unitId][addr]; }
    }

    public void WriteInputRegister(byte unitId, int addr, short value)
    {
        lock (_lock) { _rawIr[unitId][addr] = (ushort)value; }
    }

    public ushort ReadInputRegisterRaw(byte unitId, int addr)
    {
        lock (_lock) { return _rawIr[unitId][addr]; }
    }

    public void WriteInputRegisterU(byte unitId, int addr, ushort value)
    {
        lock (_lock) { _rawIr[unitId][addr] = value; }
    }

    public short ReadHoldingRegister(byte unitId, int addr)
    {
        lock (_lock) { return _hr[unitId][addr]; }
    }

    public void WriteHoldingRegister(byte unitId, int addr, short value)
    {
        lock (_lock) { _hr[unitId][addr] = value; }
    }
}
