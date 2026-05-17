using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using SyncCity.Core;
using SyncCity.Models;
using SyncCity.ViewModels;

namespace SyncCity.Views;

public partial class BankerMatrixPanel : UserControl
{
    private readonly BankerMatrixViewModel _vm = new();
    private string[] _lastColumnKey = [];
    private int _validationDecayFrames;

    public BankerMatrixPanel()
    {
        InitializeComponent();
        DataContext = _vm;
    }

    /// <summary>
    /// Subscribe to the engine's Banker validation events so we can display
    /// the step-by-step overlay when a request is evaluated.
    /// </summary>
    public void SubscribeToEngine(BankersAlgorithm bankers)
    {
        bankers.ValidationPerformed += OnValidationPerformed;
    }

    /// <summary>
    /// Refresh the matrix from a live BankerState snapshot (called from the UI timer).
    /// </summary>
    public void UpdateFromSnapshot(BankerState? state)
    {
        if (state == null) return;

        _vm.UpdateFromSnapshot(state);

        // Update safe status color
        TbSafeStatus.Foreground = state.IsSafe
            ? new SolidColorBrush(Color.FromRgb(105, 240, 174))
            : new SolidColorBrush(Color.FromRgb(255, 82, 82));

        // Regenerate columns if resource set changed
        string[] key = state.ResourceLabels;
        if (!ColumnKeyMatches(key))
        {
            _lastColumnKey = key;
            RebuildColumns(state.ResourceLabels);
        }

        // Decay validation overlay after ~30 ticks (~5 seconds)
        if (_vm.HasValidation)
        {
            _validationDecayFrames++;
            if (_validationDecayFrames > 30)
            {
                _vm.ClearValidation();
                ValidationOverlay.Visibility = Visibility.Collapsed;
                _validationDecayFrames = 0;
            }
        }
    }

    private void OnValidationPerformed(BankerValidation v)
    {
        try
        {
            Dispatcher.BeginInvoke(() =>
            {
                _vm.ApplyValidation(v);
                _validationDecayFrames = 0;

                // Show overlay and set border color
                ValidationOverlay.Visibility = Visibility.Visible;
                ValidationOverlay.BorderBrush = v.Granted
                    ? new SolidColorBrush(Color.FromRgb(105, 240, 174))
                    : new SolidColorBrush(Color.FromRgb(255, 82, 82));
            });
        }
        catch { /* Dispatcher may be shutting down */ }
    }

    /// <summary>
    /// Dynamically rebuild DataGrid columns for the current resource set.
    /// Creates grouped columns: Thread | Allocation[R0..Rn] | Max[R0..Rn] | Need[R0..Rn]
    /// </summary>
    private void RebuildColumns(string[] resourceLabels)
    {
        MatrixGrid.Columns.Clear();

        // Thread label column
        var threadCol = new DataGridTextColumn
        {
            Header = "Thread",
            Binding = new Binding("ThreadLabel"),
            Width = DataGridLength.Auto,
            Foreground = new SolidColorBrush(Color.FromRgb(79, 187, 216)),
            FontWeight = FontWeights.Bold,
        };
        MatrixGrid.Columns.Add(threadCol);

        // Separator
        AddSeparatorColumn("│");

        // Allocation columns
        for (int r = 0; r < resourceLabels.Length; r++)
        {
            string shortLabel = ShortenLabel(resourceLabels[r]);
            var col = new DataGridTextColumn
            {
                Header = $"A:{shortLabel}",
                Binding = new IndexedArrayBinding("Allocation", r),
                Width = DataGridLength.Auto,
                Foreground = new SolidColorBrush(Color.FromRgb(159, 192, 210)),
            };
            MatrixGrid.Columns.Add(col);
        }

        AddSeparatorColumn("│");

        // Max columns
        for (int r = 0; r < resourceLabels.Length; r++)
        {
            string shortLabel = ShortenLabel(resourceLabels[r]);
            var col = new DataGridTextColumn
            {
                Header = $"M:{shortLabel}",
                Binding = new IndexedArrayBinding("Max", r),
                Width = DataGridLength.Auto,
                Foreground = new SolidColorBrush(Color.FromRgb(159, 192, 210)),
            };
            MatrixGrid.Columns.Add(col);
        }

        AddSeparatorColumn("│");

        // Need columns
        for (int r = 0; r < resourceLabels.Length; r++)
        {
            string shortLabel = ShortenLabel(resourceLabels[r]);
            var col = new DataGridTextColumn
            {
                Header = $"N:{shortLabel}",
                Binding = new IndexedArrayBinding("Need", r),
                Width = DataGridLength.Auto,
                Foreground = new SolidColorBrush(Color.FromRgb(255, 183, 77)),
            };
            MatrixGrid.Columns.Add(col);
        }
    }

    private void AddSeparatorColumn(string text)
    {
        var col = new DataGridTextColumn
        {
            Header = "",
            Width = new DataGridLength(12),
            IsReadOnly = true,
            Foreground = new SolidColorBrush(Color.FromRgb(27, 58, 80)),
        };
        // Use a fixed binding that returns the separator character
        col.Binding = new Binding { Source = text };
        MatrixGrid.Columns.Add(col);
    }

    private static string ShortenLabel(string label)
    {
        // "MUTEX-A" → "A", "MUTEX-AB" → "AB"
        int dashIdx = label.LastIndexOf('-');
        return dashIdx >= 0 && dashIdx < label.Length - 1
            ? label[(dashIdx + 1)..]
            : (label.Length <= 3 ? label : label[..3]);
    }

    private bool ColumnKeyMatches(string[] key)
    {
        if (key.Length != _lastColumnKey.Length) return false;
        for (int i = 0; i < key.Length; i++)
            if (key[i] != _lastColumnKey[i]) return false;
        return true;
    }
}

/// <summary>
/// Custom binding that indexes into an int[] property on the row model.
/// Used to dynamically bind DataGrid columns to individual resource values.
/// </summary>
internal sealed class IndexedArrayBinding : Binding
{
    public IndexedArrayBinding(string arrayPropertyName, int index) : base($"{arrayPropertyName}[{index}]")
    {
        Mode = BindingMode.OneWay;
    }
}
