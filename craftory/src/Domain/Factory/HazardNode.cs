using System;

namespace Craftory.Simulation;

/*
 * HazardNode.cs
 * Stationary crystalline/mechanical combat hazard ticked at 20 TPS.
 * Telegraphs for 8 ticks before firing a radial pulse hit check against the player.
 */
public sealed class HazardNode : ISimulationTickable
{
    public const int PulseIntervalTicks = 20;
    public const int TelegraphTicks = 8;

    public int Id { get; }
    public float WorldX { get; }
    public float WorldY { get; }
    public float WorldZ { get; }
    public float Radius { get; }
    public float Damage { get; }

    public int TickInCycle { get; private set; }
    public bool IsTelegraphing => TickInCycle >= (PulseIntervalTicks - TelegraphTicks);
    public float TelegraphProgress => IsTelegraphing
        ? (TickInCycle - (PulseIntervalTicks - TelegraphTicks)) / (float)TelegraphTicks
        : 0.0f;

    public event Action<HazardNode>? TelegraphStarted;
    public event Action<HazardNode>? PulseFired;

    /*
     * Creates a hazard node at world coordinates with configurable blast radius, damage,
     * and starting phase offset within the 20-tick pulse cycle.
     */
    public HazardNode(
        int id,
        float worldX,
        float worldY,
        float worldZ,
        float radius = 7.0f,
        float damage = 18.0f,
        int phaseOffsetTicks = 0)
    {
        Id = id;
        WorldX = worldX;
        WorldY = worldY;
        WorldZ = worldZ;
        Radius = radius;
        Damage = damage;
        // Normalize negative or out-of-range phase offsets into [0, PulseIntervalTicks).
        TickInCycle = ((phaseOffsetTicks % PulseIntervalTicks) + PulseIntervalTicks) % PulseIntervalTicks;
    }

    /*
     * Advances the 20-tick pulse cycle, firing TelegraphStarted and PulseFired events.
     */
    public void StepTick()
    {
        TickInCycle++;

        if (TickInCycle == PulseIntervalTicks - TelegraphTicks)
        {
            TelegraphStarted?.Invoke(this);
        }

        if (TickInCycle >= PulseIntervalTicks)
        {
            TickInCycle = 0;
            PulseFired?.Invoke(this);
        }
    }
}
