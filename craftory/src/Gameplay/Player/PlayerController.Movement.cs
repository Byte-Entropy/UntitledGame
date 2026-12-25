using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

/*
 * PlayerController.Movement.cs
 * Handles input handling (_UnhandledInput), core 60 Hz character physics (_PhysicsProcess),
 * auto-step, slide/crouch/roll, conveyor belt carry, stamina regen, and ocean/biome hazards.
 */
public partial class PlayerController
{
    /*
     * Processes discrete player input: POV toggle, noclip, jump, double-tap roll, hotbar 1-6,
     * RMB grapple/laser-surf, LMB mining/belt levers, scroll camera zoom, and mouse look.
     */
    public override void _UnhandledInput(InputEvent @event)
    {
        if (Craftory.UI.UiMenuStack.TextInputActive) return;
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (KeybindConfig.Matches(key, GameAction.TakeScreenshot))
            {
                PlayerScreenshot.TakeScreenshot(GetViewport());
            }
            else if (KeybindConfig.Matches(key, GameAction.TogglePov))
            {
                _isThirdPerson = !_isThirdPerson;
                UpdateBodyVisibility();
            }
            else if (KeybindConfig.Matches(key, GameAction.Noclip))
            {
                ToggleNoclip();
            }
            else if (KeybindConfig.Matches(key, GameAction.Jump))
            {
                _jumpQueued = true;
            }
            else if (KeybindConfig.Matches(key, GameAction.SprintRoll))
            {
                if (_elapsedTime - _lastShiftTapTime <= RollDoubleTapWindow)
                {
                    TryStartRoll();
                    _lastShiftTapTime = -10.0f;
                }
                else
                {
                    _lastShiftTapTime = _elapsedTime;
                }
            }
            else if (key.Keycode >= Key.Key1 && key.Keycode <= Key.Key6)
            {
                SelectHotbarSlot((int)(key.Keycode - Key.Key1));
            }
        }
        else if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right)
            {
                BuildController? bc = GetNodeOrNull<BuildController>("../BuildController");
                bool building = bc != null && (bc.IsBuildModeActive || bc.IsDismantleMode);
                if (mb.Pressed && !building && !Craftory.UI.UiMenuStack.IsAnyMenuOpen && Input.MouseMode == Input.MouseModeEnum.Captured)
                {
                    TryStartGrappleOrLaserSurf();
                }
                else if (!mb.Pressed && _isGrappling)
                {
                    StopGrapple(launch: false);
                }
            }
            if (!mb.Pressed) return;
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (!Craftory.UI.UiMenuStack.IsAnyMenuOpen && Input.MouseMode != Input.MouseModeEnum.Captured)
                {
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                }
                else if (HoveredBeltLeverId > 0)
                {
                    BeltLeverPulled?.Invoke(HoveredBeltLeverId);
                }
                else
                {
                    TryMineHoveredDeposit();
                }
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                BuildController? bc = GetNodeOrNull<BuildController>("../BuildController");
                if (bc != null && bc.IsBuildModeActive) return;

                if (_isThirdPerson)
                {
                    if (ThirdPersonDistance <= MinThirdPersonDistance + 0.05f)
                    {
                        _isThirdPerson = false;
                        UpdateBodyVisibility();
                    }
                    else
                    {
                        ThirdPersonDistance = Mathf.Clamp(ThirdPersonDistance - 0.65f, MinThirdPersonDistance, MaxThirdPersonDistance);
                    }
                }
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                BuildController? bc = GetNodeOrNull<BuildController>("../BuildController");
                if (bc != null && bc.IsBuildModeActive) return;
                if (!_isThirdPerson)
                {
                    _isThirdPerson = true;
                    ThirdPersonDistance = MinThirdPersonDistance;
                    UpdateBodyVisibility();
                }
                else
                {
                    ThirdPersonDistance = Mathf.Clamp(ThirdPersonDistance + 0.65f, MinThirdPersonDistance, MaxThirdPersonDistance);
                }
            }
        }
        else if (@event is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            RotateY(-mm.Relative.X * MouseSensitivity);
            _pitch = Mathf.Clamp(_pitch - mm.Relative.Y * MouseSensitivity, Mathf.DegToRad(-82.0f), Mathf.DegToRad(82.0f));
            _headPivot.Rotation = new Vector3(_pitch, 0.0f, 0.0f);
        }
    }

    /*
     * Attempts to initiate a stamina-consuming dodge roll along the player's wish/facing direction;
     * also triggers Era 3 RefractionBlink teleportation if unlocked.
     */
    private void TryStartRoll()
    {
        if (_isNoclip || !IsOnFloor() || Stamina < RollStaminaCost) return;
        if (!_fsm.TryStartRoll()) return;

        Vector3 wishDir = GetWishDirection();
        _rollDir = wishDir.LengthSquared() > 0.001f ? wishDir : -Transform.Basis.Z;
        _rollDir.Y = 0.0f;
        _rollDir = _rollDir.Normalized();

        _isSliding = false;
        _isCrouching = false;
        ConsumeStamina(RollStaminaCost);
        _footsteps.PlayDoubleJump();

        if (HasSuitUpgrade("RefractionBlink"))
        {
            PerformRefractionBlink(_rollDir);
        }
    }

    /*
     * Toggles debug noclip flight, disabling the physics capsule collider and clearing ground states.
     */
    private void ToggleNoclip()
    {
        _isNoclip = !_isNoclip;
        _collider.Disabled = _isNoclip;
        _isSliding = false;
        _isCrouching = false;
        Velocity = Vector3.Zero;
    }

    /*
     * Core 60 Hz character simulation: routes special states (loading, death, cloud-drop, noclip,
     * laser-surf, grapple), then integrates water buoyancy/gravity, crouch/slide/roll, wall-run,
     * jump/double-jump, belt carry, step-up motion, steam/portal checks, footsteps, and biome hazards.
     */
    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _elapsedTime += dt;

        if (_heldByLoadingScreen)
        {
            Velocity = Vector3.Zero;
            return;
        }

        if (_isDying)
        {
            ProcessDeathCam(dt);
            return;
        }

        if (_isCloudDropping)
        {
            ProcessCloudDrop(dt);
            UpdateTelemetry(dt);
            UpdateCameraAndPosture(dt);
            return;
        }

        if (_isNoclip)
        {
            ProcessNoclip(dt);
            UpdateTelemetry(dt);
            UpdateCameraAndPosture(dt);
            return;
        }

        if (_steamBoostCooldown > 0.0f) _steamBoostCooldown -= dt;
        if (_portalCooldown > 0.0f) _portalCooldown -= dt;
        if (_mineAttackCooldown > 0.0f) _mineAttackCooldown -= dt;
        if (_swingAnimTimer > 0.0f) _swingAnimTimer = Mathf.Max(0.0f, _swingAnimTimer - dt);

        if (_isLaserSurfing)
        {
            ProcessLaserSurf(dt);
            UpdateTelemetry(dt);
            UpdateCameraAndPosture(dt);
            return;
        }

        if (_isGrappling)
        {
            ProcessGrapple(dt);
            UpdateTelemetry(dt);
            UpdateCameraAndPosture(dt);
            return;
        }

        Vector3 vel = Velocity;
        bool onFloor = IsOnFloor();
        float waterLevel = _terrain?.Generator?.WaterLevel ?? InfiniteWorldGenerator.DefaultWaterLevel;
        IsInWater = GlobalPosition.Y < waterLevel - 0.15f;

        if (IsInWater)
        {
            float targetFloatY = waterLevel - 0.55f;
            float depthError = targetFloatY - GlobalPosition.Y;
            vel.Y = Mathf.Lerp(vel.Y, Mathf.Clamp(depthError * 6.0f, -4.0f, 5.5f), Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
            _jumpsRemaining = MaxJumps;
            _isSliding = false;
        }
        else if (onFloor)
        {
            _jumpsRemaining = MaxJumps;
        }
        else
        {
            vel.Y -= Gravity * dt;
        }

        Vector3 wishDir = GetWishDirection();
        bool crouchHeld = KeybindConfig.IsActionPressed(GameAction.CrouchSlide);
        bool sprinting = KeybindConfig.IsActionPressed(GameAction.SprintRoll) && !crouchHeld && wishDir.LengthSquared() > 0.001f;

        // Separate player-driven horizontal velocity from conveyor belt push so friction/accel don't fight belts.
        Vector3 horizVel = new(vel.X - _lastBeltPush.X, 0.0f, vel.Z - _lastBeltPush.Z);
        float horizSpeed = horizVel.Length();

        if (_fsm.IsRolling)
        {
            float rollRemaining = 1.0f - _fsm.RollProgress;
            float speed = Mathf.Lerp(WalkSpeed, RollSpeed, rollRemaining);
            horizVel = _rollDir * speed;
            _jumpQueued = false;
        }
        else
        {
            if (crouchHeld && onFloor)
            {
                if (!_isSliding && !_isCrouching)
                {
                    if (horizSpeed >= SlideMinSpeed)
                    {
                        _isSliding = true;
                        Vector3 boostDir = horizSpeed > 0.1f ? horizVel.Normalized() : -Transform.Basis.Z;
                        horizVel = boostDir * Mathf.Min(horizSpeed * SlideInitialBoost, MaxSlideSpeed);
                    }
                    else
                    {
                        _isCrouching = true;
                    }
                }
            }
            else
            {
                _isSliding = false;
                _isCrouching = false;
            }

            if (_isSliding && onFloor)
            {
                Vector3 floorNormal = GetFloorNormal();
                Vector3 slopeHoriz = new(floorNormal.X, 0.0f, floorNormal.Z);
                float slopeMag = slopeHoriz.Length();

                if (slopeMag > 0.14f)
                {
                    horizVel += slopeHoriz * SlideDownslopeAccel * dt;
                }

                if (wishDir.LengthSquared() > 0.001f)
                {
                    horizVel += wishDir * SlideSteerStrength * dt;
                }

                bool magBeltSurf = HasSuitUpgrade("MagBoots") && _lastBeltPush.LengthSquared() > 0.01f;
                float currentSpeed = horizVel.Length();
                if (currentSpeed > 0.01f && !magBeltSurf)
                {
                    float drop = SlideFriction * dt;
                    float newSpeed = Mathf.Max(0.0f, currentSpeed - drop);
                    horizVel = horizVel.Normalized() * Mathf.Min(newSpeed, MaxSlideSpeed);
                }
                else if (magBeltSurf)
                {
                    horizVel += _lastBeltPush.Normalized() * 14.0f * dt;
                    if (horizVel.Length() > MaxSlideSpeed * 1.25f) horizVel = horizVel.Normalized() * (MaxSlideSpeed * 1.25f);
                }

                float downhillDot = horizVel.LengthSquared() > 0.01f && slopeMag > 0.01f
                    ? horizVel.Normalized().Dot(slopeHoriz)
                    : 0.0f;

                if (horizVel.Length() <= SlideStopSpeed && downhillDot < 0.16f)
                {
                    _isSliding = false;
                    _isCrouching = true;
                }
            }
            else if (IsInWater)
            {
                Vector3 targetHoriz = wishDir * (WalkSpeed * 0.65f);
                horizVel = horizVel.Lerp(targetHoriz, Mathf.Clamp(5.0f * dt, 0.0f, 1.0f));
            }
            else if (onFloor)
            {
                float targetSpeed = _isCrouching ? CrouchSpeed : (sprinting ? SprintSpeed : WalkSpeed);

                Vector3 floorNormal = GetFloorNormal();
                Vector3 slopeHoriz = new(floorNormal.X, 0.0f, floorNormal.Z);
                float downslopeAlign = wishDir.LengthSquared() > 0.001f ? Mathf.Max(0.0f, wishDir.Dot(slopeHoriz)) : 0.0f;
                targetSpeed += downslopeAlign * RunDownslopeBoost;

                Vector3 targetHoriz = wishDir * targetSpeed;
                horizVel = horizVel.Lerp(targetHoriz, Mathf.Clamp(Acceleration * dt, 0.0f, 1.0f));
            }
            else
            {
                if (wishDir.LengthSquared() > 0.001f)
                {
                    float airTargetSpeed = Mathf.Max(horizSpeed, sprinting ? SprintSpeed : WalkSpeed);
                    Vector3 targetHoriz = wishDir * airTargetSpeed;
                    horizVel = horizVel.Lerp(targetHoriz, Mathf.Clamp(AirControl * dt, 0.0f, 1.0f));
                }
            }

            UpdateWallRun(dt, onFloor, wishDir, ref vel, ref horizVel);

            if (_jumpQueued)
            {
                _jumpQueued = false;
                if (_isWallRunning)
                {
                    horizVel += _wallRunNormal * 8.5f;
                    vel.Y = JumpVelocity * 1.08f;
                    _isWallRunning = false;
                    _jumpsRemaining = Mathf.Max(1, MaxJumps - 1);
                    _footsteps.PlayDoubleJump();
                }
                else if (IsInWater)
                {
                    vel.Y = JumpVelocity * 0.85f;
                }
                else if (onFloor)
                {
                    if (_isSliding)
                    {
                        float boosted = Mathf.Min(Mathf.Max(horizVel.Length(), WalkSpeed) * SlideJumpBoost, MaxSlideSpeed);
                        Vector3 jumpDir = horizVel.LengthSquared() > 0.01f ? horizVel.Normalized() : -Transform.Basis.Z;
                        horizVel = jumpDir * boosted;
                        _isSliding = false;
                        _isCrouching = false;
                    }
                    vel.Y = JumpVelocity;
                    _jumpsRemaining = Mathf.Max(0, MaxJumps - 1);
                }
                else if (_jumpsRemaining > 0)
                {
                    vel.Y = DoubleJumpVelocity;
                    _jumpsRemaining--;
                    _footsteps.PlayDoubleJump();
                }
            }
        }

        Vector3 beltPush = GetFloorBeltPush();
        _lastBeltPush = beltPush;
        vel.X = horizVel.X + beltPush.X;
        vel.Z = horizVel.Z + beltPush.Z;

        UpdateStaminaRegen(dt, _fsm.IsRolling);

        Velocity = vel;
        MoveWithStepUp(dt, onFloor);

        CheckSteamVentBoost();
        CheckPortalGateTransfer();

        _fsm.StepTick(IsOnFloor(), horizVel.LengthSquared() > 0.15f, _isSliding);

        UpdateFootsteps(dt, sprinting);
        UpdateOceanFogHazard();
        UpdateBiomeHazard(dt);
        UpdateTelemetry(dt);

        if (GlobalPosition.Y < FallRespawnY)
        {
            Respawn();
        }

        UpdateCameraAndPosture(dt);
    }

    /*
     * Performs MoveAndSlide with automatic stair/curb step-up up to MaxStepHeight when walking
     * into a steep vertical face (|normal.Y| < 0.5) while grounded and not sliding or on a belt.
     */
    private void MoveWithStepUp(float dt, bool wasOnFloor)
    {
        Vector3 horizMotion = new(Velocity.X * dt, 0.0f, Velocity.Z * dt);
        bool onBelt = _lastBeltPush.LengthSquared() > 0.01f;
        bool tryStep = !onBelt && !_isSliding && wasOnFloor && Velocity.Y <= 0.1f && horizMotion.LengthSquared() > 0.00001f;

        if (!tryStep)
        {
            MoveAndSlide();
            EnforceSlideAntiClip();
            return;
        }

        var collision = new KinematicCollision3D();
        bool hitHoriz = TestMove(GlobalTransform, horizMotion, collision);

        if (hitHoriz && Mathf.Abs(collision.GetNormal().Y) < 0.5f)
        {
            // Probe up by MaxStepHeight, forward by horizMotion, then snap back down onto the step top.
            Transform3D upXform = GlobalTransform;
            upXform.Origin.Y += MaxStepHeight;

            if (!TestMove(GlobalTransform, Vector3.Up * MaxStepHeight) && !TestMove(upXform, horizMotion))
            {
                GlobalPosition = upXform.Origin + horizMotion;
                var downCol = new KinematicCollision3D();
                if (TestMove(GlobalTransform, Vector3.Down * (MaxStepHeight + 0.15f), downCol))
                {
                    GlobalPosition += downCol.GetTravel();
                }
                return;
            }
        }

        MoveAndSlide();
        EnforceSlideAntiClip();
    }

    /*
     * Cancels a slide if the player wedges against a ceiling or structure wall, and clamps
     * the player above terrain height to prevent clipping through steep slopes.
     */
    private void EnforceSlideAntiClip()
    {
        if (_isSliding)
        {
            int count = GetSlideCollisionCount();
            for (int i = 0; i < count; i++)
            {
                KinematicCollision3D col = GetSlideCollision(i);
                Vector3 n = col.GetNormal();
                bool wedged = n.Y < -0.25f || (Mathf.Abs(n.Y) < 0.45f && col.GetCollider() is Node cn && cn.HasMeta(MetaStructureId));
                if (wedged)
                {
                    _isSliding = false;
                    _isCrouching = true;
                    Velocity = new Vector3(Velocity.X * 0.15f, Mathf.Max(0.0f, Velocity.Y), Velocity.Z * 0.15f);
                    break;
                }
            }
        }

        if (!_isNoclip && _terrain != null)
        {
            float groundY = _terrain.SampleHeightAtWorld(GlobalPosition.X, GlobalPosition.Z);
            if (GlobalPosition.Y < groundY - 0.12f)
            {
                GlobalPosition = new Vector3(GlobalPosition.X, groundY + 0.05f, GlobalPosition.Z);
                if (Velocity.Y < 0.0f) Velocity = new Vector3(Velocity.X, 0.0f, Velocity.Z);
            }
        }
    }

    /*
     * Raycasts straight down from the player's feet to detect conveyor belts (spline or straight)
     * and returns the horizontal carry velocity vector in m/s.
     */
    private Vector3 GetFloorBeltPush()
    {
        Vector3 origin = GlobalPosition + Vector3.Up * 0.25f;
        Vector3 end = GlobalPosition + Vector3.Down * 0.55f;
        var query = PrepareSelfRay(origin, end);

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0 && hit[KeyCollider].AsGodotObject() is Node node)
        {
            if (node.HasMeta(MetaBeltSplineId) && _simRunner != null)
            {
                int beltId = node.GetMeta(MetaBeltSplineId).AsInt32();
                if (_simRunner.World.SplineBelts.TryGetValue(beltId, out SplineBelt? belt))
                {
                    Vector3 tan = SampleNearestSplineTangent(belt.Spline, GlobalPosition);
                    return tan * BeltCarrySpeed;
                }
            }
            if (node.HasMeta(MetaBeltDir))
            {
                return node.GetMeta(MetaBeltDir).AsVector3() * BeltCarrySpeed;
            }
        }

        return Vector3.Zero;
    }

    /*
     * Samples 21 evenly spaced points along a CubicHermiteSpline and returns the normalized
     * horizontal tangent nearest to worldPos for curved conveyor belt carry.
     */
    private static Vector3 SampleNearestSplineTangent(CubicHermiteSpline spline, Vector3 worldPos)
    {
        const int checks = 20;
        float bestDistSq = float.MaxValue;
        SplineSample best = spline.EvaluateAtT(0.5f);

        for (int i = 0; i <= checks; i++)
        {
            SplineSample s = spline.EvaluateAtT(i / (float)checks);
            float dx = s.X - worldPos.X;
            float dz = s.Z - worldPos.Z;
            float dSq = dx * dx + dz * dz;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = s;
            }
        }

        Vector3 dir = new(best.Tx, 0.0f, best.Tz);
        return dir.LengthSquared() > 0.001f ? dir.Normalized() : Vector3.Forward;
    }

    /*
     * Reads WASD (rebound via KeybindConfig) and transforms the normalized 2D input into
     * world-space horizontal movement direction relative to the player's yaw.
     */
    private Vector3 GetWishDirection()
    {
        if (Craftory.UI.UiMenuStack.TextInputActive) return Vector3.Zero;
        Vector2 inputDir = Vector2.Zero;
        if (KeybindConfig.IsActionPressed(GameAction.MoveForward)) inputDir.Y -= 1.0f;
        if (KeybindConfig.IsActionPressed(GameAction.MoveBack)) inputDir.Y += 1.0f;
        if (KeybindConfig.IsActionPressed(GameAction.MoveLeft)) inputDir.X -= 1.0f;
        if (KeybindConfig.IsActionPressed(GameAction.MoveRight)) inputDir.X += 1.0f;

        if (inputDir.LengthSquared() > 0.001f)
        {
            inputDir = inputDir.Normalized();
        }

        return (Transform.Basis * new Vector3(inputDir.X, 0.0f, inputDir.Y)).Normalized();
    }

    /*
     * Deducts stamina and resets the regeneration delay timer.
     */
    private void ConsumeStamina(float amount)
    {
        Stamina = Mathf.Max(0.0f, Stamina - amount);
        _staminaRegenTimer = StaminaRegenDelay;
    }

    /*
     * Counts down _staminaRegenTimer and restores stamina at StaminaRegenRate when not draining.
     */
    private void UpdateStaminaRegen(float dt, bool draining)
    {
        if (draining) return;

        if (_staminaRegenTimer > 0.0f)
        {
            _staminaRegenTimer -= dt;
            return;
        }

        Stamina = Mathf.Min(MaxStamina, Stamina + StaminaRegenRate * dt);
    }

    /*
     * Placeholder for ocean fog intensity (currently kept at zero).
     */
    private void UpdateOceanFogHazard()
    {
        OceanFogIntensity = 0.0f;
    }

    /*
     * Accumulates thermal exposure in harsh Volcanic/SaltFlats (positive) or Mountain (negative)
     * biomes scaled by progression-era suit mitigation, dealing 6 HP damage every 1.5s at max exposure.
     */
    private void UpdateBiomeHazard(float dt)
    {
        if (_terrain?.Generator == null) return;

        BiomeSample sample = _terrain.Generator.SampleBiome(GlobalPosition.X, GlobalPosition.Z);
        int era = _simRunner?.World.Progression.CurrentEra ?? 0;
        float mitigation = era switch
        {
            0 => 1.0f,
            1 => 0.78f,
            2 => 0.56f,
            3 => 0.34f,
            _ => 0.18f
        };

        bool isHot = (sample.Biome == TerrainBiome.Volcanic || sample.Biome == TerrainBiome.SaltFlats) && sample.Harshness > 0.15f;
        bool isCold = sample.Biome == TerrainBiome.Mountains && sample.Harshness > 0.15f;

        if (isHot)
        {
            if (IsInWater && _biomeHazardExposure > 0.25f)
            {
                _biomeHazardExposure = Mathf.Max(0.25f, _biomeHazardExposure - 0.35f * dt);
            }
            else if (!IsInWater || _biomeHazardExposure < 0.25f)
            {
                float rate = (0.045f + sample.Harshness * 0.075f) * mitigation;
                float cap = IsInWater ? 0.25f : 1.0f;
                _biomeHazardExposure = Mathf.Min(cap, _biomeHazardExposure + rate * dt);
            }
        }
        else if (isCold)
        {
            float rate = (0.045f + sample.Harshness * 0.075f) * mitigation;
            if (IsInWater) rate *= 2.4f;
            if (_biomeHazardExposure > 0.0f) rate *= 1.35f;
            _biomeHazardExposure = Mathf.Max(-1.0f, _biomeHazardExposure - rate * dt);
        }
        else
        {
            float coolStep = (IsInWater ? 0.40f : 0.24f) * dt;
            if (_biomeHazardExposure > 0.0f) _biomeHazardExposure = Mathf.Max(0.0f, _biomeHazardExposure - coolStep);
            else if (_biomeHazardExposure < 0.0f) _biomeHazardExposure = Mathf.Min(0.0f, _biomeHazardExposure + coolStep);
        }

        if (_biomeHazardExposure < -0.01f) ActiveBiomeHazard = TerrainBiome.Mountains;
        else if (_biomeHazardExposure > 0.01f) ActiveBiomeHazard = sample.Biome == TerrainBiome.SaltFlats ? TerrainBiome.SaltFlats : TerrainBiome.Volcanic;
        else ActiveBiomeHazard = TerrainBiome.Plains;

        if (Mathf.Abs(_biomeHazardExposure) >= 0.999f)
        {
            _biomeHazardDamageTimer += dt;
            if (_biomeHazardDamageTimer >= 1.5f)
            {
                _biomeHazardDamageTimer = 0.0f;
                TakeDamage(6.0f);
            }
        }
        else
        {
            _biomeHazardDamageTimer = 0.0f;
        }
    }

}
