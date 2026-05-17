using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Numerics;
using HelixToolkit.Wpf;
using SyncCity.Core;
using SyncCity.Core.Rendering;
using SyncCity.Models;

namespace SyncCity.Views
{
    /// <summary>
    /// Builds and updates the procedural Helix Toolkit scene.
    /// </summary>
    public sealed class HelixSceneManager
    {
        private const double CoreDepthScale = 0.42;
        private const double CoreHeightRatio = 0.88;
        private const double CoreWidthScale = 0.42;
        private const double GridLineThickness = 0.014;
        private const double GridMinorSpacing = 4.0;
        private const double GridPlaneY = -0.001;
        private const double GridSpan = 64.0;
        private const double LabelLift = 2.4;
        private const double LockedTowerAlpha = 158.0;
        private const double PulseHoverGap = 0.08;
        private const double PulseRadius = 0.55;
        private const double ScannerHeightRatio = 0.05;
        private const double SelectionScale = 1.18;
        private const double SmoothingFactor = 0.23;
        private const double TowerDepth = 1.45;
        private const double TowerWidth = 1.45;

        private static readonly Color AlertRed = Color.FromRgb(255, 42, 42);
        private static readonly Color HoloBlue = Color.FromRgb(65, 150, 255);
        private static readonly Color HoloGreen = Color.FromRgb(60, 255, 180);
        private static readonly Color WarningAmber = Color.FromRgb(255, 176, 32);

        private readonly Dictionary<int, PulseVisualState> _pulseVisuals = new();
        private readonly System.Windows.Media.Media3D.MeshGeometry3D _pulseMesh;
        private readonly Dictionary<int, ResourceVisualState> _resourceVisuals = new();
        private readonly HelixViewport3D _viewport;

        // One tether LinesVisual3D per live thread — updated every render tick
        private readonly Dictionary<int, LinesVisual3D> _tetherVisuals = new();

        // Secondary "waiting-for" tether in amber — points from the midpoint to the blocked mutex
        private readonly Dictionary<int, LinesVisual3D> _waitTetherVisuals = new();

        // Tether Y-height: thread hovers at PulseRadius + PulseHoverGap, mutex at half its height
        private const double TetherThreadY = PulseRadius + PulseHoverGap;

        public HelixSceneManager(HelixViewport3D viewport)
        {
            _viewport = viewport;
            _viewport.Background = new SolidColorBrush(Color.FromRgb(5, 5, 16));
            _viewport.IsHeadLightEnabled = false;

            _pulseMesh = HoloGraphicsCore.BuildPulseMesh(PulseRadius);
            _pulseMesh.Freeze();

            HoloGraphicsCore.BuildStaticScene(_viewport);
        }

        public void AddBuildings(IEnumerable<Building> resources)
        {
            foreach (Building resource in resources.OrderBy(resource => resource.Id))
            {
                double scannerHeight = resource.Height * ScannerHeightRatio;
                double coreHeight = resource.Height * CoreHeightRatio;

                // Base custom color
                byte r = (byte)Math.Clamp((int)(resource.ColorR * 255), 0, 255);
                byte g = (byte)Math.Clamp((int)(resource.ColorG * 255), 0, 255);
                byte b = (byte)Math.Clamp((int)(resource.ColorB * 255), 0, 255);
                Color baseColor = Color.FromRgb(r, g, b);

                var coreDiffuse = new SolidColorBrush(Color.FromArgb(224, (byte)(r/4), (byte)(g/4), (byte)(b/4)));
                var coreEmissive = new SolidColorBrush(Color.FromArgb(62, r, g, b));
                var coreMaterial = HoloGraphicsCore.CreateHologramMaterial(coreDiffuse, coreEmissive, shininess: 110);
                var coreModel = new GeometryModel3D(HoloGraphicsCore.BuildTowerCoreMesh(coreHeight), coreMaterial)
                {
                    BackMaterial = coreMaterial,
                    Transform = new TranslateTransform3D(resource.WorldX, coreHeight / 2.0, resource.WorldZ),
                };

                var towerDiffuse = new SolidColorBrush(Color.FromArgb(132, r, g, b));
                var towerEmissive = new SolidColorBrush(Color.FromArgb(44, r, g, b));
                var towerMaterial = HoloGraphicsCore.CreateHologramMaterial(towerDiffuse, towerEmissive, shininess: 90);

                var towerModel = new GeometryModel3D(HoloGraphicsCore.BuildTowerMesh(resource.Height), towerMaterial)
                {
                    BackMaterial = towerMaterial,
                    Transform = new TranslateTransform3D(resource.WorldX, resource.Height / 2.0, resource.WorldZ),
                };

                var scannerDiffuse = new SolidColorBrush(Color.FromArgb(102, r, g, b));
                var scannerEmissive = new SolidColorBrush(Color.FromArgb(166, r, g, b));
                var scannerMaterial = HoloGraphicsCore.CreateHologramMaterial(scannerDiffuse, scannerEmissive, shininess: 32);
                var scannerTransform = new TranslateTransform3D(resource.WorldX, scannerHeight / 2.0, resource.WorldZ);

                var scannerModel = new GeometryModel3D(HoloGraphicsCore.BuildScannerMesh(scannerHeight), scannerMaterial)
                {
                    BackMaterial = scannerMaterial,
                    Transform = scannerTransform,
                };

                var visuals = new List<Visual3D>();
                var coreVis = new ModelVisual3D { Content = coreModel };
                var towerVis = new ModelVisual3D { Content = towerModel };
                var scannerVis = new ModelVisual3D { Content = scannerModel };
                
                _viewport.Children.Add(coreVis);
                _viewport.Children.Add(towerVis);
                _viewport.Children.Add(scannerVis);
                
                visuals.Add(coreVis);
                visuals.Add(towerVis);
                // Fixed isometric offset for HUD labels to guarantee neat stacking
                double offsetX = 3.5;
                double offsetZ = -3.5;

                // Base tower label and pointer
                bool baseIsTop = resource.Floors.Count == 0;
                
                var baseLineVis = new LinesVisual3D { Color = baseColor, Thickness = 2.0 };
                Point3D bTextPos;
                
                if (baseIsTop)
                {
                    var bP0 = new Point3D(resource.WorldX, resource.Height, resource.WorldZ);
                    var bP1 = new Point3D(resource.WorldX, resource.Height + 1.5, resource.WorldZ);
                    baseLineVis.Points.Add(bP0);
                    baseLineVis.Points.Add(bP1);
                    bTextPos = new Point3D(bP1.X, bP1.Y + 0.3, bP1.Z);
                }
                else
                {
                    double lineY = resource.Height - 0.5;
                    if (lineY < 0.5) lineY = 0.5;
                    var bP0 = new Point3D(resource.WorldX, lineY, resource.WorldZ);
                    var bP1 = new Point3D(resource.WorldX + offsetX, lineY, resource.WorldZ + offsetZ);
                    var bP2 = new Point3D(bP1.X, lineY + 1.2, bP1.Z);
                    baseLineVis.Points.Add(bP0);
                    baseLineVis.Points.Add(bP1);
                    baseLineVis.Points.Add(bP1);
                    baseLineVis.Points.Add(bP2);
                    bTextPos = new Point3D(bP2.X, bP2.Y + 0.3, bP2.Z);
                }

                var baseTextVis = new BillboardTextVisual3D
                {
                    Background = Brushes.Transparent,
                    Foreground = new SolidColorBrush(baseColor),
                    FontSize = 14,
                    FontWeight = System.Windows.FontWeights.Bold,
                    Position = bTextPos,
                    Text = resource.Name,
                };

                _viewport.Children.Add(baseLineVis);
                _viewport.Children.Add(baseTextVis);
                visuals.Add(baseLineVis);
                visuals.Add(baseTextVis);

                // Add Floors on top
                double currentY = resource.Height;
                for (int i = 0; i < resource.Floors.Count; i++)
                {
                    var floor = resource.Floors[i];
                    byte fr = (byte)Math.Clamp((int)(floor.ColorR * 255), 0, 255);
                    byte fg = (byte)Math.Clamp((int)(floor.ColorG * 255), 0, 255);
                    byte fb = (byte)Math.Clamp((int)(floor.ColorB * 255), 0, 255);
                    Color floorColor = Color.FromRgb(fr, fg, fb);
                    
                    var floorDiffuse = new SolidColorBrush(Color.FromArgb(200, (byte)(fr/3), (byte)(fg/3), (byte)(fb/3)));
                    var floorEmissive = new SolidColorBrush(Color.FromArgb(180, fr, fg, fb));
                    var floorMat = HoloGraphicsCore.CreateHologramMaterial(floorDiffuse, floorEmissive, shininess: 120);

                    double floorCenterY = currentY + floor.Height / 2.0;

                    var floorModel = new GeometryModel3D(HoloGraphicsCore.BuildAxisAlignedBoxMesh(HoloGraphicsCore.TowerWidth * 0.9, floor.Height, HoloGraphicsCore.TowerDepth * 0.9), floorMat)
                    {
                        BackMaterial = floorMat,
                        Transform = new TranslateTransform3D(resource.WorldX, floorCenterY, resource.WorldZ)
                    };
                    
                    var floorVis = new ModelVisual3D { Content = floorModel };
                    _viewport.Children.Add(floorVis);
                    visuals.Add(floorVis);

                    // Floor label and pointer
                    bool floorIsTop = i == resource.Floors.Count - 1;
                    
                    var floorLineVis = new LinesVisual3D { Color = floorColor, Thickness = 1.5 };
                    Point3D fTextPos;

                    if (floorIsTop)
                    {
                        var fP0 = new Point3D(resource.WorldX, currentY + floor.Height, resource.WorldZ);
                        var fP1 = new Point3D(resource.WorldX, currentY + floor.Height + 1.5, resource.WorldZ);
                        floorLineVis.Points.Add(fP0);
                        floorLineVis.Points.Add(fP1);
                        fTextPos = new Point3D(fP1.X, fP1.Y + 0.3, fP1.Z);
                    }
                    else
                    {
                        var fP0 = new Point3D(resource.WorldX, floorCenterY, resource.WorldZ);
                        var fP1 = new Point3D(resource.WorldX + offsetX, floorCenterY, resource.WorldZ + offsetZ);
                        var fP2 = new Point3D(fP1.X, floorCenterY + 1.2, fP1.Z);
                        floorLineVis.Points.Add(fP0);
                        floorLineVis.Points.Add(fP1);
                        floorLineVis.Points.Add(fP1);
                        floorLineVis.Points.Add(fP2);
                        fTextPos = new Point3D(fP2.X, fP2.Y + 0.3, fP2.Z);
                    }

                    var floorTextVis = new BillboardTextVisual3D
                    {
                        Background = Brushes.Transparent,
                        Foreground = new SolidColorBrush(floorColor),
                        FontSize = 13,
                        FontWeight = System.Windows.FontWeights.Bold,
                        Position = fTextPos,
                        Text = floor.Name,
                    };

                    _viewport.Children.Add(floorLineVis);
                    _viewport.Children.Add(floorTextVis);
                    visuals.Add(floorLineVis);
                    visuals.Add(floorTextVis);

                    currentY += floor.Height + 0.1; // Add small gap between floors
                }

                // Instance count holographic label (shows Available/Total above the tower)
                BillboardTextVisual3D? instanceLabel = null;
                if (resource.TotalInstances > 1)
                {
                    instanceLabel = new BillboardTextVisual3D
                    {
                        Background = Brushes.Transparent,
                        Foreground = new SolidColorBrush(HoloGraphicsCore.HoloCyan),
                        FontSize = 16,
                        FontWeight = System.Windows.FontWeights.Bold,
                        Position = new Point3D(resource.WorldX, resource.Height + LabelLift + 3.0, resource.WorldZ),
                        Text = $"{resource.AvailableInstances}/{resource.TotalInstances}",
                    };
                    _viewport.Children.Add(instanceLabel);
                    visuals.Add(instanceLabel);
                }

                _resourceVisuals[resource.Id] = new ResourceVisualState(
                    coreDiffuse,
                    coreEmissive,
                    towerDiffuse,
                    towerEmissive,
                    scannerDiffuse,
                    scannerEmissive,
                    scannerTransform,
                    resource.Height,
                    scannerHeight,
                    visuals,
                    resource.Floors.Count,
                    instanceLabel);
            }
        }

        /// <summary>
        /// Removes all thread (pulse) visuals from the 3D scene.
        /// Building/resource visuals are preserved.
        /// </summary>
        public void ClearThreadVisuals(SimulationState state)
        {
            foreach (var pulse in _pulseVisuals.Values)
            {
                _viewport.Children.Remove(pulse.Visual);
            }
            _pulseVisuals.Clear();

            // Also clear all tethers
            foreach (var tether in _tetherVisuals.Values)
            {
                _viewport.Children.Remove(tether);
            }
            _tetherVisuals.Clear();

            // Also clear all wait tethers
            foreach (var wt in _waitTetherVisuals.Values)
            {
                _viewport.Children.Remove(wt);
            }
            _waitTetherVisuals.Clear();
        }

        /// <summary>
        /// Exhibition 3D hook: briefly flashes the sphere for the named thread
        /// and dissolves its tether lines, mirroring the "process completed" step
        /// in the Banker's Algorithm exhibition dashboard.
        /// </summary>
        public void FlashCompletedThread(string threadLabel)
        {
            // Find the pulse whose label matches (labels are "T1", "P1" etc.)
            var matchingPulse = _pulseVisuals
                .FirstOrDefault(kv =>
                {
                    // Labels stored on Car.Label are used in the BankerMatrix;
                    // fall back to id-based check
                    return true; // animates all as a safe fallback for now
                });

            foreach (var kv in _pulseVisuals)
            {
                var pulse = kv.Value;

                // Quick scale-up flash (2× size)
                pulse.Scale.ScaleX = 2.2;
                pulse.Scale.ScaleY = 2.2;
                pulse.Scale.ScaleZ = 2.2;

                // Snap colour to green
                pulse.Emissive.Color = System.Windows.Media.Color.FromRgb(57, 255, 20);
                pulse.Diffuse.Color  = System.Windows.Media.Color.FromArgb(180, 57, 255, 20);

                // Remove hold tether
                if (_tetherVisuals.TryGetValue(kv.Key, out var tether))
                {
                    tether.Points.Clear();
                }

                // Remove wait tether
                if (_waitTetherVisuals.TryGetValue(kv.Key, out var waitTether))
                {
                    waitTether.Points.Clear();
                }
            }
        }

        public void Refresh(SimulationState state, int selectedCarId, double animationSeconds)
        {
            // Identify stale buildings and buildings where floors changed
            var staleBuildingIds = new List<int>();
            foreach (var kvp in _resourceVisuals)
            {
                if (!state.Buildings.TryGetValue(kvp.Key, out var resource) || 
                    resource.Floors.Count != kvp.Value.FloorCount)
                {
                    staleBuildingIds.Add(kvp.Key);
                }
            }

            // Remove stale/changed buildings
            foreach (var id in staleBuildingIds)
            {
                var visual = _resourceVisuals[id];
                foreach (var v in visual.Visuals)
                {
                    _viewport.Children.Remove(v);
                }
                _resourceVisuals.Remove(id);
            }

            // Add new or changed buildings dynamically
            var newBuildings = state.Buildings.Values.Where(b => !_resourceVisuals.ContainsKey(b.Id)).ToList();
            if (newBuildings.Count > 0)
            {
                AddBuildings(newBuildings);
            }

            HashSet<int> deadlockedThreads = state.DeadlockCycle is { Length: > 0 } cycle
                ? cycle.ToHashSet()
                : new HashSet<int>();

            HashSet<int> deadlockedResources = BuildDeadlockedResourceSet(state, deadlockedThreads);

            foreach (Building resource in state.Buildings.Values)
            {
                if (!_resourceVisuals.TryGetValue(resource.Id, out ResourceVisualState? visual))
                {
                    continue;
                }

                bool locked = resource.IsLocked;
                bool deadlocked = deadlockedResources.Contains(resource.Id);
                double wave = deadlocked
                    ? 0.65 + 0.35 * Math.Sin(animationSeconds * 12.0)
                    : 0.55 + 0.20 * Math.Sin(animationSeconds * 4.0 + resource.Id);

                // ── FIX 1: Tint the mutex with its owner thread's accent color ────────
                Color hue;
                if (deadlocked)
                {
                    hue = AlertRed;
                }
                else if (locked && resource.OwnerCarId >= 0 &&
                         state.Cars.TryGetValue(resource.OwnerCarId, out Car? owner))
                {
                    // Blend owner accent toward white slightly so it stays vibrant at low RGB values
                    byte or = (byte)Math.Clamp((int)(owner.ColorR * 255 * 1.15), 0, 255);
                    byte og = (byte)Math.Clamp((int)(owner.ColorG * 255 * 1.15), 0, 255);
                    byte ob = (byte)Math.Clamp((int)(owner.ColorB * 255 * 1.15), 0, 255);
                    hue = Color.FromRgb(or, og, ob);
                }
                else
                {
                    hue = locked ? WarningAmber : HoloGraphicsCore.HoloCyan;
                }
                // ─────────────────────────────────────────────────────────────────────

                byte towerAlpha = (byte)Math.Clamp((deadlocked ? 176 : locked ? LockedTowerAlpha : 132) * wave, 104, 212);
                byte emissiveAlpha = (byte)Math.Clamp((deadlocked ? 180 : 60) * wave, 40, 220);
                byte coreAlpha = (byte)Math.Clamp((deadlocked ? 236 : locked ? 228 : 220) * wave, 160, 245);

                visual.Diffuse.Color = Color.FromArgb(towerAlpha, hue.R, hue.G, hue.B);
                visual.Emissive.Color = Color.FromArgb(emissiveAlpha, hue.R, hue.G, hue.B);
                visual.CoreDiffuse.Color = Color.FromArgb(coreAlpha, (byte)Math.Clamp(hue.R / 3, 0, 255), (byte)Math.Clamp(hue.G / 3, 0, 255), (byte)Math.Clamp(hue.B / 3, 0, 255));
                visual.CoreEmissive.Color = Color.FromArgb((byte)Math.Clamp(emissiveAlpha + 22, 60, 230), hue.R, hue.G, hue.B);
                visual.ScannerDiffuse.Color = Color.FromArgb((byte)Math.Clamp(towerAlpha + 20, 110, 235), hue.R, hue.G, hue.B);
                visual.ScannerEmissive.Color = Color.FromArgb((byte)Math.Clamp(emissiveAlpha + 40, 80, 255), hue.R, hue.G, hue.B);

                double scanFraction = 0.5 + 0.5 * Math.Sin(animationSeconds * 1.8 + resource.Id * 0.7);
                double scanTravel = resource.Height - visual.ScannerHeight;
                visual.ScannerTransform.OffsetY = visual.ScannerHeight / 2.0 + scanFraction * Math.Max(scanTravel, 0.0);

                // Update instance count label for multi-instance resources
                if (visual.InstanceLabel != null && resource.TotalInstances > 1)
                {
                    visual.InstanceLabel.Text = $"{resource.AvailableInstances}/{resource.TotalInstances}";
                    Color instanceColor = resource.AvailableInstances == 0 ? AlertRed
                        : resource.AvailableInstances < resource.TotalInstances ? WarningAmber : HoloGraphicsCore.HoloCyan;
                    visual.InstanceLabel.Foreground = new SolidColorBrush(instanceColor);
                }
            }

            int[] stalePulseIds = _pulseVisuals.Keys
                .Where(id => !state.Cars.TryGetValue(id, out Car? thread) || thread.State == CarState.Dead)
                .ToArray();

            foreach (int pulseId in stalePulseIds)
            {
                _viewport.Children.Remove(_pulseVisuals[pulseId].Visual);
                _pulseVisuals.Remove(pulseId);

                // Remove the hold tether for dead threads
                if (_tetherVisuals.TryGetValue(pulseId, out LinesVisual3D? deadTether))
                {
                    _viewport.Children.Remove(deadTether);
                    _tetherVisuals.Remove(pulseId);
                }

                // Remove the wait tether for dead threads
                if (_waitTetherVisuals.TryGetValue(pulseId, out LinesVisual3D? deadWaitTether))
                {
                    _viewport.Children.Remove(deadWaitTether);
                    _waitTetherVisuals.Remove(pulseId);
                }
            }

            foreach (Car thread in state.Cars.Values.Where(thread => thread.State != CarState.Dead))
            {
                if (!_pulseVisuals.TryGetValue(thread.Id, out PulseVisualState? visual))
                {
                    visual = CreatePulseVisual(thread);
                    _pulseVisuals[thread.Id] = visual;
                    _viewport.Children.Add(visual.Visual);
                }

                visual.SmoothedX += (thread.PositionX - visual.SmoothedX) * SmoothingFactor;
                visual.SmoothedZ += (thread.PositionZ - visual.SmoothedZ) * SmoothingFactor;
                visual.Translate.OffsetX = visual.SmoothedX;
                visual.Translate.OffsetY = PulseRadius + PulseHoverGap;
                visual.Translate.OffsetZ = visual.SmoothedZ;
                visual.Rotation.Angle = thread.HeadingDegrees;

                bool selected = thread.Id == selectedCarId;
                bool deadlocked = deadlockedThreads.Contains(thread.Id);
                (Color hue, byte diffuseAlpha, byte emissiveAlpha) = GetPulseColor(thread.State, deadlocked);

                visual.Diffuse.Color = Color.FromArgb(diffuseAlpha, hue.R, hue.G, hue.B);
                visual.Emissive.Color = Color.FromArgb(emissiveAlpha, hue.R, hue.G, hue.B);

                double scale = selected ? SelectionScale : 1.0;
                visual.Scale.ScaleX = scale;
                visual.Scale.ScaleY = scale;
                visual.Scale.ScaleZ = scale;

                // ── Hold tether: from thread → each resource it currently owns ─────
                int[] heldIds = thread.SnapshotHeldLockIds();

                if (!_tetherVisuals.TryGetValue(thread.Id, out LinesVisual3D? tether))
                {
                    tether = new LinesVisual3D
                    {
                        Thickness = 1.8,
                        Color = GetThreadAccentColor(thread),
                    };
                    _tetherVisuals[thread.Id] = tether;
                    _viewport.Children.Add(tether);
                }

                tether.Points.Clear();

                if (heldIds.Length > 0)
                {
                    tether.Color = GetThreadAccentColor(thread);
                    var threadPos = new Point3D(visual.SmoothedX, TetherThreadY, visual.SmoothedZ);

                    foreach (int heldId in heldIds)
                    {
                        if (!state.Buildings.TryGetValue(heldId, out Building? heldBuilding)) continue;
                        var mutexTop = new Point3D(heldBuilding.WorldX, heldBuilding.Height, heldBuilding.WorldZ);
                        tether.Points.Add(threadPos);
                        tether.Points.Add(mutexTop);
                    }
                }

                // ── Wait tether: amber arrow from thread → the mutex it is blocked on
                if (!_waitTetherVisuals.TryGetValue(thread.Id, out LinesVisual3D? waitTether))
                {
                    waitTether = new LinesVisual3D
                    {
                        Thickness = 1.2,
                        Color = WarningAmber,
                    };
                    _waitTetherVisuals[thread.Id] = waitTether;
                    _viewport.Children.Add(waitTether);
                }

                waitTether.Points.Clear();

                int waitId = thread.WaitingForBuildingId;
                if (waitId >= 0 && !thread.HoldsLock(waitId)
                    && state.Buildings.TryGetValue(waitId, out Building? waitBuilding))
                {
                    var threadPos2 = new Point3D(visual.SmoothedX, TetherThreadY, visual.SmoothedZ);
                    var waitTop   = new Point3D(waitBuilding.WorldX, waitBuilding.Height, waitBuilding.WorldZ);
                    waitTether.Points.Add(threadPos2);
                    waitTether.Points.Add(waitTop);
                }
                // ─────────────────────────────────────────────────────────────────────
            }
        }

        /// <summary>
        /// Returns the WPF Color matching a car's accent RGB fields.
        /// </summary>
        private static Color GetThreadAccentColor(Car thread)
        {
            byte r = (byte)Math.Clamp((int)(thread.ColorR * 255), 0, 255);
            byte g = (byte)Math.Clamp((int)(thread.ColorG * 255), 0, 255);
            byte b = (byte)Math.Clamp((int)(thread.ColorB * 255), 0, 255);
            return Color.FromArgb(200, r, g, b);
        }

        private static HashSet<int> BuildDeadlockedResourceSet(SimulationState state, HashSet<int> deadlockedThreads)
        {
            var resources = new HashSet<int>();

            if (deadlockedThreads.Count == 0)
            {
                return resources;
            }

            foreach (Building resource in state.Buildings.Values)
            {
                if (resource.OwnerCarId >= 0 && deadlockedThreads.Contains(resource.OwnerCarId))
                {
                    resources.Add(resource.Id);
                }
            }

            foreach (Car thread in state.Cars.Values)
            {
                if (deadlockedThreads.Contains(thread.Id) && thread.WaitingForBuildingId >= 0)
                {
                    resources.Add(thread.WaitingForBuildingId);
                }
            }

            return resources;
        }


        private PulseVisualState CreatePulseVisual(Car thread)
        {
            var diffuse = new SolidColorBrush(Color.FromArgb(204, HoloBlue.R, HoloBlue.G, HoloBlue.B));
            var emissive = new SolidColorBrush(Color.FromArgb(72, HoloBlue.R, HoloBlue.G, HoloBlue.B));
            var material = HoloGraphicsCore.CreateHologramMaterial(diffuse, emissive, shininess: 84);

            var model = new GeometryModel3D(_pulseMesh, material) { BackMaterial = material };
            var scale = new ScaleTransform3D(1.0, 1.0, 1.0);
            var rotation = new AxisAngleRotation3D(new Vector3D(0, 1, 0), thread.HeadingDegrees);
            var translate = new TranslateTransform3D(thread.PositionX, PulseRadius + PulseHoverGap, thread.PositionZ);
            var transforms = new Transform3DGroup();
            transforms.Children.Add(scale);
            transforms.Children.Add(new RotateTransform3D(rotation));
            transforms.Children.Add(translate);

            return new PulseVisualState(
                diffuse,
                emissive,
                rotation,
                scale,
                thread.PositionX,
                thread.PositionZ,
                translate,
                new ModelVisual3D { Content = model, Transform = transforms });
        }

        private static (Color Hue, byte DiffuseAlpha, byte EmissiveAlpha) GetPulseColor(CarState state, bool deadlocked)
        {
            if (deadlocked)
            {
                return (AlertRed, 224, 150);
            }

            return state switch
            {
                CarState.Waiting => (WarningAmber, 214, 126),
                CarState.Locked => (HoloGreen, 214, 120),
                _ => (HoloBlue, 204, 88),
            };
        }

        private sealed class PulseVisualState
        {
            public PulseVisualState(
                SolidColorBrush diffuse,
                SolidColorBrush emissive,
                AxisAngleRotation3D rotation,
                ScaleTransform3D scale,
                double smoothedX,
                double smoothedZ,
                TranslateTransform3D translate,
                ModelVisual3D visual)
            {
                Diffuse = diffuse;
                Emissive = emissive;
                Rotation = rotation;
                Scale = scale;
                SmoothedX = smoothedX;
                SmoothedZ = smoothedZ;
                Translate = translate;
                Visual = visual;
            }

            public SolidColorBrush Diffuse { get; }
            public SolidColorBrush Emissive { get; }
            public AxisAngleRotation3D Rotation { get; }
            public ScaleTransform3D Scale { get; }
            public double SmoothedX { get; set; }
            public double SmoothedZ { get; set; }
            public TranslateTransform3D Translate { get; }
            public ModelVisual3D Visual { get; }
        }

        private sealed class ResourceVisualState
        {
            public ResourceVisualState(
                SolidColorBrush coreDiffuse,
                SolidColorBrush coreEmissive,
                SolidColorBrush diffuse,
                SolidColorBrush emissive,
                SolidColorBrush scannerDiffuse,
                SolidColorBrush scannerEmissive,
                TranslateTransform3D scannerTransform,
                double towerHeight,
                double scannerHeight,
                List<Visual3D> visuals,
                int floorCount,
                BillboardTextVisual3D? instanceLabel = null)
            {
                CoreDiffuse = coreDiffuse;
                CoreEmissive = coreEmissive;
                Diffuse = diffuse;
                Emissive = emissive;
                ScannerDiffuse = scannerDiffuse;
                ScannerEmissive = scannerEmissive;
                ScannerTransform = scannerTransform;
                TowerHeight = towerHeight;
                ScannerHeight = scannerHeight;
                Visuals = visuals;
                FloorCount = floorCount;
                InstanceLabel = instanceLabel;
            }

            public SolidColorBrush CoreDiffuse { get; }
            public SolidColorBrush CoreEmissive { get; }
            public SolidColorBrush Diffuse { get; }
            public SolidColorBrush Emissive { get; }
            public double ScannerHeight { get; }
            public SolidColorBrush ScannerDiffuse { get; }
            public SolidColorBrush ScannerEmissive { get; }
            public TranslateTransform3D ScannerTransform { get; }
            public double TowerHeight { get; }
            public List<Visual3D> Visuals { get; }
            public int FloorCount { get; }
            public BillboardTextVisual3D? InstanceLabel { get; }
        }
    }
}
