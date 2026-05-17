using System.Windows;
using SyncCity.Services;

namespace SyncCity.Views;

public partial class SettingsDialog : Window
{
    public SettingsDialog()
    {
        InitializeComponent();

        if (ApiKeyStore.HasKey())
        {
            PbApiKey.Password = "●●●●●●●●●●●●"; // placeholder
            TbStatus.Text = "✓ A saved key exists. Enter a new one to replace it.";
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        string key = PbApiKey.Password.Trim();
        if (string.IsNullOrWhiteSpace(key) || key == "●●●●●●●●●●●●")
        {
            TbStatus.Text = "Please enter a valid API key.";
            TbStatus.Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(255, 140, 140));
            return;
        }

        ApiKeyStore.Save(key);
        TbStatus.Text = "✓ Key saved and encrypted.";
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        ApiKeyStore.Clear();
        PbApiKey.Clear();
        TbStatus.Text = "Key cleared.";
        TbStatus.Foreground = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb(159, 192, 210));
    }
}
