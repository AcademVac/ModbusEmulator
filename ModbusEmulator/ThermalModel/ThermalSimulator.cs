namespace Emulator.ThermalModel;

/// <summary>
/// Simulates the thermal dynamics of the flow-through heating system.
/// Air flows: ambient → heater chamber (air transit delay) → working volume → exhaust.
/// </summary>
public class ThermalSimulator
{
    // Air properties
    private const double AirDensity = 1.2;                // kg/m³
    private const double AirHeatCapacity = 1005.0;         // J/(kg·K)

    // Flow and heat transfer parameters
    private const double VolumetricFlowRate = 0.005;       // m³/s — Q (constant)
    private const double HeaterEffectiveness = 0.7;        // η — fraction of heater ΔT transferred to air

    // Heater chamber: air transit delay τ = HeaterVolume / Q = 0.025 / 0.005 = 5 s
    private const double HeaterVolume = 0.025;             // м³

    // Thermal masses
    private const double HeaterThermalMass = 20.0;         // J/K  → τ_h ≈ 4.7 s
    private const double WorkingVolumeThermalMass = 225.0; // J/K  → τ_s ≈ 29.9 с

    private const double HeatLossCoeff = 1.5;              // W/K — working volume heat loss to ambient
    private const double MaxHeaterPower = 2500.0;          // W

    public double TAmbient { get; set; } = 20.0;            // °C — ambient temperature (configurable)

    // Derived: ṁ·c_p [W/K]
    private static readonly double MassFlowHeatCapacity =
        AirDensity * VolumetricFlowRate * AirHeatCapacity;

    // N = round(τ / dt); changes with configured tick interval
    private readonly int HeaterDelayTicks;
    private readonly double _dt;

    // PID controller for heater temperature: Kp, Ki, Tt calculated via SIMC rule from plant parameters
    // τ_h = M_h / (ṁ·c_p·η) ≈ 4.74 s, K = 1/(ṁ·c_p·η) ≈ 0.237 K/W, τ_cl = τ_h/2 ≈ 2.37 s
    private readonly PidController _heaterPid = new(kp: 8.43, ki: 1.78, tt: 2.37, maxOutput: 2500.0, minOutput: 0.0);

    // State
    public double THeater { get; private set; } = 20.0;
    public double TSystem { get; private set; } = 20.0;
    public double Pressure => 101.3 * (TSystem + 273.15) / 293.15; // kPa
    public double LastHeaterPower { get; private set; }

    // Control inputs (written by Modbus server)
    public double Setpoint { get; set; } = 50.0;           // °C — PID setpoint
    public bool HeaterEnabled { get; set; } = false;

    // Heater air delay: FIFO buffer of air temperatures in transit through heater chamber
    private readonly Queue<double> _heaterDelayBuffer;

    public ThermalSimulator(double dt = 0.1)
    {
        _dt = dt;
        // N = round(τ / dt); changes with configured tick interval
        HeaterDelayTicks = (int)Math.Round(HeaterVolume / (VolumetricFlowRate * dt));
        _heaterDelayBuffer = new Queue<double>(HeaterDelayTicks + 1);
        for (int i = 0; i < HeaterDelayTicks; i++)
            _heaterDelayBuffer.Enqueue(TAmbient);
    }

    /// <summary>
    /// Resets the simulator to a thermally consistent state at the given ambient temperature.
    /// Sets TAmbient, THeater, TSystem to tAmbient; refills the FIFO delay buffer; resets PID.
    /// </summary>
    public void Initialize(double tAmbient)
    {
        TAmbient = tAmbient;
        THeater = tAmbient;
        TSystem = tAmbient;
        _heaterDelayBuffer.Clear();
        for (int i = 0; i < HeaterDelayTicks; i++)
            _heaterDelayBuffer.Enqueue(tAmbient);
        _heaterPid.Reset();
    }

    /// <summary>
    /// Advances the simulation by one tick of duration <paramref name="dt"/> seconds.
    /// </summary>
    public void Step(double dt)
    {
        double mcp = MassFlowHeatCapacity;

        double pHeater;
        if (HeaterEnabled)
        {
            pHeater = _heaterPid.Compute(Setpoint, THeater, dt);
        }
        else
        {
            pHeater = 0.0;
            _heaterPid.Reset();
        }
        LastHeaterPower = pHeater;

        // Air temperature leaving the heater chamber
        double tAirOut = TAmbient + HeaterEffectiveness * (THeater - TAmbient);

        // Heater element: gains power, loses heat to airflow
        double dTHeater = (pHeater - mcp * HeaterEffectiveness * (THeater - TAmbient)) / HeaterThermalMass;

        // Heater air delay: push air leaving heater, pull air entering working volume
        _heaterDelayBuffer.Enqueue(tAirOut);
        double tInlet = _heaterDelayBuffer.Dequeue(); // air entering the working volume

        // Working volume: heated by inlet air, loses heat to ambient
        double dTSystem = (mcp * (tInlet - TSystem) - HeatLossCoeff * (TSystem - TAmbient)) / WorkingVolumeThermalMass;

        THeater += dTHeater * dt;
        TSystem += dTSystem * dt;
    }

    /// <summary>
    /// Encodes a temperature in °C as INT16 × 10 for Modbus.
    /// </summary>
    public static short EncodeTemperature(double celsius) =>
        (short)Math.Clamp(Math.Round(celsius * 10.0), short.MinValue, short.MaxValue);

    /// <summary>
    /// Encodes pressure in kPa as UINT16 × 10 for Modbus.
    /// </summary>
    public static ushort EncodePressure(double kPa) =>
        (ushort)Math.Clamp(Math.Round(kPa * 10.0), 0, ushort.MaxValue);
}
