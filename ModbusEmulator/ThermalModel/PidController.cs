namespace Emulator.ThermalModel;

/// <summary>
/// Discrete PI controller with back-calculation anti-windup.
/// Computes heater power (W) from temperature error (setpoint - measurement).
/// </summary>
public class PidController
{
    public double Kp { get; init; }
    public double Ki { get; init; }
    public double Tt { get; init; }
    public double MaxOutput { get; init; }
    public double MinOutput { get; init; }

    private double _integrator;

    public PidController(double kp, double ki, double tt, double maxOutput, double minOutput)
    {
        Kp = kp;
        Ki = ki;
        Tt = tt;
        MaxOutput = maxOutput;
        MinOutput = minOutput;
    }

    /// <summary>Resets the integrator to zero.</summary>
    public void Reset() => _integrator = 0.0;

    /// <summary>
    /// Computes the controller output for one discrete step.
    /// Uses positional PI form with back-calculation anti-windup.
    /// </summary>
    public double Compute(double setpoint, double measurement, double dt)
    {
        double error = setpoint - measurement;
        double uRaw = Kp * error + _integrator;
        double uSat = Math.Clamp(uRaw, MinOutput, MaxOutput);

        // Back-calculation anti-windup: correct integrator by saturation difference
        _integrator += Ki * error * dt + (1.0 / Tt) * (uSat - uRaw) * dt;

        return uSat;
    }
}
