namespace Emulator.Devices;

internal record DeviceDefinition(byte UnitId, string Name, int InputCount, int HoldingCount);
