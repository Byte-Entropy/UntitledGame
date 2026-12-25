using System;

namespace Craftory.Simulation;

/*
 * Discrete locomotion and combat states for the player finite state machine.
 */
public enum PlayerState : byte
{
    Idle = 0,
    Moving = 1,
    Airborne = 2,
    Sliding = 3,
    Rolling = 4,
    Hurt = 5,
    Dead = 6
}

/*
 * Deterministic 60 TPS player combat and locomotion state machine.
 * Tracks health, dodge-roll i-frames (ticks 2..18 of 22), hurt stagger, and death events.
 */
public sealed class PlayerFsm
{
    public const int TicksPerSecond = 60;
    public const int RollDurationTicks = 22;
    public const int RollIFrameStartTick = 2;
    public const int RollIFrameEndTick = 18;
    public const int HurtDurationTicks = 12;
    public const int PostHurtIFrameTicks = 30;

    public PlayerState State { get; private set; } = PlayerState.Idle;
    public float MaxHealth { get; }
    public float Health { get; private set; }

    public int StateTick { get; private set; }
    public int InvulnerableTicksRemaining { get; private set; }

    public bool IsRolling => State == PlayerState.Rolling;
    public bool GodMode { get; set; }

    /*
     * Immediately kills the player regardless of GodMode or i-frames (e.g. kill-plane or debug command).
     * Emits Damaged and Died events and transitions to PlayerState.Dead.
     */
    public void ForceKill()
    {
        if (State == PlayerState.Dead) return;
        Health = 0.0f;
        Damaged?.Invoke(MaxHealth, 0.0f);
        TransitionTo(PlayerState.Dead);
        Died?.Invoke();
    }
    public bool IsDead => State == PlayerState.Dead;
    public bool IsInvulnerable =>
        InvulnerableTicksRemaining > 0 ||
        (State == PlayerState.Rolling && StateTick >= RollIFrameStartTick && StateTick <= RollIFrameEndTick);

    public float RollProgress => State == PlayerState.Rolling
        ? Math.Clamp(StateTick / (float)RollDurationTicks, 0.0f, 1.0f)
        : 0.0f;

    public event Action<float, float>? Damaged;
    public event Action? Died;

    /*
     * Initializes the player FSM with the specified maximum health, starting at full HP in Idle.
     */
    public PlayerFsm(float maxHealth = 100.0f)
    {
        MaxHealth = maxHealth;
        Health = maxHealth;
    }

    /*
     * Restores full health, clears i-frames, and returns the FSM to Idle (used on respawn/world load).
     */
    public void Reset()
    {
        Health = MaxHealth;
        State = PlayerState.Idle;
        StateTick = 0;
        InvulnerableTicksRemaining = 0;
    }

    /*
     * Restores up to amount HP when alive, clamped to MaxHealth. Returns the actual HP gained.
     */
    public float Heal(float amount)
    {
        if (State == PlayerState.Dead || amount <= 0.0f) return 0.0f;
        float next = Math.Min(MaxHealth, Health + amount);
        float healed = next - Health;
        Health = next;
        return healed;
    }

    /*
     * Attempts to enter the Rolling dodge state if not already rolling, hurt, or dead.
     * Returns true if the roll began.
     */
    public bool TryStartRoll()
    {
        if (State == PlayerState.Rolling || State == PlayerState.Hurt || State == PlayerState.Dead)
        {
            return false;
        }

        TransitionTo(PlayerState.Rolling);
        return true;
    }

    /*
     * Applies incoming damage unless blocked by GodMode, death, or active i-frames.
     * Triggers Hurt stagger + post-hit i-frames, or transitions to Dead when HP reaches 0.
     */
    public bool TryApplyDamage(float amount)
    {
        if (GodMode || amount <= 0.0f || State == PlayerState.Dead || IsInvulnerable)
        {
            return false;
        }

        Health = Math.Max(0.0f, Health - amount);
        Damaged?.Invoke(amount, Health);

        if (Health <= 0.0f)
        {
            TransitionTo(PlayerState.Dead);
            Died?.Invoke();
            return true;
        }

        // Grant brief post-hit invulnerability to prevent multi-frame damage stacking.
        InvulnerableTicksRemaining = PostHurtIFrameTicks;
        TransitionTo(PlayerState.Hurt);
        return true;
    }

    /*
     * Advances the FSM by one 60 Hz physics tick using current grounded/moving/sliding flags.
     * Counts down i-frames and exits timed states (Rolling, Hurt) back into locomotion states.
     */
    public void StepTick(bool isGrounded, bool isMoving, bool isSliding)
    {
        if (InvulnerableTicksRemaining > 0)
        {
            InvulnerableTicksRemaining--;
        }

        StateTick++;

        if (State == PlayerState.Dead)
        {
            return;
        }

        if (State == PlayerState.Rolling)
        {
            if (StateTick >= RollDurationTicks)
            {
                TransitionTo(ResolveLocomotionState(isGrounded, isMoving, isSliding));
            }
            return;
        }

        if (State == PlayerState.Hurt)
        {
            if (StateTick >= HurtDurationTicks)
            {
                TransitionTo(ResolveLocomotionState(isGrounded, isMoving, isSliding));
            }
            return;
        }

        PlayerState next = ResolveLocomotionState(isGrounded, isMoving, isSliding);
        if (next != State)
        {
            TransitionTo(next);
        }
    }

    /*
     * Resolves the baseline locomotion state from physics flags (Airborne > Sliding > Moving > Idle).
     */
    private static PlayerState ResolveLocomotionState(bool isGrounded, bool isMoving, bool isSliding)
    {
        if (!isGrounded) return PlayerState.Airborne;
        if (isSliding) return PlayerState.Sliding;
        return isMoving ? PlayerState.Moving : PlayerState.Idle;
    }

    /*
     * Switches to the target PlayerState and resets the per-state tick counter to 0.
     */
    private void TransitionTo(PlayerState next)
    {
        State = next;
        StateTick = 0;
    }
}
