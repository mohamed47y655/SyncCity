using System.Windows;

namespace SyncCity
{
    public sealed partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            // Explicitly qualified — avoids any future namespace ambiguity
            var state = SyncCity.Core.SimulationState.CreateDefault();
            var mainVm = new SyncCity.ViewModels.MainViewModel(state);
            var shellVm = new SyncCity.ViewModels.ShellViewModel(mainVm);
            var window = new SyncCity.Views.MainWindow(shellVm);
            window.Show();
        }
    }
}
