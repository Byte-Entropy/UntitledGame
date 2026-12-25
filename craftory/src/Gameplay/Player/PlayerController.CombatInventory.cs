using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

/*
 * PlayerController.CombatInventory.cs
 * Handles look-ray telemetry, item inventory & hotbar, food healing, mining/combat swings,
 * 1st/3rd-person camera & cat model posture/animation, footsteps, and collider/rig construction.
 */
public partial class PlayerController
{
    /*
     * Updates speed/acceleration HUD telemetry, samples current biome, and casts a 120m center-screen
     * ray to populate LookHitPosition, HoveredDeposit, and HoveredBeltLeverId within MineReach.
     */
    private void UpdateTelemetry(float dt)
    {
        CurrentSpeed = Velocity.Length();
        HorizontalSpeed = new Vector2(Velocity.X, Velocity.Z).Length();

        if (dt > 0.0001f)
        {
            float instantAccel = (Velocity - _prevVelocity).Length() / dt;
            CurrentAccel = Mathf.Lerp(CurrentAccel, instantAccel, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
        }
        _prevVelocity = Velocity;
        CurrentBiome = SampleCurrentBiome();

        Vector3 rayOrigin = _camera.GlobalPosition;
        Vector3 rayEnd = rayOrigin - _camera.GlobalTransform.Basis.Z * 120.0f;
        var query = PrepareSelfRay(rayOrigin, rayEnd);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        LookHitPosition = hit.Count > 0 ? hit[KeyPosition].AsVector3() : null;

        HoveredDeposit = null;
        HoveredBeltLeverId = -1;
        if (hit.Count > 0)
        {
            Vector3 hitPos = hit[KeyPosition].AsVector3();
            if (hitPos.DistanceTo(GlobalPosition + Vector3.Up * 1.0f) <= MineReach)
            {
                var colliderObj = hit[KeyCollider].AsGodotObject();
                if (colliderObj is Node colNode)
                {
                    if (colNode.HasMeta(MetaBeltLeverId))
                    {
                        HoveredBeltLeverId = colNode.GetMeta(MetaBeltLeverId).AsInt32();
                    }
                    else if (_terrain != null && colNode.HasMeta(MetaDepositId))
                    {
                        int depositId = colNode.GetMeta(MetaDepositId).AsInt32();
                        HoveredDeposit = _terrain.GetDepositById(depositId);
                    }
                }
            }
        }
    }

    /*
     * Switches the active hotbar tool slot (0-5), rebuilds the 3rd-person held tool model,
     * and broadcasts EquipmentChanged to the HUD.
     */
    private void SelectHotbarSlot(int slot)
    {
        if (slot < 0 || slot >= _hotbar.Length || slot == _selectedSlot) return;
        _selectedSlot = slot;
        RebuildVisualBody();
        EquipmentChanged?.Invoke(_selectedSlot, EquippedTool);
    }

    /*
     * Returns the current stack count of item in the player's inventory (0 if absent).
     */
    public int GetItemCount(ItemId item) => _itemInventory.GetValueOrDefault(item);

    /*
     * Adds an item stack to the player's inventory (mirroring ore counts for legacy HUD listeners)
     * and fires InventoryChanged so InventoryMenu and BuildController cost previews update.
     */
    public void AddItem(ItemId item, int amount)
    {
        if (item == ItemId.None || amount <= 0) return;
        _itemInventory[item] = _itemInventory.GetValueOrDefault(item) + amount;
        OreType asOre = ItemCatalog.ToOre(item);
        if (asOre != OreType.None)
        {
            _inventory[asOre] = _itemInventory[item];
        }
        InventoryChanged?.Invoke();
    }

    /*
     * Removes an exact quantity from the player's inventory if available; returns false without
     * mutating state if the player does not have enough.
     */
    public bool TryConsumeItem(ItemId item, int amount)
    {
        if (item == ItemId.None || amount <= 0) return false;
        int cur = _itemInventory.GetValueOrDefault(item);
        if (cur < amount) return false;
        int rem = cur - amount;
        if (rem == 0) _itemInventory.Remove(item);
        else _itemInventory[item] = rem;
        OreType asOre = ItemCatalog.ToOre(item);
        if (asOre != OreType.None)
        {
            if (rem == 0) _inventory.Remove(asOre);
            else _inventory[asOre] = rem;
        }
        InventoryChanged?.Invoke();
        return true;
    }

    /*
     * Replaces the entire inventory dictionary from a loaded save or new-game reset and emits InventoryChanged.
     * Called by SaveManager.
     */
    public void RestoreInventory(Dictionary<ItemId, int> items)
    {
        _inventory.Clear();
        _itemInventory.Clear();
        foreach (var kvp in items)
        {
            if (kvp.Key == ItemId.None || kvp.Value <= 0) continue;
            _itemInventory[kvp.Key] = kvp.Value;
            OreType asOre = ItemCatalog.ToOre(kvp.Key);
            if (asOre != OreType.None) _inventory[asOre] = kvp.Value;
        }
        InventoryChanged?.Invoke();
    }

    /*
     * Convenience wrapper that converts OreType to ItemId, adds it to inventory, and fires DepositMined.
     */
    public void AddOreToInventory(OreType ore, int amount)
    {
        if (ore == OreType.None || amount <= 0) return;
        ItemId item = ItemCatalog.FromOre(ore);
        AddItem(item, amount);
        DepositMined?.Invoke(ore, amount, _inventory.GetValueOrDefault(ore));
    }

    /*
     * Restores up to amount HP via PlayerFsm and returns the actual health gained.
     */
    public float Heal(float amount) => _fsm.Heal(amount);

    /*
     * Consumes one edible item (WildBerry +18 HP, RawMeat +35 HP), heals via PlayerFsm.Heal,
     * plays a UI click, and emits a StatusToast for InteractionHud.
     */
    public bool TryConsumeFood(ItemId item)
    {
        float heal = ItemCatalog.GetHealAmount(item);
        if (heal <= 0.0f) return false;
        if (GetItemCount(item) <= 0) return false;
        if (Health >= MaxHealth - 0.1f)
        {
            StatusToast?.Invoke("HEALTH ALREADY FULL");
            return false;
        }
        if (!TryConsumeItem(item, 1)) return false;
        float gained = Heal(heal);
        IndustrialAudioManager.PlayUiClick();
        StatusToast?.Invoke($"ATE {ItemCatalog.GetDisplayName(item).ToUpperInvariant()} (+{Mathf.RoundToInt(gained)} HP)");
        return true;
    }

    /*
     * Handles LMB mining/attacking when outside build & dismantle modes.
     * Priority: hovered mineral deposit -> combat hazard -> biome wildlife.
     * Triggers the 3rd-person right-arm swing animation via _swingAnimTimer.
     */
    private void TryMineHoveredDeposit()
    {
        if (_mineAttackCooldown > 0.0f) return;
        BuildController? builder = GetNodeOrNull<BuildController>("../BuildController");
        if (builder != null && (builder.IsBuildModeActive || builder.IsDismantleMode)) return;

        if (HoveredDeposit != null)
        {
            int gained = HoveredDeposit.Mine(1);
            if (gained <= 0) return;

            _mineAttackCooldown = 0.34f;
            _swingAnimTimer = SwingAnimDuration;
            ItemId item = ItemCatalog.FromOre(HoveredDeposit.Ore);
            AddItem(item, gained);

            _footsteps.PlayStep(TerrainBiome.Mountains, isLanding: true);
            DepositMined?.Invoke(HoveredDeposit.Ore, gained, _inventory.GetValueOrDefault(HoveredDeposit.Ore));
            return;
        }

        Camera3D cam = ActiveCamera;
        Vector3 origin = cam.GlobalPosition;
        Vector3 end = origin - cam.GlobalTransform.Basis.Z * 9.5f;
        var query = PrepareSelfRay(origin, end);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0 && hit[KeyCollider].AsGodotObject() is Node col)
        {
            if (col.HasMeta(MetaHazardId))
            {
                _mineAttackCooldown = 0.36f;
                _swingAnimTimer = SwingAnimDuration;
                int hid = col.GetMeta(MetaHazardId).AsInt32();
                HazardNodeSpawner? spawner = GetHazardSpawner();
                spawner?.HitHazard(hid);
                _footsteps.PlayStep(TerrainBiome.Mountains, isLanding: true);
            }
            else if (col.HasMeta(MetaWildlifeId))
            {
                _mineAttackCooldown = 0.38f;
                _swingAnimTimer = SwingAnimDuration;
                int wid = col.GetMeta(MetaWildlifeId).AsInt32();
                FactoryVisualManager? visuals = GetFactoryVisuals();
                visuals?.Wildlife?.HitWildlife(wid, 25.0f);
                IndustrialAudioManager.PlayAnimalHit();
            }
        }
    }

    /*
     * Smoothly interpolates 1st/3rd-person spring arm length, crouch/slide collider height and eye level,
     * visual body scale/roll spin, procedural cat animation, wall-run camera tilt, and damage screen shake.
     */
    private void UpdateCameraAndPosture(float dt)
    {
        float targetArm = _isThirdPerson ? ThirdPersonDistance : 0.0f;
        _currentArmLength = Mathf.Lerp(_currentArmLength, targetArm, Mathf.Clamp(dt * 12.0f, 0f, 1f));
        _springArm.SpringLength = _currentArmLength;

        bool lowPosture = _isCrouching || _isSliding || _fsm.IsRolling;
        float targetEyeY = lowPosture ? CrouchEyeHeight : StandEyeHeight;
        float targetShoulderX = _isThirdPerson ? 0.45f : 0.0f;

        if (_collider?.Shape is CapsuleShape3D cap)
        {
            float targetH = lowPosture ? 0.84f : 1.80f;
            float targetCy = lowPosture ? 0.42f : 0.90f;
            cap.Height = Mathf.Lerp(cap.Height, targetH, Mathf.Clamp(dt * 18.0f, 0f, 1f));
            Vector3 cpos = _collider.Position;
            cpos.Y = Mathf.Lerp(cpos.Y, targetCy, Mathf.Clamp(dt * 18.0f, 0f, 1f));
            _collider.Position = cpos;
        }

        _footsteps.SetSliding(_isSliding && IsOnFloor(), HorizontalSpeed / 14.0f);

        Vector3 pivotPos = _headPivot.Position;
        pivotPos.X = Mathf.Lerp(pivotPos.X, targetShoulderX, Mathf.Clamp(dt * 12.0f, 0f, 1f));
        pivotPos.Y = Mathf.Lerp(pivotPos.Y, targetEyeY, Mathf.Clamp(dt * 14.0f, 0f, 1f));
        _headPivot.Position = pivotPos;

        float targetScaleY = _isSliding || _fsm.IsRolling ? 0.55f : (_isCrouching ? 0.68f : 1.0f);
        Vector3 bodyScale = _visualBody.Scale;
        bodyScale.Y = Mathf.Lerp(bodyScale.Y, targetScaleY, Mathf.Clamp(dt * 14.0f, 0f, 1f));
        _visualBody.Scale = bodyScale;

        if (_fsm.IsRolling)
        {
            _visualBody.Rotation = new Vector3(-_fsm.RollProgress * Mathf.Tau, 0.0f, 0.0f);
        }
        else
        {
            _visualBody.Rotation = _visualBody.Rotation.Lerp(Vector3.Zero, Mathf.Clamp(dt * 16.0f, 0f, 1f));
        }

        float swingFrac = _swingAnimTimer > 0.0f ? 1.0f - (_swingAnimTimer / SwingAnimDuration) : 0.0f;
        PlayerModelFactory.AnimateCatModel(
            _visualBody,
            dt,
            HorizontalSpeed,
            IsOnFloor(),
            _isSliding,
            _isCrouching,
            _elapsedTime,
            Velocity.Y,
            _fsm.IsRolling,
            swingFrac,
            _isWallRunning);

        float targetWallTilt = (!_isNoclip && _isWallRunning && !IsOnFloor()) ? (-_wallRunSide * Mathf.DegToRad(12.0f)) : 0.0f;
        _wallRunTilt = Mathf.Lerp(_wallRunTilt, targetWallTilt, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));

        if (_shakeTimer > 0.0f)
        {
            _shakeTimer = Mathf.Max(0.0f, _shakeTimer - dt);
            float t = _shakeTimer / _shakeDuration;
            float amp = _shakeMagnitude * t;
            _camera.HOffset = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * amp;
            _camera.VOffset = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * amp;
            _camera.Rotation = new Vector3(0.0f, 0.0f, _wallRunTilt + (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * amp * 0.35f);
        }
        else
        {
            _camera.HOffset = 0.0f;
            _camera.VOffset = 0.0f;
            _camera.Rotation = new Vector3(0.0f, 0.0f, _wallRunTilt);
        }
    }

    /*
     * Instantiates and attaches the FootstepPlayer audio child node during _Ready.
     */
    private void BuildFootstepPlayer()
    {
        _footsteps = new FootstepPlayer { Name = "FootstepPlayer" };
        AddChild(_footsteps);
    }

    /*
     * Triggers landing thuds on floor impact and distance-based biome footsteps while walking/sprinting
     * (suppressed when sliding, rolling, or standing passively on a moving conveyor belt).
     */
    private void UpdateFootsteps(float dt, bool sprinting)
    {
        bool onFloor = IsOnFloor();

        if (onFloor && !_wasOnFloor)
        {
            _footsteps.PlayStep(SampleCurrentBiome(), isLanding: true);
            _stepDistanceAccum = 0.0f;
        }
        else if (onFloor && !_isSliding && !_fsm.IsRolling)
        {
            bool ridingPassive = _lastBeltPush.LengthSquared() > 0.01f && GetWishDirection().LengthSquared() < 0.01f;
            float horizSpeed = ridingPassive ? 0.0f : new Vector2(Velocity.X - _lastBeltPush.X, Velocity.Z - _lastBeltPush.Z).Length();
            if (horizSpeed > 0.4f)
            {
                _stepDistanceAccum += horizSpeed * dt;
                float stepDist = sprinting ? SprintStepDistance : WalkStepDistance;
                if (_stepDistanceAccum >= stepDist)
                {
                    _stepDistanceAccum -= stepDist;
                    _footsteps.PlayStep(SampleCurrentBiome());
                }
            }
            else
            {
                _stepDistanceAccum = 0.0f;
            }
        }

        _wasOnFloor = onFloor;
    }

    /*
     * Samples the terrain biome under the player's current world (X, Z) coordinates.
     */
    private TerrainBiome SampleCurrentBiome()
    {
        if (_terrain?.Generator == null) return TerrainBiome.Plains;
        return _terrain.SampleBiomeAtWorld(GlobalPosition.X, GlobalPosition.Z);
    }

    /*
     * Shows the 3D cat engineer mesh only in third-person mode so it doesn't obstruct the 1st-person camera.
     */
    private void UpdateBodyVisibility()
    {
        if (_visualBody != null)
        {
            _visualBody.Visible = _isThirdPerson;
        }
    }

    /*
     * Finds or creates the player's CapsuleShape3D physics collider (radius 0.35m, standing height 1.8m).
     */
    private void EnsureCollider()
    {
        var existing = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        if (existing != null)
        {
            _collider = existing;
            return;
        }

        _collider = new CollisionShape3D
        {
            Name = "CollisionShape3D",
            Position = new Vector3(0.0f, 0.9f, 0.0f),
            Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f }
        };
        AddChild(_collider);
    }

    /*
     * Builds the HeadPivot -> SpringArm3D -> Camera3D hierarchy with self-collision exclusion.
     */
    private void BuildCameraRig()
    {
        _headPivot = new Node3D
        {
            Name = "HeadPivot",
            Position = new Vector3(0.0f, StandEyeHeight, 0.0f)
        };
        AddChild(_headPivot);

        _springArm = new SpringArm3D
        {
            Name = "SpringArm3D",
            SpringLength = _currentArmLength,
            Margin = 0.25f
        };
        _springArm.AddExcludedObject(GetRid());
        _headPivot.AddChild(_springArm);

        _camera = new Camera3D
        {
            Name = "Camera3D",
            Fov = 75.0f,
            Current = true
        };
        _springArm.AddChild(_camera);
    }

    /*
     * Creates the VisualBody container node and populates it via RebuildVisualBody.
     */
    private void BuildLowPolyPillBody()
    {
        _visualBody = new Node3D { Name = "VisualBody" };
        AddChild(_visualBody);
        RebuildVisualBody();
    }

    /*
     * Frees existing child meshes under _visualBody and constructs a fresh cat model reflecting
     * the currently equipped tool and PlayerAppearance customization.
     */
    private void RebuildVisualBody()
    {
        if (_visualBody == null) return;

        foreach (Node child in _visualBody.GetChildren())
        {
            child.QueueFree();
        }

        Node3D model = PlayerModelFactory.BuildPlayerModel(EquippedTool, CharacterMaterial, Appearance);
        _visualBody.AddChild(model);
    }
}
