using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Numerics;
using HelixToolkit.Wpf;
using MeshBuilder = HelixToolkit.Geometry.MeshBuilder;

namespace SyncCity.Core.Rendering;

/// <summary>
/// A shared procedural voxel graphics engine used by both SyncCity (Deadlock) and TermiCore modules.
/// </summary>
public static class HoloGraphicsCore
{
    public const double TowerWidth = 1.45;
    public const double TowerDepth = 1.45;
    public const double CoreWidthScale = 0.42;
    public const double CoreDepthScale = 0.42;
    public const double GridLineThickness = 0.014;
    public const double GridMinorSpacing = 4.0;
    public const double GridPlaneY = -0.001;
    public const double GridSpan = 64.0;
    
    public static readonly Color HoloCyan = Color.FromRgb(0, 230, 255);

    public static System.Windows.Media.Media3D.MeshGeometry3D BuildPulseMesh(double radius)
    {
        var builder = new MeshBuilder(false, false);
        builder.AddSphere(new Vector3(0f, 0f, 0f), (float)radius, thetaDiv: 18, phiDiv: 12);
        return builder.ToMesh().ToWndMeshGeometry3D();
    }

    public static System.Windows.Media.Media3D.MeshGeometry3D BuildScannerMesh(double scannerHeight)
    {
        return BuildAxisAlignedBoxMesh(TowerWidth * 1.06, scannerHeight, TowerDepth * 1.06);
    }

    public static System.Windows.Media.Media3D.MeshGeometry3D BuildTowerCoreMesh(double coreHeight)
    {
        return BuildAxisAlignedBoxMesh(TowerWidth * CoreWidthScale, coreHeight, TowerDepth * CoreDepthScale);
    }

    public static System.Windows.Media.Media3D.MeshGeometry3D BuildTowerMesh(double height)
    {
        return BuildAxisAlignedBoxMesh(TowerWidth, height, TowerDepth);
    }

    public static System.Windows.Media.Media3D.MeshGeometry3D BuildAxisAlignedBoxMesh(double width, double height, double depth)
    {
        double halfWidth = width / 2.0;
        double halfHeight = height / 2.0;
        double halfDepth = depth / 2.0;

        var positions = new Point3DCollection(24)
        {
            new(-halfWidth, -halfHeight,  halfDepth), new( halfWidth, -halfHeight,  halfDepth), new( halfWidth,  halfHeight,  halfDepth), new(-halfWidth,  halfHeight,  halfDepth),
            new( halfWidth, -halfHeight, -halfDepth), new(-halfWidth, -halfHeight, -halfDepth), new(-halfWidth,  halfHeight, -halfDepth), new( halfWidth,  halfHeight, -halfDepth),
            new(-halfWidth, -halfHeight, -halfDepth), new(-halfWidth, -halfHeight,  halfDepth), new(-halfWidth,  halfHeight,  halfDepth), new(-halfWidth,  halfHeight, -halfDepth),
            new( halfWidth, -halfHeight,  halfDepth), new( halfWidth, -halfHeight, -halfDepth), new( halfWidth,  halfHeight, -halfDepth), new( halfWidth,  halfHeight,  halfDepth),
            new(-halfWidth,  halfHeight,  halfDepth), new( halfWidth,  halfHeight,  halfDepth), new( halfWidth,  halfHeight, -halfDepth), new(-halfWidth,  halfHeight, -halfDepth),
            new(-halfWidth, -halfHeight, -halfDepth), new( halfWidth, -halfHeight, -halfDepth), new( halfWidth, -halfHeight,  halfDepth), new(-halfWidth, -halfHeight,  halfDepth),
        };

        var indices = new Int32Collection(36);
        for (int faceIndex = 0; faceIndex < 6; faceIndex++)
        {
            int baseIndex = faceIndex * 4;
            indices.Add(baseIndex);
            indices.Add(baseIndex + 1);
            indices.Add(baseIndex + 2);
            indices.Add(baseIndex);
            indices.Add(baseIndex + 2);
            indices.Add(baseIndex + 3);
        }

        var normals = new Vector3DCollection(24);
        Vector3D[] faceNormals =
        [
            new Vector3D(0, 0, 1),
            new Vector3D(0, 0, -1),
            new Vector3D(-1, 0, 0),
            new Vector3D(1, 0, 0),
            new Vector3D(0, 1, 0),
            new Vector3D(0, -1, 0),
        ];

        foreach (Vector3D normal in faceNormals)
        {
            for (int vertexIndex = 0; vertexIndex < 4; vertexIndex++)
            {
                normals.Add(normal);
            }
        }

        return new System.Windows.Media.Media3D.MeshGeometry3D
        {
            Normals = normals,
            Positions = positions,
            TriangleIndices = indices,
        };
    }

    public static void BuildStaticScene(HelixViewport3D viewport)
    {
        viewport.Children.Add(new ModelVisual3D
        {
            Content = new Model3DGroup
            {
                Children =
                {
                    new AmbientLight(Color.FromRgb(26, 38, 56)),
                    new DirectionalLight(Color.FromRgb(178, 224, 255), new Vector3D(-0.6, -1.0, -0.3)),
                    new DirectionalLight(Color.FromRgb(40, 96, 120), new Vector3D(0.6, -0.3, 0.5)),
                }
            }
        });

        var grid = new GridLinesVisual3D
        {
            Center = new Point3D(0, GridPlaneY, 0),
            Fill = new SolidColorBrush(Color.FromArgb(176, HoloCyan.R, HoloCyan.G, HoloCyan.B)),
            Length = GridSpan,
            LengthDirection = new Vector3D(1, 0, 0),
            MajorDistance = GridMinorSpacing * 3.0,
            MinorDistance = GridMinorSpacing,
            Normal = new Vector3D(0, 1, 0),
            Thickness = GridLineThickness,
            Width = GridSpan,
        };

        viewport.Children.Add(grid);
    }

    public static MaterialGroup CreateHologramMaterial(SolidColorBrush diffuseBrush, SolidColorBrush emissiveBrush, int shininess)
    {
        var material = new MaterialGroup();
        material.Children.Add(new DiffuseMaterial(diffuseBrush));
        material.Children.Add(new EmissiveMaterial(emissiveBrush));
        material.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(120, 220, 245, 255)), shininess));
        return material;
    }
}
