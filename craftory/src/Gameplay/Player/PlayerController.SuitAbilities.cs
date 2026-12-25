using System;
using System.Collections.Generic;
using Craftory.Audio;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

/*
 * PlayerController.SuitAbilities.cs
 * Handles Era 0-4 suit traversal abilities (steam vent boost, wall-running, grapple hook,
 * optical laser-beam surfing, refraction blink, momentum-preserving portal gates) and debug noclip.
 */
public partial class PlayerController
{
    /*
     * Queries ProgressionState in SimulationRunner to check whether a suit traversal upgrade is unlocked.
     */
    private bool HasSuitUpgrade(string id) => _simRunner != null && _simRunner.World.Progression.HasSuitUpgrade(id);

    /*
     * Era 1 SteamVentBoost: launches the player upward (16.5 m/s) and refreshes air jumps
     * when passing through the exhaust plume above any working boiler, bloomery, smelter, or turbine.
     */
    private void CheckSteamVentBoost()
    {
        if (_steamBoostCooldown > 0.0f || _simRunner == null || !HasSuitUpgrade("SteamVentBoost")) return;

        foreach (FactoryMachine m in _simRunner.World.Machines.Values)
        {
            if (m.State != MachineState.Working) continue;
            float ventY = m.Kind switch
            {
                MachineKind.WaterBoiler => m.WorldY + 6.32f,
                MachineKind.ManualBloomery => m.WorldY + 4.95f,
                MachineKind.Smelter => m.WorldY + 8.20f,
                MachineKind.SteamTurbine => m.WorldY + 5.25f,
                _ => -9999.0f
            };
            if (ventY < -5000.0f) continue;

            float dx = GlobalPosition.X - m.WorldX;
            float dz = GlobalPosition.Z - m.WorldZ;
            float dy = GlobalPosition.Y - ventY;
            if (dx * dx + dz * dz <= 3.2f * 3.2f && dy >= -1.2f && dy <= 4.2f)
            {
                Velocity = new Vector3(Velocity.X, Mathf.Max(Velocity.Y, 16.5f), Velocity.Z);
                _jumpsRemaining = MaxJumps;
                _steamBoostCooldown = 0.45f;
                IndustrialAudioManager.PlaySteamBoost();
                return;
            }
        }
    }

    /*
     * Era 2 WallRun (+ MagBoots vertical climb on metal structures): raycasts left/right while
     * airborne to detect near-vertical walls (|normal.Y| < 0.35), steering along the wall tangent.
     */
    private void UpdateWallRun(float dt, bool onFloor, Vector3 wishDir, ref Vector3 vel, ref Vector3 horizVel)
    {
        if (onFloor || IsInWater || !HasSuitUpgrade("WallRun") || wishDir.LengthSquared() < 0.05f)
        {
            _isWallRunning = false;
            return;
        }

        Vector3 right = Transform.Basis.X;
        Vector3 origin = GlobalPosition + Vector3.Up * 0.95f;
        var space = GetWorld3D().DirectSpaceState;

        bool hitWall = false;
        Vector3 wallNormal = Vector3.Zero;
        int side = 0;
        bool isMetalStructure = false;

        for (int s = -1; s <= 1; s += 2)
        {
            var q = PrepareSelfRay(origin, origin + right * (s * 0.98f));
            var hit = space.IntersectRay(q);
            if (hit.Count > 0)
            {
                Vector3 n = hit[KeyNormal].AsVector3();
                if (Mathf.Abs(n.Y) < 0.35f)
                {
                    hitWall = true;
                    wallNormal = n.Normalized();
                    side = s;
                    if (hit[KeyCollider].Obj is Node cn && cn.HasMeta(MetaStructureId)) isMetalStructure = true;
                    break;
                }
            }
        }

        if (!hitWall)
        {
            _isWallRunning = false;
            return;
        }

        _isWallRunning = true;
        _wallRunNormal = wallNormal;
        _wallRunSide = side;
        _jumpsRemaining = MaxJumps;

        // Project horizontal velocity onto the wall tangent aligned with wishDir and counter gravity.
        Vector3 tangent = wallNormal.Cross(Vector3.Up).Normalized();
        if (tangent.Dot(wishDir) < 0.0f) tangent = -tangent;
        Vector3 wishNorm = wishDir.Normalized();
        // Avoid triggering wall-run lean when pressing straight into or walking through a wall.
        if (Mathf.Abs(tangent.Dot(wishNorm)) < 0.38f || wishNorm.Dot(-wallNormal) > 0.85f || horizVel.Length() < 2.2f)
        {
            _isWallRunning = false;
            return;
        }
        float runSpeed = Mathf.Max(horizVel.Length(), SprintSpeed * 1.15f);
        horizVel = horizVel.Lerp(tangent * runSpeed, Mathf.Clamp(dt * 12.0f, 0.0f, 1.0f));

        if (isMetalStructure && HasSuitUpgrade("MagBoots"))
        {
            vel.Y = Mathf.Lerp(vel.Y, 4.6f, Mathf.Clamp(dt * 8.0f, 0.0f, 1.0f));
        }
        else
        {
            vel.Y = Mathf.Max(vel.Y, 0.25f);
        }
    }

    /*
     * Triggered on RMB outside build mode: prioritizes Era 3 LaserSurf onto a nearby active optical
     * beam, otherwise fires the Era 2 GrappleHook (with magnetic snap to PowerPylon tops within 38m).
     */
    private void TryStartGrappleOrLaserSurf()
    {
        if (HasSuitUpgrade("LaserSurf"))
        {
            FactoryVisualManager? visuals = GetFactoryVisuals();
            if (visuals != null && visuals.TryFindNearestActiveLaserBeam(GlobalPosition + Vector3.Up, 5.5f, out Vector3 a, out Vector3 b))
            {
                Vector3 look = -_camera.GlobalTransform.Basis.Z;
                Vector3 ab = (b - a).Normalized();
                bool towardB = ab.Dot(look) >= 0.0f;
                _laserSurfDir = towardB ? ab : -ab;
                _laserSurfTarget = towardB ? b : a;
                _isLaserSurfing = true;
                _isWallRunning = false;
                _jumpsRemaining = MaxJumps;
                IndustrialAudioManager.PlaySteamBoost();
                return;
            }
        }

        if (!HasSuitUpgrade("GrappleHook")) return;

        Vector3 origin = _camera.GlobalPosition;
        Vector3 dir = -_camera.GlobalTransform.Basis.Z;
        Vector3 end = origin + dir * 38.0f;

        // Aim-assist cone: prefer snapping onto a PowerPylon insulator top (y+6.8) within 3.5m of the look ray.
        if (_simRunner != null)
        {
            float bestDist = 38.0f;
            Vector3? pylonSnap = null;
            foreach (FactoryMachine m in _simRunner.World.Machines.Values)
            {
                if (m.Kind != MachineKind.PowerPylon) continue;
                Vector3 anchor = new(m.WorldX, m.WorldY + 6.8f, m.WorldZ);
                Vector3 toP = anchor - origin;
                float proj = toP.Dot(dir);
                if (proj < 3.0f || proj > bestDist) continue;
                float perpSq = (toP - dir * proj).LengthSquared();
                if (perpSq <= 3.5f * 3.5f)
                {
                    bestDist = proj;
                    pylonSnap = anchor;
                }
            }
            if (pylonSnap.HasValue)
            {
                StartGrapple(pylonSnap.Value);
                return;
            }
        }

        var q = PrepareSelfRay(origin, end);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count > 0)
        {
            StartGrapple(hit[KeyPosition].AsVector3());
        }
    }

    /*
     * Enters grapple swing/pull state toward anchor, resets air jumps, and renders the cable mesh.
     */
    private void StartGrapple(Vector3 anchor)
    {
        _isGrappling = true;
        _isWallRunning = false;
        _isSliding = false;
        _grappleAnchor = anchor;
        _jumpsRemaining = MaxJumps;
        IndustrialAudioManager.PlayPlaceClank();
        UpdateGrappleCableVisual();
    }

    /*
     * Ends grappling, hides the cable mesh, and optionally gives an upward launch boost.
     */
    private void StopGrapple(bool launch)
    {
        _isGrappling = false;
        if (_grappleCableMesh != null) _grappleCableMesh.Visible = false;
        if (launch)
        {
            Velocity = new Vector3(Velocity.X, Mathf.Max(Velocity.Y, JumpVelocity * 1.15f), Velocity.Z);
            _footsteps.PlayDoubleJump();
        }
    }

    /*
     * Pulls the player toward _grappleAnchor at 24 m/s until within 2.4m or jump-cancelled.
     */
    private void ProcessGrapple(float dt)
    {
        if (_jumpQueued)
        {
            _jumpQueued = false;
            StopGrapple(launch: true);
            return;
        }

        Vector3 toAnchor = _grappleAnchor - (GlobalPosition + Vector3.Up * 1.0f);
        float dist = toAnchor.Length();
        if (dist <= 2.4f)
        {
            StopGrapple(launch: true);
            return;
        }

        Velocity = Velocity.Lerp((toAnchor / dist) * 24.0f, Mathf.Clamp(dt * 10.0f, 0.0f, 1.0f));
        MoveAndSlide();
        UpdateGrappleCableVisual();
    }

    /*
     * Lazily spawns and orients the glowing cylinder mesh connecting the player's chest to _grappleAnchor.
     */
    private void UpdateGrappleCableVisual()
    {
        if (_grappleCableMesh == null)
        {
            _grappleCableMesh = new MeshInstance3D
            {
                Name = "GrappleCable",
                Mesh = new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.045f, Height = 1.0f, RadialSegments = 6 },
                MaterialOverride = Craftory.Rendering.Structures.MeshBuilderUtil.CreateEmissiveMaterial(new Color(0.84f, 0.56f, 0.24f), 1.4f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            GetParent().AddChild(_grappleCableMesh);
        }

        Vector3 from = GlobalPosition + Vector3.Up * 1.05f;
        Vector3 diff = _grappleAnchor - from;
        float len = diff.Length();
        if (len < 0.1f)
        {
            _grappleCableMesh.Visible = false;
            return;
        }
        Vector3 up = diff / len;
        Vector3 refAxis = Mathf.Abs(up.Y) > 0.95f ? Vector3.Right : Vector3.Up;
        Vector3 right = refAxis.Cross(up).Normalized();
        Vector3 fwd = up.Cross(right).Normalized();
        _grappleCableMesh.GlobalTransform = new Transform3D(new Basis(right, up * len, fwd), (from + _grappleAnchor) * 0.5f);
        _grappleCableMesh.Visible = true;
    }

    /*
     * Rides an active optical laser beam at 28 m/s until reaching the endpoint or jumping off.
     */
    private void ProcessLaserSurf(float dt)
    {
        if (_jumpQueued)
        {
            _jumpQueued = false;
            _isLaserSurfing = false;
            Velocity = _laserSurfDir * 18.0f + Vector3.Up * JumpVelocity;
            _footsteps.PlayDoubleJump();
            return;
        }

        Vector3 toTarget = _laserSurfTarget - (GlobalPosition + Vector3.Up);
        if (toTarget.LengthSquared() <= 3.5f * 3.5f || toTarget.Dot(_laserSurfDir) <= 0.0f)
        {
            _isLaserSurfing = false;
            Velocity = _laserSurfDir * 14.0f + Vector3.Up * 6.0f;
            return;
        }

        Velocity = _laserSurfDir * 28.0f;
        MoveAndSlide();
    }

    /*
     * Era 3 RefractionBlink: teleports up to 6.5m along dir using TestMove to avoid clipping walls,
     * clamping above terrain height. Called during TryStartRoll.
     */
    private void PerformRefractionBlink(Vector3 dir)
    {
        Vector3 step = dir * 6.5f;
        var col = new KinematicCollision3D();
        if (TestMove(GlobalTransform, step, col))
        {
            Vector3 safe = col.GetTravel();
            if (safe.LengthSquared() > 0.5f) GlobalPosition += safe * 0.85f;
        }
        else
        {
            GlobalPosition += step;
        }

        if (_terrain != null)
        {
            float gy = _terrain.SampleHeightAtWorld(GlobalPosition.X, GlobalPosition.Z);
            if (GlobalPosition.Y < gy + 0.05f) GlobalPosition = new Vector3(GlobalPosition.X, gy + 0.15f, GlobalPosition.Z);
        }
        IndustrialAudioManager.PlaySteamBoost();
    }

    /*
     * Era 4 PortalGun: teleports the player between any two powered PortalGate machines while
     * rotating their velocity vector from entry-gate local space into exit-gate world space.
     */
    private void CheckPortalGateTransfer()
    {
        if (_portalCooldown > 0.0f || _simRunner == null || !HasSuitUpgrade("PortalGun")) return;

        FactoryMachine? entry = null;
        FactoryMachine? exit = null;

        foreach (FactoryMachine m in _simRunner.World.Machines.Values)
        {
            if (m.Kind != MachineKind.PortalGate || !m.IsPowered) continue;
            Vector3 gateCenter = new(m.WorldX, m.WorldY + 2.8f, m.WorldZ);
            if (entry == null && GlobalPosition.DistanceSquaredTo(gateCenter) <= 2.2f * 2.2f)
            {
                entry = m;
            }
        }

        if (entry == null) return;

        foreach (FactoryMachine m in _simRunner.World.Machines.Values)
        {
            if (m.Kind != MachineKind.PortalGate || !m.IsPowered || m.StructureId == entry.StructureId) continue;
            exit = m;
            break;
        }

        if (exit == null) return;

        // Preserve momentum magnitude/direction relative to gate orientation, enforcing >= 10 m/s exit push.
        float entryYaw = entry.YawSteps * Mathf.Pi * 0.5f;
        float exitYaw = exit.YawSteps * Mathf.Pi * 0.5f;
        Basis entryBasis = Basis.FromEuler(new Vector3(0.0f, entryYaw, 0.0f));
        Basis exitBasis = Basis.FromEuler(new Vector3(0.0f, exitYaw, 0.0f));

        Vector3 localVel = entryBasis.Inverse() * Velocity;
        Vector3 exitVel = exitBasis * localVel;
        Vector3 exitFwd = -exitBasis.Z;
        if (exitVel.Length() < 8.0f) exitVel = exitFwd * 10.0f;

        Vector3 exitPos = new Vector3(exit.WorldX, exit.WorldY + 0.6f, exit.WorldZ) + exitFwd * 2.6f;
        if (_terrain != null)
        {
            float gy = _terrain.SampleHeightAtWorld(exitPos.X, exitPos.Z);
            if (exitPos.Y < gy + 0.25f) exitPos.Y = gy + 0.35f;
        }

        GlobalPosition = exitPos;
        Velocity = exitVel;
        _portalCooldown = 0.40f;
        _jumpsRemaining = MaxJumps;
        IndustrialAudioManager.PlaySteamBoost();
    }

    /*
     * Free-flying 3D camera-relative movement used when debug noclip mode is active.
     */
    private void ProcessNoclip(float dt)
    {
        Vector3 forward = -_camera.GlobalTransform.Basis.Z;
        Vector3 right = _camera.GlobalTransform.Basis.X;

        Vector3 move = Vector3.Zero;
        if (KeybindConfig.IsActionPressed(GameAction.MoveForward)) move += forward;
        if (KeybindConfig.IsActionPressed(GameAction.MoveBack)) move -= forward;
        if (KeybindConfig.IsActionPressed(GameAction.MoveRight)) move += right;
        if (KeybindConfig.IsActionPressed(GameAction.MoveLeft)) move -= right;
        if (KeybindConfig.IsActionPressed(GameAction.Jump)) move += Vector3.Up;
        if (KeybindConfig.IsActionPressed(GameAction.CrouchSlide)) move -= Vector3.Up;

        if (move.LengthSquared() > 0.001f)
        {
            move = move.Normalized();
        }

        float speed = KeybindConfig.IsActionPressed(GameAction.SprintRoll) ? NoclipSprintSpeed : NoclipSpeed;
        Velocity = move * speed;
        GlobalPosition += Velocity * dt;
        _jumpQueued = false;
    }

}
