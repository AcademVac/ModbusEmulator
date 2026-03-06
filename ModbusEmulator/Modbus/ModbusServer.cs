using System.Net;
using System.Net.Sockets;
using Emulator.Devices;
using Emulator.ThermalModel;

namespace Emulator.Modbus;

/// <summary>
/// Modbus TCP server that exposes simulation state via Unit IDs 1–5.
///
/// Register map:
///   Unit 1 — T_system:  IR[0]=temp (INT16×10 °C), IR[1]=status
///   Unit 2 — T_heater:  IR[0]=temp (INT16×10 °C), IR[1]=status
///   Unit 3 — T_ambient: IR[0]=temp (INT16×10 °C), IR[1]=status
///   Unit 4 — Pressure:  IR[0]=press (UINT16×10 kPa), IR[1]=status
///   Unit 5 — PID:       IR[0]=T_heater mirror, HR[0]=setpoint, HR[1]=mode
///
/// Implemented over BCL TcpListener/NetworkStream — no external dependencies.
/// </summary>
public sealed class ModbusServer : IDisposable
{
    private readonly ThermalSimulator _sim;
    private readonly ModbusRegisterStore _store;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private bool _disposed;

    public ModbusServer(ThermalSimulator simulator)
    {
        _sim   = simulator;
        _store = new ModbusRegisterStore(DeviceMap.All);
    }

    public void Start(int port, double initialSetpointCelsius = 50.0)
    {
        _store.WriteHoldingRegister(DeviceMap.PidUnit, DeviceMap.PidSetpointReg, (short)(initialSetpointCelsius * 10));
        _store.WriteHoldingRegister(DeviceMap.PidUnit, DeviceMap.PidModeReg, 0);
        _cts      = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Any, port);
        _listener.Start();
        Console.WriteLine($"Modbus TCP server listening on port {port}");
        _ = AcceptLoopAsync(_cts.Token);
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener!.AcceptTcpClientAsync(ct);
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException)
            {
                break;
            }

            client.ReceiveTimeout = 5000;
            _ = new ModbusConnection(client, _store).HandleAsync(ct)
                .ContinueWith(t => Console.Error.WriteLine($"[Modbus] Unexpected error: {t.Exception!.InnerException}"),
                    TaskContinuationOptions.OnlyOnFaulted);
        }
    }

    /// <summary>
    /// Updates all Modbus registers from current simulation state.
    /// Also reads HR[0]/HR[1] of Unit 5 and applies setpoint/mode to the simulator.
    /// Call this after each simulation tick.
    /// </summary>
    public void UpdateRegisters()
    {
        // Unit 1 — T_system
        _store.WriteInputRegister(DeviceMap.TSystemUnit,  DeviceMap.ValueReg,  ThermalSimulator.EncodeTemperature(_sim.TSystem));
        _store.WriteInputRegister(DeviceMap.TSystemUnit,  DeviceMap.StatusReg, 0); // Always OK — alarm detection out of scope (emulator)

        // Unit 2 — T_heater
        _store.WriteInputRegister(DeviceMap.THeaterUnit,  DeviceMap.ValueReg,  ThermalSimulator.EncodeTemperature(_sim.THeater));
        _store.WriteInputRegister(DeviceMap.THeaterUnit,  DeviceMap.StatusReg, 0); // Always OK — alarm detection out of scope (emulator)

        // Unit 3 — T_ambient
        _store.WriteInputRegister(DeviceMap.TAmbientUnit, DeviceMap.ValueReg,  ThermalSimulator.EncodeTemperature(_sim.TAmbient));
        _store.WriteInputRegister(DeviceMap.TAmbientUnit, DeviceMap.StatusReg, 0); // Always OK — alarm detection out of scope (emulator)

        // Unit 4 — Pressure (stored as ushort to avoid sign-extension)
        _store.WriteInputRegisterU(DeviceMap.PressureUnit, DeviceMap.ValueReg,  ThermalSimulator.EncodePressure(_sim.Pressure));
        _store.WriteInputRegister(DeviceMap.PressureUnit,  DeviceMap.StatusReg, 0); // Always OK — alarm detection out of scope (emulator)

        // Unit 5 — PID controller: T_heater mirror
        _store.WriteInputRegister(DeviceMap.PidUnit, DeviceMap.PidMirrorReg, ThermalSimulator.EncodeTemperature(_sim.THeater));

        // Sync setpoint and mode written by client via HR
        _sim.Setpoint      = _store.ReadHoldingRegister(DeviceMap.PidUnit, DeviceMap.PidSetpointReg) / 10.0;
        _sim.HeaterEnabled = _store.ReadHoldingRegister(DeviceMap.PidUnit, DeviceMap.PidModeReg) != 0;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _cts?.Cancel();
            _listener?.Stop();
            _cts?.Dispose();
            _disposed = true;
        }
    }
}
