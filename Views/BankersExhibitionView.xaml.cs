using System.Windows.Controls;
using SyncCity.ViewModels;

namespace SyncCity.Views;

public partial class BankersExhibitionView : UserControl
{
    private readonly BankersExhibitionViewModel _vm;

    public BankersExhibitionView()
    {
        InitializeComponent();
        _vm = new BankersExhibitionViewModel();
        DataContext = _vm;

        // Auto-scroll the trace panel when new lines are added
        _vm.TraceLines.CollectionChanged += (_, _) =>
        {
            Dispatcher.InvokeAsync(() =>
            {
                TraceScroller.ScrollToEnd();
            });
        };
    }

    // ── 3D linkage hook ────────────────────────────────────────────────────
    /// <summary>
    /// Wires the 3D scene manager so that when the exhibition engine marks
    /// a thread as "completed", the 3D sphere animates and tethers dissolve.
    /// Call this from the parent view after both controls are loaded.
    /// </summary>
    public void LinkTo3DScene(HelixSceneManager scene)
    {
        _vm.ThreadCompleted += processLabel =>
        {
            // HelixSceneManager.FlashAndRelease animates the pulse sphere
            // and clears its tether lines for the named thread.
            Dispatcher.InvokeAsync(() => scene.FlashCompletedThread(processLabel));
        };
    }
}
