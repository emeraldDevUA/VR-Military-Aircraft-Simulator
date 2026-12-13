using System;
using UnityEngine;
public class Engine
{
    public double MaxThrust { get; }

    protected Engine(double maxThrust)
    {
        if (maxThrust < 0)
            throw new ArgumentOutOfRangeException(nameof(maxThrust), "Thrust cannot be negative.");

        MaxThrust = maxThrust;
    }

    public virtual double ComputePropulsionForce(){
        
        return 0.0;
    }

    // Default does nothing; engines with time-dependent behavior override it.
    public virtual void Update(double deltaTime) { }
}

public class LiquidFuelEngine : Engine
{
    private const double AfterburnerMultiplier = 2.0;

    private double _throttle;

    public double Throttle
    {
        get => _throttle;
        set => _throttle = Math.Clamp(value, 0.0, 1.0);
    }

    public bool AfterburnerEnabled { get; set; }

    public LiquidFuelEngine(double maxThrust, double throttle = 0.0)
        : base(maxThrust)
    {
        Throttle = throttle;
        AfterburnerEnabled = false;
    }

    public override double ComputePropulsionForce()
    {
        double multiplier = AfterburnerEnabled ? AfterburnerMultiplier : 1.0;
        return Throttle * MaxThrust * multiplier;
    }
}

public class SolidFuelEngine : Engine
{
    public double BurnTime { get; }
    public double ElapsedTime { get; private set; }

    public bool IsBurnedOut => ElapsedTime >= BurnTime;

    public SolidFuelEngine(double maxThrust, double burnTime)
        : base(maxThrust)
    {
        if (burnTime <= 0)
            throw new ArgumentOutOfRangeException(nameof(burnTime), "Burn time must be positive.");
        ElapsedTime = 0.0f;
        BurnTime = burnTime;
    }

    public override void Update(double deltaTime)
    {
        if (!IsBurnedOut)
            ElapsedTime += deltaTime;
    }

    public override double ComputePropulsionForce()
        => IsBurnedOut ? 0.0 : MaxThrust;
}
