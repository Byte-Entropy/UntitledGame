using System.Collections.Generic;
using Craftory.Rendering;
using Craftory.Simulation;
using Godot;

namespace Craftory.Interaction;

public partial class BuildController : Node3D
{
    [Export] public NodePath? PlayerPath { get; set; }
    [Export] public NodePath? TerrainPath { get; set; }
    [Export] public float BuildReach { get; set; } = 18.0f;

    private PlayerController? _player;
    private WorldTerrainView? _terrain;

    private ShaderMaterial _metalMaterial = null!;
    private StandardMaterial3D _ghostValidMaterial = null!;
    private StandardMaterial3D _ghostInvalidMaterial = null!;

    private MeshInstance3D _ghostMesh = null!;
    private Node3D _structuresRoot = null!;

    private readonly Dictionary<int, (PlacedStructure data, Node3D node)> _placed = new();
    private readonly Dictionary<StructureType, ArrayMesh> _meshCache = new();

    private int _nextId = 1;
    private StructureType _selectedType = StructureType.Floor;
    private int _yawSteps;

    private bool _hasValidTarget;
    private int _targetGridX;
    private int _targetGridZ;
    private float _targetBaseY;
    private int _hoveredStructureId = -1;

    public StructureType SelectedType => _selectedType;
    public int YawSteps => _yawSteps;
    public bool IsBuildModeActive => _player != null && _player.EquippedTool == ToolType.Mallet;
    public bool HasHoveredStructure => _hoveredStructureId > 0;

    public override void _Ready()
    {
        if (PlayerPath != null && !PlayerPath.IsEmpty)
        {
            _player = GetNodeOrNull<PlayerController>(PlayerPath);
        }

        if (TerrainPath != null && !TerrainPath.IsEmpty)
        {
            _terrain = GetNodeOrNull<WorldTerrainView>(TerrainPath);
        }

        var metalShader = GD.Load<Shader>("res://shaders/metal_structure.gdshader");
        _metalMaterial = new ShaderMaterial { Shader = metalShader };

        _ghostValidMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.24f, 0.88f, 0.60f, 0.42f)
        };

        _ghostInvalidMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.90f, 0.24f, 0.22f, 0.45f)
        };

        _structuresRoot = new Node3D { Name = "PlacedStructures" };
        AddChild(_structuresRoot);

        _ghostMesh = new MeshInstance3D
        {
            Name = "BuildGhost",
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = GetCachedMesh(_selectedType),
            MaterialOverride = _ghostValidMaterial
        };
        AddChild(_ghostMesh);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsBuildModeActive || Input.MouseMode != Input.MouseModeEnum.Captured) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.Q)
            {
                CycleStructure(-1);
            }
            else if (key.Keycode == Key.E)
            {
                CycleStructure(1);
            }
            else if (key.Keycode == Key.R)
            {
                _yawSteps = (_yawSteps + 1) % 4;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                TryPlaceCurrent();
            }
            else if (mb.ButtonIndex == MouseButton.Right)
            {
                TryRemoveHovered();
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsBuildModeActive || Input.MouseMode != Input.MouseModeEnum.Captured || _player == null || _terrain?.Grid == null)
        {
            _ghostMesh.Visible = false;
            _hasValidTarget = false;
            _hoveredStructureId = -1;
            return;
        }

        UpdatePlacementRaycast();
    }

    private void CycleStructure(int dir)
    {
        int count = 4;
        int next = (((int)_selectedType + dir) % count + count) % count;
        _selectedType = (StructureType)next;
        _ghostMesh.Mesh = GetCachedMesh(_selectedType);
    }

    private void UpdatePlacementRaycast()
    {
        Camera3D cam = _player!.ActiveCamera;
        WorldGrid grid = _terrain!.Grid!;

        Vector3 origin = cam.GlobalPosition;
        Vector3 end = origin - cam.GlobalTransform.Basis.Z * BuildReach;
        var query = PhysicsRayQueryParameters3D.Create(origin, end);
        query.Exclude = new Godot.Collections.Array<Rid> { _player.GetRid() };

        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0)
        {
            _ghostMesh.Visible = false;
            _hasValidTarget = false;
            _hoveredStructureId = -1;
            return;
        }

        Vector3 hitPos = hit["position"].AsVector3();
        Vector3 hitNormal = hit["normal"].AsVector3();
        var colliderObj = hit["collider"].AsGodotObject();

        _hoveredStructureId = -1;
        PlacedStructure? hitStruct = null;
        if (colliderObj is Node colNode && colNode.HasMeta("structure_id"))
        {
            int sid = colNode.GetMeta("structure_id").AsInt32();
            if (_placed.TryGetValue(sid, out var entry))
            {
                _hoveredStructureId = sid;
                hitStruct = entry.data;
            }
        }

        ComputeSnappedTransform(grid, hitPos, hitNormal, hitStruct, out int gx, out int gz, out float baseY);

        if (!grid.InBounds(gx, gz))
        {
            _ghostMesh.Visible = false;
            _hasValidTarget = false;
            return;
        }

        _targetGridX = gx;
        _targetGridZ = gz;
        _targetBaseY = baseY;

        bool duplicate = IsOccupied(_selectedType, gx, gz, baseY, _yawSteps);
        _hasValidTarget = !duplicate;

        float wx = (gx + 0.5f) * grid.TileSize;
        float wz = (gz + 0.5f) * grid.TileSize;

        _ghostMesh.Position = new Vector3(wx, baseY, wz);
        _ghostMesh.Rotation = new Vector3(0.0f, _yawSteps * Mathf.Pi * 0.5f, 0.0f);
        _ghostMesh.MaterialOverride = _hasValidTarget ? _ghostValidMaterial : _ghostInvalidMaterial;
        _ghostMesh.Visible = true;
    }

    private void ComputeSnappedTransform(
        WorldGrid grid,
        Vector3 hitPos,
        Vector3 hitNormal,
        PlacedStructure? hitStruct,
        out int gx,
        out int gz,
        out float baseY)
    {
        if (hitStruct != null)
        {
            if (_selectedType == StructureType.Floor && hitStruct.Type == StructureType.Floor)
            {
                Vector3 step = hitPos + hitNormal * (grid.TileSize * 0.45f);
                (gx, gz) = grid.WorldToGrid(step.X, step.Z);
                baseY = hitStruct.BaseY;
                return;
            }

            if (_selectedType == StructureType.Roof && hitStruct.Type == StructureType.Wall)
            {
                gx = hitStruct.GridX;
                gz = hitStruct.GridZ;
                baseY = hitStruct.BaseY + StructureMeshFactory.WallHeight;
                return;
            }

            if (_selectedType == StructureType.Roof && hitStruct.Type == StructureType.Roof)
            {
                Vector3 step = hitPos + hitNormal * (grid.TileSize * 0.45f);
                (gx, gz) = grid.WorldToGrid(step.X, step.Z);
                baseY = hitStruct.BaseY;
                return;
            }

            if ((_selectedType == StructureType.Wall || _selectedType == StructureType.Belt) &&
                (hitStruct.Type == StructureType.Floor || hitStruct.Type == StructureType.Roof))
            {
                gx = hitStruct.GridX;
                gz = hitStruct.GridZ;
                float deckThickness = hitStruct.Type == StructureType.Floor ? 0.36f : 0.28f;
                baseY = hitStruct.BaseY + deckThickness;
                return;
            }
        }

        (gx, gz) = grid.WorldToGrid(hitPos.X, hitPos.Z);
        float wx = (gx + 0.5f) * grid.TileSize;
        float wz = (gz + 0.5f) * grid.TileSize;
        float groundY = grid.SampleHeightAtWorld(wx, wz);
        baseY = Mathf.Round(groundY * 4.0f) / 4.0f;
    }

    private bool IsOccupied(StructureType type, int gx, int gz, float baseY, int yaw)
    {
        foreach (var entry in _placed.Values)
        {
            PlacedStructure s = entry.data;
            if (s.Type != type || s.GridX != gx || s.GridZ != gz) continue;
            if (Mathf.Abs(s.BaseY - baseY) > 0.2f) continue;
            if (type == StructureType.Wall && s.YawSteps != yaw) continue;
            return true;
        }
        return false;
    }

    private void TryPlaceCurrent()
    {
        if (!_hasValidTarget || _terrain?.Grid == null) return;

        WorldGrid grid = _terrain.Grid;
        var data = new PlacedStructure(_nextId++, _selectedType, _targetGridX, _targetGridZ, _targetBaseY, _yawSteps);

        float wx = (data.GridX + 0.5f) * grid.TileSize;
        float wz = (data.GridZ + 0.5f) * grid.TileSize;

        var root = new Node3D
        {
            Name = $"Structure_{data.Id}_{data.Type}",
            Position = new Vector3(wx, data.BaseY, wz),
            Rotation = new Vector3(0.0f, data.YawSteps * Mathf.Pi * 0.5f, 0.0f)
        };

        var meshInst = new MeshInstance3D
        {
            Name = "Mesh",
            Mesh = GetCachedMesh(data.Type),
            MaterialOverride = _metalMaterial
        };
        root.AddChild(meshInst);

        var (boxSize, boxOffset) = StructureMeshFactory.GetColliderBox(data.Type);
        var body = new StaticBody3D { Name = "Collider" };
        body.SetMeta("structure_id", data.Id);

        var shape = new CollisionShape3D
        {
            Position = boxOffset,
            Shape = new BoxShape3D { Size = boxSize }
        };
        body.AddChild(shape);
        root.AddChild(body);

        _structuresRoot.AddChild(root);
        _placed[data.Id] = (data, root);
    }

    private void TryRemoveHovered()
    {
        if (_hoveredStructureId <= 0) return;
        if (!_placed.TryGetValue(_hoveredStructureId, out var entry)) return;

        entry.node.QueueFree();
        _placed.Remove(_hoveredStructureId);
        _hoveredStructureId = -1;
    }

    private ArrayMesh GetCachedMesh(StructureType type)
    {
        if (!_meshCache.TryGetValue(type, out ArrayMesh? mesh))
        {
            mesh = StructureMeshFactory.BuildStructureMesh(type);
            _meshCache[type] = mesh;
        }
        return mesh;
    }
}
