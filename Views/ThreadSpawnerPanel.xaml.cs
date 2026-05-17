using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using SyncCity.Models;

namespace SyncCity.Views;

public partial class ThreadSpawnerPanel : UserControl
{
    private readonly List<ThreadAction> _actions = new();
    private readonly ObservableCollection<string> _actionDisplays = new();

    /// <summary>Fires when the user clicks Spawn. Provides the action list and label.</summary>
    public event Action<List<ThreadAction>, string>? SpawnRequested;

    public ThreadSpawnerPanel()
    {
        InitializeComponent();
        ActionList.ItemsSource = _actionDisplays;
    }

    /// <summary>Populate the resource combobox with live resources.</summary>
    public void SetResources(IEnumerable<Building> resources)
    {
        CbResource.Items.Clear();
        foreach (var r in resources.OrderBy(r => r.Id))
            CbResource.Items.Add(r);
        if (CbResource.Items.Count > 0)
            CbResource.SelectedIndex = 0;
    }

    private void CbActionType_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (CbResource == null || TbWaitMs == null) return;
        bool isWait = CbActionType.SelectedIndex == 2;
        CbResource.Visibility = isWait ? Visibility.Collapsed : Visibility.Visible;
        TbWaitMs.Visibility = isWait ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        int actionIndex = CbActionType.SelectedIndex;

        if (actionIndex == 2) // Wait
        {
            if (!int.TryParse(TbWaitMs.Text, out int ms) || ms <= 0) ms = 1000;
            var action = new ThreadAction { Type = ThreadActionType.Wait, WaitMs = ms };
            _actions.Add(action);
            _actionDisplays.Add(action.ToString());
            return;
        }

        if (CbResource.SelectedItem is not Building resource) return;

        var type = actionIndex == 0 ? ThreadActionType.RequestMutex : ThreadActionType.ReleaseMutex;
        var act = new ThreadAction
        {
            Type = type,
            ResourceId = resource.Id,
            ResourceName = resource.Name,
        };
        _actions.Add(act);
        _actionDisplays.Add(act.ToString());
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        _actions.Clear();
        _actionDisplays.Clear();
    }

    private void BtnSpawn_Click(object sender, RoutedEventArgs e)
    {
        if (_actions.Count == 0) return;
        string label = string.IsNullOrWhiteSpace(TbLabel.Text) ? "Custom" : TbLabel.Text.Trim();
        SpawnRequested?.Invoke(new List<ThreadAction>(_actions), label);
    }

    /// <summary>
    /// Clears the action list and display. Called by the parent after a successful spawn
    /// so the user can immediately build the next thread.
    /// </summary>
    public void ClearActions()
    {
        _actions.Clear();
        _actionDisplays.Clear();
    }
}
