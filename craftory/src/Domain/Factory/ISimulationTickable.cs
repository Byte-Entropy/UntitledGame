namespace Craftory.Simulation;

/*
 * ISimulationTickable
 * Pure-C# contract for deterministic simulation entities stepped at 20 TPS
 * inside SimulationWorld.RunSingleTick() (e.g., FactoryMachine, HazardNode).
 */
public interface ISimulationTickable
{
    /*
     * Advances this entity's internal state by one fixed simulation tick (0.05s at 20 TPS).
     */
    void StepTick();
}
