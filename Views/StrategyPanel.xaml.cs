using System.Text;
using System.Windows;
using System.Windows.Controls;
using SyncCity.Core;
using SyncCity.Models;

namespace SyncCity.Views;

public partial class StrategyPanel : UserControl
{
    public event Action<DeadlockStrategy>? StrategyChanged;
    public event Action<bool>? AutoRecoveryChanged;

    public StrategyPanel() => InitializeComponent();

    public void UpdateBankerState(BankerState? state)
    {
        if (state == null)
        {
            BankerDisplay.Visibility = Visibility.Collapsed;
            return;
        }

        BankerDisplay.Visibility = RbBankers.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        TbSafeState.Text = state.IsSafe ? "✓ SAFE STATE" : "✗ UNSAFE STATE";
        TbSafeState.Foreground = state.IsSafe
            ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(105, 240, 174))
            : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 82, 82));

        var sb = new StringBuilder();

        if (state.SafeSequence.Length > 0)
        {
            sb.Append("Seq: ");
            sb.AppendLine(string.Join(" → ", state.SafeSequence.Select(i =>
                i < state.ThreadLabels.Length ? state.ThreadLabels[i] : $"T{i}")));
        }

        // Available vector
        if (state.Available.Length > 0)
        {
            sb.Append("Avail: [");
            sb.Append(string.Join(",", state.Available));
            sb.AppendLine("]");
        }

        TbMatrices.Text = sb.ToString();
    }

    private void Strategy_Changed(object sender, RoutedEventArgs e)
    {
        // Guard: controls may not be initialized yet during XAML loading
        if (RbNone == null || RbBankers == null || BankerDisplay == null) return;

        DeadlockStrategy strategy = DeadlockStrategy.Detection;
        if (RbNone.IsChecked == true) strategy = DeadlockStrategy.None;
        else if (RbBankers.IsChecked == true) strategy = DeadlockStrategy.BankersAvoidance;

        BankerDisplay.Visibility = strategy == DeadlockStrategy.BankersAvoidance
            ? Visibility.Visible : Visibility.Collapsed;

        StrategyChanged?.Invoke(strategy);
    }

    private void AutoRecover_Changed(object sender, RoutedEventArgs e)
    {
        AutoRecoveryChanged?.Invoke(CbAutoRecover.IsChecked == true);
    }
}
