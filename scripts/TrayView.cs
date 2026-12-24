using Godot;
using Vec2 = System.Numerics.Vector2;

namespace GoodGulp;

/// <summary>Floor with a cut-out opening, the well beneath it, its rim, and the wooden frame.</summary>
public partial class TrayView : Node3D
{
    public const float WellDepth = 1.3f;
    public const float FrameWidth = 0.6f;
    private const float FrameHeight = 0.15f; // plus the rounded top

    private static readonly StringName HoleCenter = "hole_center";
    private static readonly StringName HoleRadius = "hole_radius";

    private readonly Node3D _hole = new() { Name = "Hole" };
    private ShaderMaterial _floor = null!;
    private MeshInstance3D _ghostRim = null!;

    /// <summary>Whether the rim shows faintly through toys standing in front of it.</summary>
    public bool ShowRimThroughToys { set => _ghostRim.Visible = value; }

    public void Build(float width, float depth, Color tray, Color frame, Color hole, Color rim)
    {
        _floor = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/floor.gdshader") };
        _floor.SetShaderParameter("color", tray);
        AddMesh(this, new PlaneMesh { Size = new Vector2(width + FrameWidth, depth + FrameWidth) }, _floor, Vector3.Zero);

        BuildFrame(width / 2 + FrameWidth / 2, depth / 2 + FrameWidth / 2, Matte(frame));
        BuildHole(hole, rim);
    }

    public void ShowHole(Vec2 position, float radius)
    {
        _floor.SetShaderParameter(HoleCenter, new Vector2(position.X, position.Y));
        _floor.SetShaderParameter(HoleRadius, radius);
        _hole.Position = new Vector3(position.X, 0, position.Y);
        _hole.Scale = new Vector3(radius, 1, radius);
    }

    // Built at radius 1 and scaled to the opening.
    private void BuildHole(Color hole, Color rim)
    {
        AddChild(_hole);
        var wall = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/well.gdshader") };
        wall.SetShaderParameter("color", hole);
        // Unit height keeps the shader's depth simple, so the node carries the real depth.
        AddMesh(_hole, Cylinder(1, 1, false), wall, Vector3.Down * WellDepth / 2).Scale = new Vector3(1.01f, WellDepth, 1.01f);

        var bottom = new StandardMaterial3D
        {
            AlbedoColor = hole.Darkened(0.25f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        AddMesh(_hole, Cylinder(1.01f, 0.02f, true), bottom, Vector3.Down * WellDepth);
        AddMesh(_hole, new TorusMesh { InnerRadius = 0.98f, OuterRadius = 1.14f, Rings = 64, RingSegments = 12 },
            Matte(rim), Vector3.Zero).Scale = new Vector3(1, 0.7f, 1);

        // Faint ring drawn through towers, so the opening is never lost behind one.
        var ghost = new StandardMaterial3D
        {
            AlbedoColor = new Color(rim, 0.45f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            NoDepthTest = true,
        };
        _ghostRim = AddMesh(_hole, new TorusMesh { InnerRadius = 1.0f, OuterRadius = 1.1f, Rings = 64, RingSegments = 8 },
            ghost, Vector3.Zero);
        _ghostRim.Scale = new Vector3(1, 0.1f, 1);
    }

    private void BuildFrame(float x, float z, Material material)
    {
        const float radius = FrameWidth / 2;
        const float wall = FrameHeight + WellDepth;
        const float middle = FrameHeight - wall / 2;
        // Below the floor only the outer half exists, so the frame never shows inside the well at the tray's edge.
        const float skirt = FrameWidth / 2;
        const float outward = FrameWidth / 4;
        foreach (var side in new[] { -1, 1 })
        {
            AddMesh(this, new BoxMesh { Size = new Vector3(2 * x, FrameHeight, FrameWidth) }, material, new Vector3(0, FrameHeight / 2, side * z));
            AddMesh(this, new BoxMesh { Size = new Vector3(FrameWidth, FrameHeight, 2 * z) }, material, new Vector3(side * x, FrameHeight / 2, 0));
            AddMesh(this, new BoxMesh { Size = new Vector3(2 * x, wall, skirt) }, material, new Vector3(0, middle, side * (z + outward)));
            AddMesh(this, new BoxMesh { Size = new Vector3(skirt, wall, 2 * z) }, material, new Vector3(side * (x + outward), middle, 0));

            AddMesh(this, Cylinder(radius, 2 * x, false), material, new Vector3(0, FrameHeight, side * z))
                .RotationDegrees = new Vector3(0, 0, 90);
            AddMesh(this, Cylinder(radius, 2 * z, false), material, new Vector3(side * x, FrameHeight, 0))
                .RotationDegrees = new Vector3(90, 0, 0);

            foreach (var end in new[] { -1, 1 })
            {
                AddMesh(this, Cylinder(radius, wall, false), material, new Vector3(side * x, middle, end * z));
                AddMesh(this, new SphereMesh { Radius = radius, Height = FrameWidth, RadialSegments = 32, Rings = 16 },
                    material, new Vector3(side * x, FrameHeight, end * z));
            }
        }
    }

    private static CylinderMesh Cylinder(float radius, float height, bool caps) => new()
    {
        TopRadius = radius,
        BottomRadius = radius,
        Height = height,
        RadialSegments = 64,
        Rings = 0,
        CapTop = caps,
        CapBottom = caps,
    };

    private static StandardMaterial3D Matte(Color color) => new() { AlbedoColor = color, Roughness = 0.9f };

    private static MeshInstance3D AddMesh(Node3D parent, Mesh mesh, Material material, Vector3 position)
    {
        var node = new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = material,
            Position = position,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(node);
        return node;
    }
}
