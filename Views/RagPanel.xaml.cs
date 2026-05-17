using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SyncCity.Core;
using SyncCity.Models;

namespace SyncCity.Views
{
    /// <summary>
    /// Draws a 2D Resource Allocation Graph on a WPF Canvas.
    /// Threads = circles (left), Resources = rectangles (right).
    /// Arrows: Thread→Resource (requesting), Resource→Thread (assigned/held).
    /// Cycle edges in red.
    /// </summary>
    public partial class RagPanel : UserControl
    {
        private SimulationState? _state;

        private static readonly Color ThreadColor = (Color)ColorConverter.ConvertFromString("#41A0FF")!;
        private static readonly Color ResourceColor = (Color)ColorConverter.ConvertFromString("#00E5FF")!;
        private static readonly Color HeldArrowColor = (Color)ColorConverter.ConvertFromString("#69F0AE")!;
        private static readonly Color WaitArrowColor = (Color)ColorConverter.ConvertFromString("#FFB74D")!;
        private static readonly Color DeadlockColor = (Color)ColorConverter.ConvertFromString("#FF5252")!;
        private static readonly Color LabelColor = (Color)ColorConverter.ConvertFromString("#C8E8F7")!;

        private const double NodeRadius = 16;
        private const double ResourceSize = 28;
        private const double ArrowHeadSize = 8;

        public RagPanel()
        {
            InitializeComponent();
        }

        public void SetState(SimulationState state)
        {
            _state = state;
        }

        public void RefreshGraph()
        {
            if (_state == null) return;
            RagCanvas.Children.Clear();

            double canvasWidth = RagCanvas.ActualWidth;
            double canvasHeight = RagCanvas.ActualHeight;
            if (canvasWidth < 10 || canvasHeight < 10) return;

            // Collect live threads and locked/used resources
            var threads = _state.Cars.Values
                .Where(c => c.State != CarState.Dead)
                .OrderBy(c => c.Id)
                .ToList();

            // Only show resources that are locked or being waited on
            var activeResourceIds = new HashSet<int>();
            foreach (var t in threads)
            {
                foreach (var held in t.SnapshotHeldLockIds())
                    activeResourceIds.Add(held);
                if (t.WaitingForBuildingId >= 0)
                    activeResourceIds.Add(t.WaitingForBuildingId);
            }

            var resources = _state.Buildings.Values
                .Where(b => activeResourceIds.Contains(b.Id))
                .OrderBy(b => b.Id)
                .ToList();

            // Show all live threads even if no resources are active yet
            if (threads.Count == 0)
            {
                DrawEmptyMessage(canvasWidth, canvasHeight);
                return;
            }

            // Deadlock set
            var deadlockedIds = new HashSet<int>();
            if (_state.DeadlockCycle != null)
                foreach (var id in _state.DeadlockCycle)
                    deadlockedIds.Add(id);

            // Layout: threads on left column, resources on right column
            double leftX = canvasWidth * 0.25;
            double rightX = canvasWidth * 0.75;
            double topMargin = 30;
            double usableHeight = canvasHeight - topMargin * 2;

            // Position threads
            var threadPositions = new Dictionary<int, Point>();
            for (int i = 0; i < threads.Count; i++)
            {
                double y = threads.Count == 1
                    ? canvasHeight / 2
                    : topMargin + (usableHeight * i / (threads.Count - 1));
                threadPositions[threads[i].Id] = new Point(leftX, y);
            }

            // Position resources
            var resourcePositions = new Dictionary<int, Point>();
            for (int i = 0; i < resources.Count; i++)
            {
                double y = resources.Count == 1
                    ? canvasHeight / 2
                    : topMargin + (usableHeight * i / (resources.Count - 1));
                resourcePositions[resources[i].Id] = new Point(rightX, y);
            }

            // Draw edges first (behind nodes)
            foreach (var thread in threads)
            {
                if (!threadPositions.TryGetValue(thread.Id, out var tPos)) continue;

                // Held locks: Resource → Thread (green arrow)
                foreach (int heldId in thread.SnapshotHeldLockIds())
                {
                    if (!resourcePositions.TryGetValue(heldId, out var rPos)) continue;
                    bool inCycle = deadlockedIds.Contains(thread.Id);
                    Color edgeColor = inCycle ? DeadlockColor : HeldArrowColor;
                    DrawArrow(rPos, tPos, edgeColor, inCycle ? 2.5 : 1.5);
                }

                // Waiting for: Thread → Resource (yellow/red arrow)
                if (thread.WaitingForBuildingId >= 0 &&
                    resourcePositions.TryGetValue(thread.WaitingForBuildingId, out var waitPos))
                {
                    bool inCycle = deadlockedIds.Contains(thread.Id);
                    Color edgeColor = inCycle ? DeadlockColor : WaitArrowColor;
                    DrawArrow(tPos, waitPos, edgeColor, inCycle ? 2.5 : 1.5);
                }
            }

            // Draw thread nodes (circles)
            foreach (var thread in threads)
            {
                if (!threadPositions.TryGetValue(thread.Id, out var pos)) continue;
                bool inCycle = deadlockedIds.Contains(thread.Id);
                Color nodeColor = inCycle ? DeadlockColor : ThreadColor;
                DrawCircle(pos, NodeRadius, nodeColor, thread.Label);
            }

            // Draw resource nodes (rectangles)
            foreach (var resource in resources)
            {
                if (!resourcePositions.TryGetValue(resource.Id, out var pos)) continue;
                bool inCycle = deadlockedIds.Count > 0 && resource.OwnerCarId >= 0 && deadlockedIds.Contains(resource.OwnerCarId);
                Color nodeColor = inCycle ? DeadlockColor : ResourceColor;
                string label = resource.Name.Replace("MUTEX-", "M-");
                DrawRectangle(pos, ResourceSize, nodeColor, label);
            }

            // Legend
            DrawLegend(canvasWidth, canvasHeight);
        }

        private void DrawCircle(Point center, double radius, Color color, string label)
        {
            var ellipse = new Ellipse
            {
                Width = radius * 2,
                Height = radius * 2,
                Fill = new SolidColorBrush(Color.FromArgb(40, color.R, color.G, color.B)),
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 2,
            };
            Canvas.SetLeft(ellipse, center.X - radius);
            Canvas.SetTop(ellipse, center.Y - radius);
            RagCanvas.Children.Add(ellipse);

            var text = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10,
                Foreground = new SolidColorBrush(LabelColor),
                TextAlignment = TextAlignment.Center,
            };
            text.Measure(new Size(200, 200));
            Canvas.SetLeft(text, center.X - text.DesiredSize.Width / 2);
            Canvas.SetTop(text, center.Y - text.DesiredSize.Height / 2);
            RagCanvas.Children.Add(text);
        }

        private void DrawRectangle(Point center, double size, Color color, string label)
        {
            var rect = new Rectangle
            {
                Width = size,
                Height = size,
                Fill = new SolidColorBrush(Color.FromArgb(40, color.R, color.G, color.B)),
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 2,
                RadiusX = 3,
                RadiusY = 3,
            };
            Canvas.SetLeft(rect, center.X - size / 2);
            Canvas.SetTop(rect, center.Y - size / 2);
            RagCanvas.Children.Add(rect);

            var text = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9,
                Foreground = new SolidColorBrush(LabelColor),
                TextAlignment = TextAlignment.Center,
            };
            text.Measure(new Size(200, 200));
            Canvas.SetLeft(text, center.X - text.DesiredSize.Width / 2);
            Canvas.SetTop(text, center.Y - text.DesiredSize.Height / 2);
            RagCanvas.Children.Add(text);
        }

        private void DrawArrow(Point from, Point to, Color color, double thickness)
        {
            // Shorten the line to not overlap with nodes
            double dx = to.X - from.X;
            double dy = to.Y - from.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1) return;

            double nx = dx / len;
            double ny = dy / len;

            // Shrink from both ends
            double shrink = NodeRadius + 4;
            Point start = new(from.X + nx * shrink, from.Y + ny * shrink);
            Point end = new(to.X - nx * shrink, to.Y - ny * shrink);

            // Main line
            var line = new Line
            {
                X1 = start.X, Y1 = start.Y,
                X2 = end.X, Y2 = end.Y,
                Stroke = new SolidColorBrush(color),
                StrokeThickness = thickness,
            };
            RagCanvas.Children.Add(line);

            // Arrowhead
            double angle = Math.Atan2(end.Y - start.Y, end.X - start.X);
            double a1 = angle + Math.PI * 0.85;
            double a2 = angle - Math.PI * 0.85;

            var arrowHead = new Polygon
            {
                Points = new PointCollection
                {
                    end,
                    new Point(end.X + ArrowHeadSize * Math.Cos(a1), end.Y + ArrowHeadSize * Math.Sin(a1)),
                    new Point(end.X + ArrowHeadSize * Math.Cos(a2), end.Y + ArrowHeadSize * Math.Sin(a2)),
                },
                Fill = new SolidColorBrush(color),
            };
            RagCanvas.Children.Add(arrowHead);
        }

        private void DrawEmptyMessage(double width, double height)
        {
            var text = new TextBlock
            {
                Text = "No active threads.\nCreate threads to see the graph.",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(106, 145, 167)),
                TextAlignment = TextAlignment.Center,
            };
            text.Measure(new Size(width, height));
            Canvas.SetLeft(text, (width - text.DesiredSize.Width) / 2);
            Canvas.SetTop(text, (height - text.DesiredSize.Height) / 2);
            RagCanvas.Children.Add(text);
        }

        private void DrawLegend(double width, double height)
        {
            double y = height - 14;
            var legend = new TextBlock
            {
                Text = "○ Thread   □ Resource   ─→ Held   ─→ Waiting",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9,
                Foreground = new SolidColorBrush(Color.FromRgb(106, 145, 167)),
                TextAlignment = TextAlignment.Center,
            };
            legend.Measure(new Size(width, 20));
            Canvas.SetLeft(legend, (width - legend.DesiredSize.Width) / 2);
            Canvas.SetTop(legend, y - legend.DesiredSize.Height);
            RagCanvas.Children.Add(legend);
        }

        private void RagCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            RefreshGraph();
        }
    }
}
