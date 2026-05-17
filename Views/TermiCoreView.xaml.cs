using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SyncCity.ViewModels;

namespace SyncCity.Views;

public partial class TermiCoreView : UserControl
{
    private TermiCoreSceneManager? _sceneManager;

    public TermiCoreView()
    {
        InitializeComponent();
    }

    private void UserControl_Loaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is TermiCoreViewModel vm)
        {
            if (_sceneManager == null)
            {
                _sceneManager = new TermiCoreSceneManager(VfsViewport, vm);
                _sceneManager.Start();

                vm.CameraFocusRequested += OnCameraFocusRequested;
                vm.FileReadRequested += OnFileReadRequested;
            }
        }
    }

    private void TermiCoreView_Unloaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is TermiCoreViewModel vm)
        {
            vm.CameraFocusRequested -= OnCameraFocusRequested;
            vm.FileReadRequested -= OnFileReadRequested;
        }
        _sceneManager?.Stop();
        _sceneManager = null;
    }

    private void OnCameraFocusRequested(object? sender, CameraFocusEventArgs e)
    {
        if (VfsViewport.Camera is System.Windows.Media.Media3D.PerspectiveCamera cam)
        {
            // Calculate target position for top-down isometric view
            double targetX = e.TargetX;
            double targetY = 30; // camera height
            double targetZ = e.TargetZ + 30; // offset z to look down at an angle

            var targetPos = new System.Windows.Media.Media3D.Point3D(targetX, targetY, targetZ);
            var targetLook = new System.Windows.Media.Media3D.Vector3D(e.TargetX - targetX, 0 - targetY, e.TargetZ - targetZ);

            var posAnim = new System.Windows.Media.Animation.Point3DAnimation(targetPos, TimeSpan.FromMilliseconds(800))
            {
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut },
                FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop
            };
            var lookAnim = new System.Windows.Media.Animation.Vector3DAnimation(targetLook, TimeSpan.FromMilliseconds(800))
            {
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut },
                FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop
            };

            // Set final values BEFORE animation starts so they're committed 
            // when FillBehavior.Stop releases the animation hold
            cam.Position = targetPos;
            cam.LookDirection = targetLook;

            cam.BeginAnimation(System.Windows.Media.Media3D.PerspectiveCamera.PositionProperty, posAnim);
            cam.BeginAnimation(System.Windows.Media.Media3D.PerspectiveCamera.LookDirectionProperty, lookAnim);
        }
    }

    private void OnFileReadRequested(object? sender, FileReadEventArgs e)
    {
        DataShardTitle.Text = e.FileName.ToUpper();
        DataShardContent.Text = e.Content;

        DataShardOverlay.Visibility = Visibility.Visible;
        
        var scaleAnim = new System.Windows.Media.Animation.DoubleAnimation(0.5, 1.0, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new System.Windows.Media.Animation.BackEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut, Amplitude = 0.3 }
        };
        var opacityAnim = new System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200));

        DataShardScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, scaleAnim);
        DataShardScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, scaleAnim);
        DataShardOverlay.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
    }

    private void CloseDataShard_Click(object sender, RoutedEventArgs e)
    {
        var scaleAnim = new System.Windows.Media.Animation.DoubleAnimation(1.0, 0.5, TimeSpan.FromMilliseconds(150))
        {
            EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn }
        };
        var opacityAnim = new System.Windows.Media.Animation.DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(150));

        opacityAnim.Completed += (s, ev) => DataShardOverlay.Visibility = Visibility.Collapsed;

        DataShardScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, scaleAnim);
        DataShardScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, scaleAnim);
        DataShardOverlay.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
    }

}
