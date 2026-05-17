using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SyncCity.Models;

namespace SyncCity.Views;

public partial class CoffmanPanel : UserControl
{
    private static readonly SolidColorBrush Inactive = new(Color.FromRgb(42, 58, 74));
    private static readonly SolidColorBrush GreenActive = new(Color.FromRgb(105, 240, 174));
    private static readonly SolidColorBrush YellowActive = new(Color.FromRgb(255, 183, 77));
    private static readonly SolidColorBrush RedActive = new(Color.FromRgb(255, 82, 82));
    private static readonly SolidColorBrush InactiveText = new(Color.FromRgb(106, 145, 167));
    private static readonly SolidColorBrush GreenText = new(Color.FromRgb(105, 240, 174));
    private static readonly SolidColorBrush YellowText = new(Color.FromRgb(255, 183, 77));
    private static readonly SolidColorBrush RedText = new(Color.FromRgb(255, 130, 130));

    private int _pulseFrame;

    public CoffmanPanel() => InitializeComponent();

    public void Update(CoffmanState? state)
    {
        _pulseFrame++;

        if (state == null)
        {
            DotMutex.Fill = Inactive;
            DotHoldWait.Fill = Inactive;
            DotNoPreempt.Fill = GreenActive; // always enforced
            DotCircular.Fill = Inactive;
            LblMutex.Text = "";
            LblHoldWait.Text = "";
            LblCircular.Text = "";
            DeadlockBanner.Visibility = Visibility.Collapsed;
            return;
        }

        // 1. Mutual Exclusion — active when any resource is exclusively held
        DotMutex.Fill = state.MutualExclusion ? GreenActive : Inactive;
        LblMutex.Text = state.MutualExclusion ? "ACTIVE" : "";
        LblMutex.Foreground = state.MutualExclusion ? GreenText : InactiveText;

        // 2. Hold and Wait — active when thread holds ≥1 AND requests another
        DotHoldWait.Fill = state.HoldAndWait ? YellowActive : Inactive;
        if (state.HoldAndWait && state.HoldAndWaitThreadIds.Length > 0)
        {
            string ids = string.Join(",", state.HoldAndWaitThreadIds.Take(4).Select(id => $"T{id:D2}"));
            if (state.HoldAndWaitThreadIds.Length > 4) ids += "…";
            LblHoldWait.Text = ids;
        }
        else
        {
            LblHoldWait.Text = "";
        }
        LblHoldWait.Foreground = state.HoldAndWait ? YellowText : InactiveText;

        // 3. No Preemption — always active (mutexes can't be forcibly revoked)
        DotNoPreempt.Fill = GreenActive;

        // 4. Circular Wait — active ONLY when DeadlockDetector finds a cycle
        DotCircular.Fill = state.CircularWait ? RedActive : Inactive;
        if (state.CircularWait && state.CircularWaitThreadIds.Length > 0)
        {
            // Pulse the dot opacity for urgency
            bool pulse = (_pulseFrame / 4) % 2 == 0;
            DotCircular.Fill = pulse ? RedActive : new SolidColorBrush(Color.FromRgb(180, 40, 40));

            string ids = string.Join("→", state.CircularWaitThreadIds.Select(id => $"T{id:D2}"));
            LblCircular.Text = ids;
        }
        else
        {
            LblCircular.Text = "";
        }
        LblCircular.Foreground = state.CircularWait ? RedText : InactiveText;

        // Deadlock banner — all 4 met
        bool allMet = state.MutualExclusion && state.HoldAndWait
                      && state.NoPreemption && state.CircularWait;
        DeadlockBanner.Visibility = allMet ? Visibility.Visible : Visibility.Collapsed;

        if (allMet)
        {
            // Pulse the banner background
            bool bannerPulse = (_pulseFrame / 5) % 2 == 0;
            DeadlockBanner.Background = new SolidColorBrush(
                bannerPulse ? Color.FromRgb(50, 16, 16) : Color.FromRgb(70, 10, 10));
        }
    }
}
