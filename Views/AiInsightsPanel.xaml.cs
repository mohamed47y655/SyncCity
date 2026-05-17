using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SyncCity.Core;
using SyncCity.Models;
using SyncCity.Services;

namespace SyncCity.Views;

public partial class AiInsightsPanel : UserControl
{
    private AiAnalysisService? _aiService;
    private SimulationState? _state;
    private DeadlockDetector? _detector;
    private BankersAlgorithm? _bankers;
    private Action<int>? _killThreadCallback;

    public AiInsightsPanel() => InitializeComponent();

    public void Initialize(AiAnalysisService aiService, SimulationState state,
                           DeadlockDetector detector, BankersAlgorithm bankers, Action<int> killCallback)
    {
        _aiService = aiService;
        _state = state;
        _detector = detector;
        _bankers = bankers;
        _killThreadCallback = killCallback;
    }

    public void SetAnalysisText(string text) => TbAnalysis.Text = text;

    private async void BtnAnalyze_Click(object sender, RoutedEventArgs e)
    {
        if (_aiService == null || !_aiService.IsReady || _state == null)
        {
            TbAnalysis.Text = "⚠ AI not initialized. Click ⚙ to set your API key.";
            return;
        }

        TbProcessing.Visibility = Visibility.Visible;
        BtnAnalyze.IsEnabled = false;

        try
        {
            string result = await _aiService.AnalyzeDeadlockAsync(
                _detector?.LatestCoffmanState,
                _detector?.LatestEdges,
                _state.Cars.Values,
                _state.Buildings.Values,
                _bankers?.GetSnapshot());
            TbAnalysis.Text = result;
        }
        catch (Exception ex)
        {
            TbAnalysis.Text = $"⚠ Error: {ex.Message}";
        }
        finally
        {
            TbProcessing.Visibility = Visibility.Collapsed;
            BtnAnalyze.IsEnabled = true;
        }
    }

    private async void BtnAutoResolve_Click(object sender, RoutedEventArgs e)
    {
        if (_aiService == null || !_aiService.IsReady || _state == null)
        {
            TbAnalysis.Text = "⚠ AI not initialized. Click ⚙ to set your API key.";
            return;
        }

        if (!_state.IsDeadlocked)
        {
            TbAnalysis.Text = "No deadlock detected. Nothing to resolve.";
            return;
        }

        TbProcessing.Visibility = Visibility.Visible;
        BtnAutoResolve.IsEnabled = false;

        try
        {
            var rec = await _aiService.RecommendResolutionAsync(
                _detector?.LatestCoffmanState,
                _detector?.LatestEdges,
                _state.Cars.Values,
                _state.Buildings.Values,
                _bankers?.GetSnapshot());

            TbAnalysis.Text = $"AI Recommendation:\n" +
                              $"Kill Thread: T{rec.ThreadIdToKill:D2}\n" +
                              $"Confidence: {rec.ConfidenceScore:P0}\n" +
                              $"Reasoning: {rec.Reasoning}";

            if (rec.ThreadIdToKill >= 0)
            {
                _killThreadCallback?.Invoke(rec.ThreadIdToKill);
                TbAnalysis.Text += "\n\n✓ Thread terminated.";
            }
        }
        catch (Exception ex)
        {
            TbAnalysis.Text = $"⚠ Error: {ex.Message}";
        }
        finally
        {
            TbProcessing.Visibility = Visibility.Collapsed;
            BtnAutoResolve.IsEnabled = true;
        }
    }

    private void BtnSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsDialog { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
        {
            string? key = ApiKeyStore.Load();
            if (!string.IsNullOrWhiteSpace(key))
            {
                _aiService?.Initialize(key);
                TbAnalysis.Text = "✓ API key saved. AI is ready.";
            }
        }
    }

    private async void BtnSend_Click(object sender, RoutedEventArgs e) => await SendChat();

    private async void TbChatInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await SendChat();
    }

    private async Task SendChat()
    {
        if (_aiService == null || !_aiService.IsReady || _state == null)
        {
            TbAnalysis.Text = "⚠ AI not initialized. Click ⚙ to set your API key.";
            return;
        }

        string msg = TbChatInput.Text.Trim();
        if (string.IsNullOrEmpty(msg)) return;
        TbChatInput.Clear();

        TbProcessing.Visibility = Visibility.Visible;
        try
        {
            string context = $"Threads: {_state.Cars.Count}, Deadlocked: {_state.IsDeadlocked}";
            string reply = await _aiService.ChatAsync(msg, context);
            TbAnalysis.Text = $"You: {msg}\n\nAI: {reply}";
        }
        catch (Exception ex)
        {
            TbAnalysis.Text = $"⚠ Error: {ex.Message}";
        }
        finally
        {
            TbProcessing.Visibility = Visibility.Collapsed;
        }
    }
}
