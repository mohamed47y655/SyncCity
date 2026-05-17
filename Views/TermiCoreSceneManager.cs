using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using HelixToolkit.Wpf;
using SyncCity.Core.Rendering;
using SyncCity.ViewModels;

namespace SyncCity.Views;

public sealed class TermiCoreSceneManager
{
    private readonly HelixViewport3D _viewport;
    private readonly TermiCoreViewModel _vm;
    private readonly DispatcherTimer _animationTimer;

    private readonly Dictionary<VisualNode, NodeVisualState> _nodeVisuals = new();
    private readonly Dictionary<VisualLink, LinesVisual3D> _linkVisuals = new();
    private readonly LinesVisual3D _allLinksVisual;
    private readonly LinesVisual3D _pointerLinesVisual;

    private readonly MeshGeometry3D _towerMesh;
    private readonly MeshGeometry3D _towerCoreMesh;
    private readonly MeshGeometry3D _scannerMesh;
    private readonly MeshGeometry3D _fileMesh;

    private double _animationTime;

    public TermiCoreSceneManager(HelixViewport3D viewport, TermiCoreViewModel vm)
    {
        _viewport = viewport;
        _vm = vm;

        _viewport.Background = new SolidColorBrush(Color.FromRgb(5, 5, 16));
        _viewport.IsHeadLightEnabled = false;

        _towerMesh = HoloGraphicsCore.BuildTowerMesh(6.0);
        _towerMesh.Freeze();

        _towerCoreMesh = HoloGraphicsCore.BuildTowerCoreMesh(6.0 * 0.88);
        _towerCoreMesh.Freeze();

        _scannerMesh = HoloGraphicsCore.BuildScannerMesh(0.5);
        _scannerMesh.Freeze();

        _fileMesh = HoloGraphicsCore.BuildPulseMesh(0.6);
        _fileMesh.Freeze();

        HoloGraphicsCore.BuildStaticScene(_viewport);

        _allLinksVisual = new LinesVisual3D
        {
            Color = HoloGraphicsCore.HoloCyan,
            Thickness = 2.0
        };
        _pointerLinesVisual = new LinesVisual3D
        {
            Color = HoloGraphicsCore.HoloCyan,
            Thickness = 2.0
        };
        _viewport.Children.Add(_allLinksVisual);
        _viewport.Children.Add(_pointerLinesVisual);

        _vm.Nodes.CollectionChanged += OnNodesChanged;
        _vm.Links.CollectionChanged += OnLinksChanged;

        _animationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _animationTimer.Tick += AnimationTimer_Tick;

        // Add initial nodes
        foreach (var node in _vm.Nodes) AddNodeVisual(node);
        foreach (var link in _vm.Links) AddLinkVisual(link);
    }

    public void Start() => _animationTimer.Start();
    public void Stop() => _animationTimer.Stop();

    private void OnNodesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
        {
            foreach (VisualNode node in e.NewItems) AddNodeVisual(node);
        }
        if (e.OldItems != null)
        {
            foreach (VisualNode node in e.OldItems) RemoveNodeVisual(node);
        }
    }

    private void OnLinksChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        RefreshAllLinks();
    }

    private void RefreshAllLinks()
    {
        var points = new Point3DCollection();
        foreach (var link in _vm.Links)
        {
            // Connect parent to child
            points.Add(new Point3D(link.Parent.X, 0, link.Parent.Y));
            points.Add(new Point3D(link.Child.X, 0, link.Child.Y));
        }
        _allLinksVisual.Points = points;
    }

    private void AddNodeVisual(VisualNode node)
    {
        bool isDir = node.Node.IsDirectory;
        
        Color baseColor = isDir ? HoloGraphicsCore.HoloCyan : Color.FromRgb(255, 60, 200); // Magenta for files

        var towerDiffuse = new SolidColorBrush(Color.FromArgb(132, baseColor.R, baseColor.G, baseColor.B));
        var towerEmissive = new SolidColorBrush(Color.FromArgb(44, baseColor.R, baseColor.G, baseColor.B));
        var towerMaterial = HoloGraphicsCore.CreateHologramMaterial(towerDiffuse, towerEmissive, 90);

        SolidColorBrush? coreDiffuse = null;
        SolidColorBrush? coreEmissive = null;
        SolidColorBrush? scannerDiffuse = null;
        SolidColorBrush? scannerEmissive = null;

        var modelGroup = new Model3DGroup();

        TranslateTransform3D? scannerTranslate = null;

        if (isDir)
        {
            var towerModel = new GeometryModel3D(_towerMesh, towerMaterial) { BackMaterial = towerMaterial };
            towerModel.Transform = new TranslateTransform3D(0, 3.0, 0); // half height
            modelGroup.Children.Add(towerModel);

            coreDiffuse = new SolidColorBrush(Color.FromArgb(224, (byte)(baseColor.R/4), (byte)(baseColor.G/4), (byte)(baseColor.B/4)));
            coreEmissive = new SolidColorBrush(Color.FromArgb(62, baseColor.R, baseColor.G, baseColor.B));
            var coreMat = HoloGraphicsCore.CreateHologramMaterial(coreDiffuse, coreEmissive, 110);
            var coreModel = new GeometryModel3D(_towerCoreMesh, coreMat) { BackMaterial = coreMat };
            coreModel.Transform = new TranslateTransform3D(0, 3.0, 0);
            modelGroup.Children.Add(coreModel);

            scannerDiffuse = new SolidColorBrush(Color.FromArgb(102, baseColor.R, baseColor.G, baseColor.B));
            scannerEmissive = new SolidColorBrush(Color.FromArgb(166, baseColor.R, baseColor.G, baseColor.B));
            var scannerMat = HoloGraphicsCore.CreateHologramMaterial(scannerDiffuse, scannerEmissive, 32);

            scannerTranslate = new TranslateTransform3D(0, 0, 0);
            var scannerModel = new GeometryModel3D(_scannerMesh, scannerMat) { BackMaterial = scannerMat, Transform = scannerTranslate };
            modelGroup.Children.Add(scannerModel);
        }
        else
        {
            var fileModel = new GeometryModel3D(_fileMesh, towerMaterial) { BackMaterial = towerMaterial };
            fileModel.Transform = new TranslateTransform3D(0, 1.0, 0); // Hover slightly
            modelGroup.Children.Add(fileModel);
        }

        var translate = new TranslateTransform3D(node.X, 0, node.Y);
        var scale = new ScaleTransform3D(0, 0, 0);
        var transforms = new Transform3DGroup();
        transforms.Children.Add(scale);
        transforms.Children.Add(translate);

        var visual = new ModelVisual3D { Content = modelGroup, Transform = transforms };
        _viewport.Children.Add(visual);

        var label = new BillboardTextVisual3D
        {
            Text = node.Node.Name,
            Foreground = new SolidColorBrush(isDir ? HoloGraphicsCore.HoloCyan : Colors.White),
            Background = Brushes.Transparent,
            FontSize = 14,
            FontWeight = System.Windows.FontWeights.Bold
        };
        _viewport.Children.Add(label);

        _nodeVisuals[node] = new NodeVisualState(node, visual, label, scale, translate, towerDiffuse, towerEmissive, coreDiffuse, coreEmissive, scannerDiffuse, scannerEmissive, baseColor, isDir, scannerTranslate);
    }

    private void RemoveNodeVisual(VisualNode node)
    {
        if (_nodeVisuals.TryGetValue(node, out var state))
        {
            _viewport.Children.Remove(state.Visual);
            _viewport.Children.Remove(state.Label);
            _nodeVisuals.Remove(node);
            RefreshPointerLines();
        }
    }

    private void AddLinkVisual(VisualLink link)
    {
        RefreshAllLinks();
    }

    private void AnimationTimer_Tick(object? sender, EventArgs e)
    {
        _animationTime += 0.033;
        bool pointersChanged = false;

        foreach (var kvp in _nodeVisuals)
        {
            var node = kvp.Key;
            var state = kvp.Value;

            // Smooth translation
            double prevX = state.Translate.OffsetX;
            double prevZ = state.Translate.OffsetZ;
            state.Translate.OffsetX += (node.X - state.Translate.OffsetX) * 0.2;
            state.Translate.OffsetZ += (node.Y - state.Translate.OffsetZ) * 0.2;
            if (Math.Abs(prevX - state.Translate.OffsetX) > 0.01 || Math.Abs(prevZ - state.Translate.OffsetZ) > 0.01)
                pointersChanged = true;

            // Target scale
            double targetScale = 1.0;
            if (node.IsCurrentDir) targetScale = 1.3;

            double prevScaleY = state.Scale.ScaleY;
            state.Scale.ScaleX += (targetScale - state.Scale.ScaleX) * 0.3;
            state.Scale.ScaleY += (targetScale - state.Scale.ScaleY) * 0.3;
            state.Scale.ScaleZ += (targetScale - state.Scale.ScaleZ) * 0.3;
            if (Math.Abs(prevScaleY - state.Scale.ScaleY) > 0.01)
                pointersChanged = true;

            // Detect color changes
            Color currentNodeColor = state.IsDir ? HoloGraphicsCore.HoloCyan : Color.FromRgb(255, 60, 200);
            if (!string.IsNullOrWhiteSpace(node.Node.Color))
            {
                currentNodeColor = ParseColor(node.Node.Color, currentNodeColor);
            }

            if (currentNodeColor != state.BaseColor)
            {
                state.BaseColor = currentNodeColor;
                state.TowerDiffuse.Color = Color.FromArgb(132, currentNodeColor.R, currentNodeColor.G, currentNodeColor.B);
                
                if (state.CoreDiffuse != null && state.CoreEmissive != null)
                {
                    state.CoreDiffuse.Color = Color.FromArgb(224, (byte)(currentNodeColor.R/4), (byte)(currentNodeColor.G/4), (byte)(currentNodeColor.B/4));
                    state.CoreEmissive.Color = Color.FromArgb(62, currentNodeColor.R, currentNodeColor.G, currentNodeColor.B);
                }
                
                if (state.ScannerDiffuse != null && state.ScannerEmissive != null)
                {
                    state.ScannerDiffuse.Color = Color.FromArgb(102, currentNodeColor.R, currentNodeColor.G, currentNodeColor.B);
                    state.ScannerEmissive.Color = Color.FromArgb(166, currentNodeColor.R, currentNodeColor.G, currentNodeColor.B);
                }

                state.Label.Text = node.Node.Name;
                state.Label.Foreground = new SolidColorBrush(currentNodeColor);
                pointersChanged = true;
            }

            // Update label position
            double topY = state.IsDir ? 6.0 * state.Scale.ScaleY : 1.2 * state.Scale.ScaleY;
            state.Label.Position = new Point3D(state.Translate.OffsetX, topY + 1.8, state.Translate.OffsetZ);

            // Pulse emissive color of the tower
            double wave = 0.6 + 0.4 * Math.Sin(_animationTime * 4.0 + node.X);
            byte emissiveAlpha = (byte)(node.IsCurrentDir ? 110 * wave : 44);
            
            state.TowerEmissive.Color = Color.FromArgb(emissiveAlpha, state.BaseColor.R, state.BaseColor.G, state.BaseColor.B);

            // Animate scanner
            if (state.ScannerTranslate != null)
            {
                // Move up and down smoothly between 0 and 6
                double scannerWave = (Math.Sin(_animationTime * 2.0 + node.X) + 1.0) / 2.0; // 0.0 to 1.0
                state.ScannerTranslate.OffsetY = scannerWave * 6.0;
            }
        }

        if (pointersChanged) RefreshPointerLines();
    }

    private void RefreshPointerLines()
    {
        var points = new Point3DCollection();
        foreach (var state in _nodeVisuals.Values)
        {
            double topY = state.IsDir ? 6.0 * state.Scale.ScaleY : 1.2 * state.Scale.ScaleY;
            points.Add(new Point3D(state.Translate.OffsetX, topY, state.Translate.OffsetZ));
            points.Add(new Point3D(state.Translate.OffsetX, topY + 1.5, state.Translate.OffsetZ));
        }
        _pointerLinesVisual.Points = points;
    }

    private static Color ParseColor(string hex, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return fallback; }
    }

    private sealed class NodeVisualState
    {
        public VisualNode Node { get; }
        public ModelVisual3D Visual { get; }
        public BillboardTextVisual3D Label { get; }
        public ScaleTransform3D Scale { get; }
        public TranslateTransform3D Translate { get; }
        public SolidColorBrush TowerDiffuse { get; }
        public SolidColorBrush TowerEmissive { get; }
        public SolidColorBrush? CoreDiffuse { get; }
        public SolidColorBrush? CoreEmissive { get; }
        public SolidColorBrush? ScannerDiffuse { get; }
        public SolidColorBrush? ScannerEmissive { get; }
        public Color BaseColor { get; set; }
        public bool IsDir { get; }
        public TranslateTransform3D? ScannerTranslate { get; }

        public NodeVisualState(VisualNode node, ModelVisual3D visual, BillboardTextVisual3D label, ScaleTransform3D scale, TranslateTransform3D translate, SolidColorBrush towerDiffuse, SolidColorBrush towerEmissive, SolidColorBrush? coreDiffuse, SolidColorBrush? coreEmissive, SolidColorBrush? scannerDiffuse, SolidColorBrush? scannerEmissive, Color baseColor, bool isDir, TranslateTransform3D? scannerTranslate)
        {
            Node = node;
            Visual = visual;
            Label = label;
            Scale = scale;
            Translate = translate;
            TowerDiffuse = towerDiffuse;
            TowerEmissive = towerEmissive;
            CoreDiffuse = coreDiffuse;
            CoreEmissive = coreEmissive;
            ScannerDiffuse = scannerDiffuse;
            ScannerEmissive = scannerEmissive;
            BaseColor = baseColor;
            IsDir = isDir;
            ScannerTranslate = scannerTranslate;
        }
    }
}
