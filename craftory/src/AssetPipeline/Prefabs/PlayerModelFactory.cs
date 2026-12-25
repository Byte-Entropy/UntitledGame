using System;
using System.Runtime.CompilerServices;
using Craftory.Rendering.Structures;
using Craftory.Simulation;
using Godot;

namespace Craftory.Rendering;

/*
 * Procedural builder and procedural pose animator for the modular low-poly Cat Engineer player model.
 * Supports live PlayerAppearance customization (fur, hat style/color, eyes, safety vest),
 * held tools (Chisel/Mallet), and inverted-hull outlines via object_outline.gdshader.
 */
public static class PlayerModelFactory
{
    private static readonly Color[] FurPalette =
    {
        new(0.92f, 0.91f, 0.88f),
        new(0.86f, 0.52f, 0.22f),
        new(0.24f, 0.26f, 0.29f),
        new(0.88f, 0.80f, 0.66f),
        new(0.46f, 0.54f, 0.62f),
        new(0.76f, 0.36f, 0.18f)
    };

    private static readonly Color[] HatPalette =
    {
        new(0.92f, 0.44f, 0.12f),
        new(0.92f, 0.76f, 0.16f),
        new(0.26f, 0.64f, 0.66f),
        new(0.74f, 0.20f, 0.18f),
        new(0.62f, 0.66f, 0.68f)
    };

    private static readonly Color[] EyePalette =
    {
        new(0.07f, 0.07f, 0.08f),
        new(0.18f, 0.66f, 0.34f),
        new(0.86f, 0.60f, 0.14f),
        new(0.22f, 0.76f, 0.84f)
    };

    /*
     * Builds the articulated Cat Engineer Node3D hierarchy (torso, head, hat, limbs,
     * 3-segment tail, and equipped tool) styled according to appearance.
     */
    public static Node3D BuildPlayerModel(ToolType equippedTool, Material? material, PlayerAppearance? appearance = null)
    {
        PlayerAppearance app = appearance ?? new PlayerAppearance();
        var root = new Node3D { Name = "PlayerModelRoot" };
        Material baseMat = CreateOutlinedCatMaterial(material);

        Color fur = FurPalette[Math.Clamp(app.FurColorIndex, 0, FurPalette.Length - 1)];
        Color furShade = fur * 0.84f;
        Color earInner = new(0.86f, 0.56f, 0.58f);
        Color hatCol = HatPalette[Math.Clamp(app.HatColorIndex, 0, HatPalette.Length - 1)];
        Color hatRib = hatCol * 1.15f;
        Color eyeCol = EyePalette[Math.Clamp(app.EyeColorIndex, 0, EyePalette.Length - 1)];

        var torsoPivot = new Node3D { Name = "TorsoPivot", Position = new Vector3(0.0f, 0.52f, 0.0f) };
        root.AddChild(torsoPivot);

        var torsoSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(torsoSt, new Vector3(0.0f, 0.0f, 0.0f), 0.56f, 0.24f, 0.21f, 6, fur);
        if (app.HasSafetyVest)
        {
            MeshBuilderUtil.AddFrustumY(torsoSt, new Vector3(0.0f, 0.08f, 0.0f), 0.38f, 0.26f, 0.23f, 6, new Color(0.88f, 0.42f, 0.10f));
            MeshBuilderUtil.AddFrustumY(torsoSt, new Vector3(0.0f, 0.14f, 0.0f), 0.07f, 0.268f, 0.262f, 6, new Color(0.92f, 0.94f, 0.45f));
            MeshBuilderUtil.AddFrustumY(torsoSt, new Vector3(0.0f, 0.30f, 0.0f), 0.07f, 0.252f, 0.246f, 6, new Color(0.92f, 0.94f, 0.45f));
        }
        torsoPivot.AddChild(new MeshInstance3D { Name = "TorsoMesh", Mesh = torsoSt.Commit(), MaterialOverride = baseMat });

        var headPivot = new Node3D { Name = "HeadPivot", Position = new Vector3(0.0f, 0.62f, 0.0f) };
        torsoPivot.AddChild(headPivot);

        var headSt = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(headSt, new Vector3(0.0f, 0.20f, 0.0f), new Vector3(0.56f, 0.40f, 0.44f), fur);
        MeshBuilderUtil.AddBox(headSt, new Vector3(0.0f, 0.17f, -0.24f), new Vector3(0.24f, 0.14f, 0.16f), fur * 1.03f);
        MeshBuilderUtil.AddBox(headSt, new Vector3(0.0f, 0.155f, -0.31f), new Vector3(0.16f, 0.11f, 0.10f), fur * 1.06f);
        MeshBuilderUtil.AddBox(headSt, new Vector3(-0.065f, 0.135f, -0.325f), new Vector3(0.075f, 0.065f, 0.065f), fur * 1.08f);
        MeshBuilderUtil.AddBox(headSt, new Vector3(0.065f, 0.135f, -0.325f), new Vector3(0.075f, 0.065f, 0.065f), fur * 1.08f);
        MeshBuilderUtil.AddBox(headSt, new Vector3(0.0f, 0.10f, -0.265f), new Vector3(0.13f, 0.055f, 0.11f), furShade);

        AddCheekTuft(headSt, 1.0f, fur, furShade);
        AddCheekTuft(headSt, -1.0f, fur, furShade);

        AddCatEar(headSt, -0.22f, fur, earInner);
        AddCatEar(headSt, 0.22f, fur, earInner);

        MeshBuilderUtil.AddBox(headSt, new Vector3(-0.14f, 0.22f, -0.225f), new Vector3(0.095f, 0.105f, 0.03f), eyeCol);
        MeshBuilderUtil.AddBox(headSt, new Vector3(0.14f, 0.22f, -0.225f), new Vector3(0.095f, 0.105f, 0.03f), eyeCol);
        MeshBuilderUtil.AddBox(headSt, new Vector3(-0.125f, 0.245f, -0.242f), new Vector3(0.028f, 0.028f, 0.012f), Colors.White);
        MeshBuilderUtil.AddBox(headSt, new Vector3(0.155f, 0.245f, -0.242f), new Vector3(0.028f, 0.028f, 0.012f), Colors.White);
        MeshBuilderUtil.AddBox(headSt, new Vector3(0.0f, 0.185f, -0.362f), new Vector3(0.062f, 0.044f, 0.032f), new Color(0.88f, 0.44f, 0.50f));
        MeshBuilderUtil.AddBox(headSt, new Vector3(0.0f, 0.132f, -0.358f), new Vector3(0.042f, 0.016f, 0.014f), new Color(0.22f, 0.16f, 0.18f));

        headPivot.AddChild(new MeshInstance3D { Name = "HeadMesh", Mesh = headSt.Commit(), MaterialOverride = baseMat });

        if (app.Hat == HatStyle.VorpAntennae)
        {
            var glorpMount = new Node3D { Name = "HardHatMount", Position = new Vector3(0.0f, 0.39f, 0.0f) };
            headPivot.AddChild(glorpMount);

            Color stalkCol = new(0.24f, 0.78f, 0.30f);
            Color tipCol = new(0.54f, 1.0f, 0.42f);
            var antSt = MeshBuilderUtil.BeginFlatMesh();
            // Alien headband collar
            MeshBuilderUtil.AddFrustumY(antSt, Vector3.Zero, 0.04f, 0.20f, 0.19f, 8, stalkCol * 0.8f);
            // Left and right slightly splayed antennae stalks
            MeshBuilderUtil.AddStrut(antSt, new Vector3(-0.10f, 0.02f, -0.02f), new Vector3(-0.22f, 0.36f, -0.06f), 0.024f, stalkCol);
            MeshBuilderUtil.AddStrut(antSt, new Vector3(0.10f, 0.02f, -0.02f), new Vector3(0.22f, 0.36f, -0.06f), 0.024f, stalkCol);
            glorpMount.AddChild(new MeshInstance3D { Name = "GlorpStalks", Mesh = antSt.Commit(), MaterialOverride = baseMat });

            var tipSt = MeshBuilderUtil.BeginFlatMesh();
            MeshBuilderUtil.AddFacetedCloud(tipSt, new Vector3(-0.22f, 0.38f, -0.06f), 0.068f, 71, tipCol);
            MeshBuilderUtil.AddFacetedCloud(tipSt, new Vector3(0.22f, 0.38f, -0.06f), 0.068f, 97, tipCol);
            var tipMat = MeshBuilderUtil.CreateEmissiveMaterial(tipCol, 1.6f);
            tipMat = OutlineUtil.WithOutline(tipMat, 0.016f, 45.0f) as StandardMaterial3D ?? tipMat;
            glorpMount.AddChild(new MeshInstance3D { Name = "GlorpTips", Mesh = tipSt.Commit(), MaterialOverride = tipMat });
        }
        else if (app.Hat != HatStyle.None)
        {
            var hatMount = new Node3D { Name = "HardHatMount", Position = new Vector3(0.0f, 0.37f, 0.0f) };
            headPivot.AddChild(hatMount);

            var hatSt = MeshBuilderUtil.BeginFlatMesh();
            MeshBuilderUtil.AddFrustumY(hatSt, Vector3.Zero, 0.24f, 0.22f, 0.13f, 7, hatCol);
            MeshBuilderUtil.AddBox(hatSt, new Vector3(0.0f, 0.13f, 0.0f), new Vector3(0.06f, 0.22f, 0.34f), hatRib);
            MeshBuilderUtil.AddBox(hatSt, new Vector3(-0.08f, 0.12f, 0.0f), new Vector3(0.035f, 0.19f, 0.30f), hatRib);
            MeshBuilderUtil.AddBox(hatSt, new Vector3(0.08f, 0.12f, 0.0f), new Vector3(0.035f, 0.19f, 0.30f), hatRib);
            MeshBuilderUtil.AddBox(hatSt, new Vector3(0.0f, 0.015f, -0.19f), new Vector3(0.34f, 0.035f, 0.20f), hatCol * 0.94f);

            if (app.Hat == HatStyle.HeadlampCap)
            {
                MeshBuilderUtil.AddBox(hatSt, new Vector3(0.0f, 0.08f, -0.22f), new Vector3(0.11f, 0.08f, 0.06f), new Color(0.22f, 0.24f, 0.26f));
                MeshBuilderUtil.AddBox(hatSt, new Vector3(0.0f, 0.08f, -0.255f), new Vector3(0.075f, 0.055f, 0.02f), new Color(1.0f, 0.92f, 0.48f));
            }
            else if (app.Hat == HatStyle.WelderVisor)
            {
                MeshBuilderUtil.AddBox(hatSt, new Vector3(0.0f, -0.09f, -0.245f), new Vector3(0.42f, 0.18f, 0.035f), new Color(0.12f, 0.16f, 0.18f));
                MeshBuilderUtil.AddBox(hatSt, new Vector3(0.0f, -0.09f, -0.266f), new Vector3(0.32f, 0.09f, 0.015f), new Color(0.24f, 0.56f, 0.58f));
            }

            hatMount.AddChild(new MeshInstance3D { Name = "HardHatMesh", Mesh = hatSt.Commit(), MaterialOverride = baseMat });
        }

        var leftArmPivot = new Node3D { Name = "LeftArmPivot", Position = new Vector3(-0.27f, 0.46f, 0.0f) };
        var rightArmPivot = new Node3D { Name = "RightArmPivot", Position = new Vector3(0.27f, 0.46f, 0.0f) };
        torsoPivot.AddChild(leftArmPivot);
        torsoPivot.AddChild(rightArmPivot);

        ArrayMesh armMesh = BuildLimbMesh(0.085f, 0.065f, 0.40f, furShade);
        leftArmPivot.AddChild(new MeshInstance3D { Name = "LeftArmMesh", Mesh = armMesh, Position = new Vector3(0.0f, -0.36f, 0.0f), MaterialOverride = baseMat });
        rightArmPivot.AddChild(new MeshInstance3D { Name = "RightArmMesh", Mesh = armMesh, Position = new Vector3(0.0f, -0.36f, 0.0f), MaterialOverride = baseMat });

        if (equippedTool == ToolType.Chisel)
        {
            rightArmPivot.AddChild(new MeshInstance3D
            {
                Name = "ChiselMesh",
                Mesh = BuildChiselMesh(),
                MaterialOverride = baseMat,
                Position = new Vector3(0.04f, -0.34f, -0.18f),
                RotationDegrees = new Vector3(-28.0f, 0.0f, -10.0f)
            });
        }
        else if (equippedTool == ToolType.Mallet)
        {
            rightArmPivot.AddChild(new MeshInstance3D
            {
                Name = "MalletMesh",
                Mesh = BuildMalletMesh(),
                MaterialOverride = baseMat,
                Position = new Vector3(0.04f, -0.34f, -0.20f),
                RotationDegrees = new Vector3(-24.0f, 0.0f, -12.0f)
            });
        }

        var leftLegPivot = new Node3D { Name = "LeftLegPivot", Position = new Vector3(-0.11f, 0.52f, 0.0f) };
        var rightLegPivot = new Node3D { Name = "RightLegPivot", Position = new Vector3(0.11f, 0.52f, 0.0f) };
        root.AddChild(leftLegPivot);
        root.AddChild(rightLegPivot);

        ArrayMesh legMesh = BuildLimbMesh(0.095f, 0.075f, 0.50f, furShade);
        leftLegPivot.AddChild(new MeshInstance3D { Name = "LeftLegMesh", Mesh = legMesh, Position = new Vector3(0.0f, -0.50f, 0.0f), MaterialOverride = baseMat });
        rightLegPivot.AddChild(new MeshInstance3D { Name = "RightLegMesh", Mesh = legMesh, Position = new Vector3(0.0f, -0.50f, 0.0f), MaterialOverride = baseMat });

        var tailBase = new Node3D { Name = "TailBasePivot", Position = new Vector3(0.0f, 0.08f, 0.20f), RotationDegrees = new Vector3(36.0f, 0.0f, 0.0f) };
        var tailMid = new Node3D { Name = "TailMidPivot", Position = new Vector3(0.0f, 0.0f, 0.34f), RotationDegrees = new Vector3(38.0f, 0.0f, 0.0f) };
        var tailTip = new Node3D { Name = "TailTipPivot", Position = new Vector3(0.0f, 0.0f, 0.30f), RotationDegrees = new Vector3(28.0f, 0.0f, 0.0f) };
        torsoPivot.AddChild(tailBase);
        tailBase.AddChild(tailMid);
        tailMid.AddChild(tailTip);

        tailBase.AddChild(new MeshInstance3D { Name = "TailSeg1", Mesh = BuildTailSegment(0.065f, 0.055f, 0.36f, fur), MaterialOverride = baseMat });
        tailMid.AddChild(new MeshInstance3D { Name = "TailSeg2", Mesh = BuildTailSegment(0.055f, 0.045f, 0.32f, furShade), MaterialOverride = baseMat });
        tailTip.AddChild(new MeshInstance3D { Name = "TailSeg3", Mesh = BuildTailSegment(0.045f, 0.024f, 0.28f, fur), MaterialOverride = baseMat });

        return root;
    }

    /*
     * Cached pivot node references for a PlayerModelRoot instance, avoiding per-frame GetNode lookups.
     */
    private sealed class CatModelRig
    {
        public Node3D? Model;
        public Node3D? Torso;
        public Node3D? Head;
        public Node3D? LeftLeg;
        public Node3D? RightLeg;
        public Node3D? LeftArm;
        public Node3D? RightArm;
        public Node3D? TailBase;
        public Node3D? TailMid;
        public Node3D? TailTip;
    }

    private static readonly ConditionalWeakTable<Node3D, CatModelRig> RigCache = new();
    private static readonly NodePath PlayerModelRootPath = new("PlayerModelRoot");
    private static readonly NodePath TorsoPivotPath = new("TorsoPivot");
    private static readonly NodePath HeadPivotPath = new("HeadPivot");
    private static readonly NodePath LeftLegPivotPath = new("LeftLegPivot");
    private static readonly NodePath RightLegPivotPath = new("RightLegPivot");
    private static readonly NodePath LeftArmPivotPath = new("LeftArmPivot");
    private static readonly NodePath RightArmPivotPath = new("RightArmPivot");
    private static readonly NodePath TailBasePivotPath = new("TailBasePivot");
    private static readonly NodePath TailMidPivotPath = new("TailMidPivot");
    private static readonly NodePath TailTipPivotPath = new("TailTipPivot");

    /*
     * Procedurally animates the cached Cat Engineer pivot rig each frame across
     * idle, walk/run, crouch, slide, roll, wall-run, airborne, tool-swing, and tail-wag states.
     */
    public static void AnimateCatModel(
        Node3D? visualContainer,
        float dt,
        float horizSpeed,
        bool isGrounded,
        bool isSliding,
        bool isCrouching,
        float elapsedTime,
        float verticalVel = 0.0f,
        bool isRolling = false,
        float swingProgress = 0.0f,
        bool isWallRunning = false)
    {
        if (visualContainer == null) return;
        CatModelRig rig = RigCache.GetOrCreateValue(visualContainer);
        if (rig.Model == null || !GodotObject.IsInstanceValid(rig.Model) || rig.Model.GetParent() != visualContainer)
        {
            Node3D? model = visualContainer.GetNodeOrNull<Node3D>(PlayerModelRootPath);
            rig.Model = model;
            if (model == null)
            {
                rig.Torso = null;
                rig.Head = null;
                rig.LeftLeg = null;
                rig.RightLeg = null;
                rig.LeftArm = null;
                rig.RightArm = null;
                rig.TailBase = null;
                rig.TailMid = null;
                rig.TailTip = null;
                return;
            }

            rig.Torso = model.GetNodeOrNull<Node3D>(TorsoPivotPath);
            rig.Head = rig.Torso?.GetNodeOrNull<Node3D>(HeadPivotPath);
            rig.LeftLeg = model.GetNodeOrNull<Node3D>(LeftLegPivotPath);
            rig.RightLeg = model.GetNodeOrNull<Node3D>(RightLegPivotPath);
            rig.LeftArm = rig.Torso?.GetNodeOrNull<Node3D>(LeftArmPivotPath);
            rig.RightArm = rig.Torso?.GetNodeOrNull<Node3D>(RightArmPivotPath);
            rig.TailBase = rig.Torso?.GetNodeOrNull<Node3D>(TailBasePivotPath);
            rig.TailMid = rig.TailBase?.GetNodeOrNull<Node3D>(TailMidPivotPath);
            rig.TailTip = rig.TailMid?.GetNodeOrNull<Node3D>(TailTipPivotPath);
        }

        Node3D? torso = rig.Torso;
        Node3D? head = rig.Head;
        Node3D? leftLeg = rig.LeftLeg;
        Node3D? rightLeg = rig.RightLeg;
        Node3D? leftArm = rig.LeftArm;
        Node3D? rightArm = rig.RightArm;
        Node3D? tailBase = rig.TailBase;
        Node3D? tailMid = rig.TailMid;
        Node3D? tailTip = rig.TailTip;

        float moveFactor = Mathf.Clamp(horizSpeed / 6.5f, 0.0f, 1.45f);
        float moveBlend = Mathf.Min(1.0f, moveFactor);
        float cycle = elapsedTime * (7.5f + moveFactor * 4.8f);
        float limbSwing = isGrounded && !isSliding && !isRolling ? Mathf.Sin(cycle) * 0.72f * moveBlend : 0.0f;

        float swingArc = swingProgress > 0.001f ? Mathf.Sin(Mathf.Clamp(swingProgress, 0.0f, 1.0f) * Mathf.Pi) : 0.0f;
        float airPitch = Mathf.Clamp(verticalVel * 0.045f, -0.45f, 0.45f);

        float legLTarget;
        float legRTarget;
        float armLTarget;
        float armRTarget;
        float armLZ = 0.14f;
        float armRZ = -0.14f;
        float torsoPitch = 0.0f;
        float torsoYaw = 0.0f;
        float torsoRoll = 0.0f;
        float targetY = 0.52f;
        float headPitch = 0.0f;
        float headYaw = 0.0f;

        if (isRolling)
        {
            legLTarget = -1.25f;
            legRTarget = -1.15f;
            armLTarget = -1.05f;
            armRTarget = -1.05f;
            armLZ = -0.18f;
            armRZ = 0.18f;
            torsoPitch = 0.45f;
            headPitch = 0.42f;
            targetY = 0.36f;
        }
        else if (isSliding)
        {
            legLTarget = -1.05f;
            legRTarget = -0.45f;
            armLTarget = 0.72f;
            armRTarget = 0.62f;
            armLZ = 0.38f;
            armRZ = -0.38f;
            torsoPitch = -0.38f;
            headPitch = 0.30f;
            targetY = 0.40f;
        }
        else if (!isGrounded)
        {
            if (isWallRunning)
            {
                legLTarget = Mathf.Sin(cycle * 1.15f) * 0.68f;
                legRTarget = -legLTarget;
                armLTarget = -legLTarget * 0.75f;
                armRTarget = legLTarget * 0.75f;
                torsoPitch = 0.18f;
                torsoRoll = Mathf.Sin(cycle * 0.6f) * 0.06f;
            }
            else if (verticalVel >= 0.0f)
            {
                legLTarget = -0.42f;
                legRTarget = 0.28f;
                armLTarget = -0.58f + airPitch * 0.35f;
                armRTarget = -0.48f + airPitch * 0.35f;
                armLZ = 0.32f;
                armRZ = -0.32f;
                torsoPitch = -0.06f;
                headPitch = -0.12f;
            }
            else
            {
                legLTarget = 0.22f;
                legRTarget = -0.18f;
                armLTarget = -0.82f;
                armRTarget = -0.78f;
                armLZ = 0.56f;
                armRZ = -0.56f;
                torsoPitch = 0.10f;
                headPitch = 0.14f;
            }
        }
        else
        {
            float breath = Mathf.Sin(elapsedTime * 2.3f) * 0.016f;
            float bob = Mathf.Abs(Mathf.Sin(cycle)) * 0.048f * moveBlend;
            legLTarget = limbSwing + (isCrouching ? -0.36f : 0.0f);
            legRTarget = -limbSwing + (isCrouching ? -0.36f : 0.0f);
            armLTarget = -limbSwing * 0.88f + (isCrouching ? -0.18f : 0.0f);
            armRTarget = limbSwing * 0.88f + (isCrouching ? -0.18f : 0.0f);
            torsoPitch = isCrouching ? 0.22f : Mathf.Clamp(moveFactor * 0.12f, 0.0f, 0.18f);
            torsoYaw = -limbSwing * 0.14f;
            targetY = (isCrouching ? 0.40f : 0.52f) + bob + breath * (1.0f - moveBlend);
            headPitch = -torsoPitch * 0.65f + Mathf.Sin(elapsedTime * 1.4f) * 0.03f * (1.0f - moveBlend);
            headYaw = -torsoYaw * 0.75f + Mathf.Sin(elapsedTime * 0.9f) * 0.07f * (1.0f - moveBlend);
        }

        if (swingArc > 0.001f)
        {
            armRTarget = Mathf.Lerp(armRTarget, -1.65f, swingArc * 0.92f);
            armRZ = Mathf.Lerp(armRZ, -0.34f, swingArc * 0.8f);
            torsoYaw += -0.26f * swingArc;
            torsoPitch += 0.10f * swingArc;
        }

        float blend = Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f);
        if (leftLeg != null) leftLeg.Rotation = new Vector3(Mathf.Lerp(leftLeg.Rotation.X, legLTarget, blend), 0.0f, 0.0f);
        if (rightLeg != null) rightLeg.Rotation = new Vector3(Mathf.Lerp(rightLeg.Rotation.X, legRTarget, blend), 0.0f, 0.0f);
        if (leftArm != null) leftArm.Rotation = new Vector3(Mathf.Lerp(leftArm.Rotation.X, armLTarget, blend), 0.0f, Mathf.Lerp(leftArm.Rotation.Z, armLZ, blend));
        if (rightArm != null) rightArm.Rotation = new Vector3(Mathf.Lerp(rightArm.Rotation.X, armRTarget, blend), 0.0f, Mathf.Lerp(rightArm.Rotation.Z, armRZ, blend));

        if (torso != null)
        {
            torso.Position = new Vector3(0.0f, Mathf.Lerp(torso.Position.Y, targetY, blend), 0.0f);
            torso.Rotation = new Vector3(
                Mathf.Lerp(torso.Rotation.X, torsoPitch, blend),
                Mathf.Lerp(torso.Rotation.Y, torsoYaw, blend),
                Mathf.Lerp(torso.Rotation.Z, torsoRoll, blend));
        }

        if (head != null)
        {
            head.Rotation = new Vector3(
                Mathf.Lerp(head.Rotation.X, headPitch, blend),
                Mathf.Lerp(head.Rotation.Y, headYaw, blend),
                0.0f);
        }

        float tailLift = !isGrounded ? 0.25f : (isSliding ? -0.18f : 0.0f);
        float wagRate = 2.4f + moveFactor * 2.5f;
        float wagAmp = 0.22f + moveFactor * 0.20f;
        float wagBase = Mathf.Sin(elapsedTime * wagRate) * wagAmp;
        float wagMid = Mathf.Sin(elapsedTime * wagRate - 0.65f) * wagAmp * 0.90f;
        float wagTip = Mathf.Sin(elapsedTime * wagRate - 1.30f) * wagAmp * 0.80f;
        if (tailBase != null) tailBase.Rotation = new Vector3(Mathf.DegToRad(36.0f) + tailLift, wagBase, 0.0f);
        if (tailMid != null) tailMid.Rotation = new Vector3(Mathf.DegToRad(38.0f) + tailLift * 0.5f, wagMid, 0.0f);
        if (tailTip != null) tailTip.Rotation = new Vector3(Mathf.DegToRad(28.0f) - tailLift * 0.3f, wagTip, 0.0f);
    }

    /*
     * Appends two angled cheek-fur tuft boxes on either side (+1/-1) of the cat head mesh.
     */
    private static void AddCheekTuft(SurfaceTool st, float side, Color fur, Color shade)
    {
        Vector3 baseA = new(side * 0.26f, 0.18f, -0.06f);
        Vector3 baseB = new(side * 0.26f, 0.10f, 0.05f);
        Vector3 tipTop = new(side * 0.42f, 0.19f, -0.01f);
        Vector3 tipBot = new(side * 0.39f, 0.11f, 0.01f);

        MeshBuilderUtil.AddBox(st, (baseA + tipTop) * 0.5f, new Vector3(0.16f, 0.065f, 0.08f), fur);
        MeshBuilderUtil.AddBox(st, (baseB + tipBot) * 0.5f, new Vector3(0.13f, 0.055f, 0.07f), shade);
    }

    /*
     * Appends a pointed outer ear prism and pink inner ear facet at horizontal offset xPos.
     */
    private static void AddCatEar(SurfaceTool st, float xPos, Color fur, Color inner)
    {
        MeshBuilderUtil.AddFrustumY(st, new Vector3(xPos, 0.38f, 0.0f), 0.26f, 0.11f, 0.01f, 4, fur);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(xPos, 0.39f, -0.04f), 0.17f, 0.06f, 0.008f, 3, inner);
    }

    /*
     * Builds a tapered 6-sided limb ArrayMesh used for both arms and legs.
     */
    private static ArrayMesh BuildLimbMesh(float topR, float botR, float height, Color color)
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddFrustumY(st, Vector3.Zero, height, botR, topR, 6, color);
        return st.Commit();
    }

    /*
     * Builds a rectangular tail segment extending along +Z from its local pivot origin.
     */
    private static ArrayMesh BuildTailSegment(float r0, float r1, float len, Color color)
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.0f, len * 0.5f), new Vector3(r0 + r1, r0 + r1, len), color);
        return st.Commit();
    }

    /*
     * Duplicates source (or creates a default vertex-color material) and attaches the
     * inverted-hull object_outline.gdshader as its NextPass.
     */
    private static Material CreateOutlinedCatMaterial(Material? source)
    {
        Material mat = source != null ? (Material)source.Duplicate() : CreateDefaultMaterial();
        const string outlinePath = "res://shaders/object_outline.gdshader";
        if (ResourceLoader.Exists(outlinePath))
        {
            var outlineMat = new ShaderMaterial { Shader = GD.Load<Shader>(outlinePath) };
            outlineMat.SetShaderParameter("outline_width", 0.020f);
            mat.NextPass = outlineMat;
        }
        return mat;
    }

    /*
     * Builds the flat-shaded hand chisel tool ArrayMesh attached to the right arm pivot.
     */
    private static ArrayMesh BuildChiselMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        Color grip = Color.FromHtml("#22272a");
        Color brass = Color.FromHtml("#c89b3c");
        Color shank = Color.FromHtml("#6a7378");
        Color blade = Color.FromHtml("#cfd6d8");
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, -0.14f, 0.0f), 0.04f, 0.048f, 0.040f, 6, brass);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, -0.10f, 0.0f), 0.20f, 0.036f, 0.038f, 6, grip);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.10f, 0.0f), 0.045f, 0.048f, 0.048f, 6, brass);
        MeshBuilderUtil.AddFrustumY(st, new Vector3(0.0f, 0.145f, 0.0f), 0.16f, 0.030f, 0.026f, 6, shank);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.34f, 0.0f), new Vector3(0.072f, 0.09f, 0.024f), blade);
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.405f, 0.0f), new Vector3(0.080f, 0.05f, 0.011f), blade * 1.08f);
        return st.Commit();
    }

    /*
     * Builds the flat-shaded mining mallet tool ArrayMesh attached to the right arm pivot.
     */
    private static ArrayMesh BuildMalletMesh()
    {
        var st = MeshBuilderUtil.BeginFlatMesh();
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.0f, 0.0f), new Vector3(0.06f, 0.42f, 0.06f), new Color(0.45f, 0.30f, 0.16f));
        MeshBuilderUtil.AddBox(st, new Vector3(0.0f, 0.24f, 0.0f), new Vector3(0.24f, 0.13f, 0.14f), new Color(0.60f, 0.64f, 0.68f));
        return st.Commit();
    }

    /*
     * Creates a fallback vertex-colored StandardMaterial3D when no world material is supplied.
     */
    private static Material CreateDefaultMaterial()
    {
        return new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.86f
        };
    }
}
