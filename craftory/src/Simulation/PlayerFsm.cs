using System;

namespace Craftory.Simulation;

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

    public PlayerFsm(float maxHealth = 100.0f)
    {
        MaxHealth = maxHealth;
        Health = maxHealth;
    }

    public void Reset()
    {
        Health = MaxHealth;
        State = PlayerState.Idle;
        StateTick = 0;
        InvulnerableTicksRemaining = 0;
    }

    public bool TryStartRoll()
    {
        if (State == PlayerState.Rolling || State == PlayerState.Hurt || State == PlayerState.Dead)
        {
            return false;
        }

        TransitionTo(PlayerState.Rolling);
        return true;
    }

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

        InvulnerableTicksRemaining = PostHurtIFrameTicks;
        TransitionTo(PlayerState.Hurt);
        return true;
    }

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

    private static PlayerState ResolveLocomotionState(bool isGrounded, bool isMoving, bool isSliding)
    {
        if (!isGrounded) return PlayerState.Airborne;
        if (isSliding) return PlayerState.Sliding;
        return isMoving ? PlayerState.Moving : PlayerState.Idle;
    }

    private void TransitionTo(PlayerState next)
    {
        State = next;
        StateTick = 0;
    }
}
