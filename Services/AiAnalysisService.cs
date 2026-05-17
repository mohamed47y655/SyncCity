#pragma warning disable SKEXP0070 // Google connector is experimental
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using SyncCity.Core;
using SyncCity.Models;

namespace SyncCity.Services;

/// <summary>
/// AI-powered deadlock analysis service using Microsoft Semantic Kernel + Gemini.
/// </summary>
public sealed class AiAnalysisService : IDisposable
{
    private Kernel? _kernel;
    private IChatCompletionService? _chat;
    private ChatHistory _chatHistory = new();

    private const string SystemPrompt = """
        You are an expert Operating Systems teaching assistant embedded in the SyncCity simulator.
        Your knowledge includes: Coffman conditions, RAG, Banker's Algorithm, Deadlock recovery, CPU Scheduling, Virtual Memory.

        STRICT RULES FOR ALL RESPONSES:
        1. NO MARKDOWN SYMBOLS: Strictly PROHIBITED to use asterisks (*), hashes (#), or underscores (_). Use plain text with simple dashes (-) or bullet dots (•).
        2. EXTREME CONCISION: Total output MUST NOT exceed 60-80 words. Focus ONLY on the "So what?" insights. Do not repeat data that is already visible to the user.
        3. FORMATTING: Use clear line breaks (\n). Start directly with the analysis. NO introductions, NO conclusions, NO conversational filler.
        4. LANGUAGE: Your entire response MUST be in highly professional, technical Arabic.
        """;

    /// <summary>True when the kernel is initialized and ready.</summary>
    public bool IsReady => _kernel != null;

    /// <summary>Initialize or re-initialize with a new Gemini API key.</summary>
    public void Initialize(string apiKey, string model = "gemini-2.5-flash")
    {
        var builder = Kernel.CreateBuilder();
        builder.AddGoogleAIGeminiChatCompletion(model, apiKey);
        _kernel = builder.Build();
        _chat = _kernel.GetRequiredService<IChatCompletionService>();
        _chatHistory = new ChatHistory(SystemPrompt);
    }

    /// <summary>Analyze the current deadlock state and explain WHY it occurred.</summary>
    public async Task<string> AnalyzeDeadlockAsync(
        CoffmanState? coffman,
        List<RagEdge>? edges,
        IEnumerable<Car> threads,
        IEnumerable<Building> resources,
        BankerState? bankerState,
        CancellationToken ct = default)
    {
        if (_chat == null) return "⚠ AI not initialized. Please set your API key in Settings.";

        string context = BuildContext(coffman, edges, threads, resources, bankerState);
        string prompt = $"""
            Analyze the current simulation state.
            Reply EXACTLY following this example style:
            تحليل النظام:
            - النظام في حالة (جمود/أمان) بسبب (السبب المباشر).
            - المشكلة: (شرح المشكلة تقنياً باختصار).
            - الحل: (الإجراء الأمثل لحل الجمود أو تجنبه).

            Current State:
            {context}
            """;

        try
        {
            var history = new ChatHistory(SystemPrompt);
            history.AddUserMessage(prompt);
            var response = await _chat.GetChatMessageContentAsync(history, cancellationToken: ct);
            return response.Content ?? "No response from AI.";
        }
        catch (Exception ex)
        {
            return $"⚠ AI Error: {ex.Message}";
        }
    }

    /// <summary>Recommend which thread to kill for optimal resolution.</summary>
    public async Task<AiResolveRecommendation> RecommendResolutionAsync(
        CoffmanState? coffman,
        List<RagEdge>? edges,
        IEnumerable<Car> threads,
        IEnumerable<Building> resources,
        BankerState? bankerState,
        CancellationToken ct = default)
    {
        if (_chat == null)
            return new AiResolveRecommendation(-1, "AI not initialized.", 0);

        string context = BuildContext(coffman, edges, threads, resources, bankerState);
        string prompt = $"""
            A deadlock has been detected. Determine the OPTIMAL thread to terminate.
            Consider: fewest held resources, least work completed, minimal cascade impact.

            ## Current State
            {context}

            Reply in EXACTLY this format (no markdown, just plain text):
            THREAD_ID: <number>
            CONFIDENCE: <0.0-1.0>
            REASONING: <one paragraph explanation in Arabic>
            """;

        try
        {
            var history = new ChatHistory(SystemPrompt);
            history.AddUserMessage(prompt);
            var response = await _chat.GetChatMessageContentAsync(history, cancellationToken: ct);
            return ParseRecommendation(response.Content ?? "");
        }
        catch (Exception ex)
        {
            return new AiResolveRecommendation(-1, $"AI Error: {ex.Message}", 0);
        }
    }

    /// <summary>Free-form chat with simulation context.</summary>
    public async Task<string> ChatAsync(string userMessage, string simulationContext, CancellationToken ct = default)
    {
        if (_chat == null) return "⚠ AI not initialized. Please set your API key in Settings.";

        _chatHistory.AddUserMessage($"[Simulation Context]\n{simulationContext}\n\n[User Question]\n{userMessage}");

        try
        {
            var response = await _chat.GetChatMessageContentAsync(_chatHistory, cancellationToken: ct);
            string reply = response.Content ?? "No response.";
            _chatHistory.AddAssistantMessage(reply);
            return reply;
        }
        catch (Exception ex)
        {
            return $"⚠ AI Error: {ex.Message}";
        }
    }

    public void ClearHistory() => _chatHistory = new ChatHistory(SystemPrompt);

    /// <summary>Analyze the CPU Scheduling simulation state.</summary>
    public async Task<string> AnalyzeRaceAsync(
        string algoA, IEnumerable<CpuProcess> procsA, IEnumerable<GanttBlock> ganttA, double waitA, double turnA, double thruA,
        string algoB, IEnumerable<CpuProcess> procsB, IEnumerable<GanttBlock> ganttB, double waitB, double turnB, double thruB,
        int contextSwitchTime,
        CancellationToken ct = default)
    {
        if (_chat == null) return "⚠ AI not initialized. Please set your API key in Settings.";

        string contextA = BuildCpuContext(algoA, procsA, ganttA, contextSwitchTime, waitA, turnA, thruA);
        string contextB = BuildCpuContext(algoB, procsB, ganttB, contextSwitchTime, waitB, turnB, thruB);

        string prompt = $"""
            Compare Algorithm A vs Algorithm B.
            Reply EXACTLY following this example style:
            تحليل الأداء:
            - الخوارزمية (X) تفوقت لأن (السبب المباشر).
            - المشكلة: (شرح لماذا الخوارزمية الأخرى كانت أبطأ أو تسببت في مجاعة).
            - النتيجة: (استنتاج نهائي حول متى نستخدم كل خوارزمية).

            Algorithm A Data:
            {contextA}
            
            Algorithm B Data:
            {contextB}
            """;

        try
        {
            var history = new ChatHistory();
            history.AddUserMessage(prompt);
            var response = await _chat.GetChatMessageContentAsync(history, cancellationToken: ct);
            return response.Content ?? "No response from AI.";
        }
        catch (Exception ex)
        {
            return $"⚠ AI Error: {ex.Message}";
        }
    }

    /// <summary>Analyze the Virtual Memory Paging simulation state.</summary>
    public async Task<string> AnalyzeMemoryPagingAsync(
        string algorithmName,
        int totalFrames,
        double pageFaultRate,
        IEnumerable<int> originalReferenceString,
        IEnumerable<MemoryRequest> requestHistory,
        CancellationToken ct = default)
    {
        if (_chat == null) return "⚠ AI not initialized. Please set your API key in Settings.";

        string context = BuildMemoryContext(algorithmName, totalFrames, pageFaultRate, originalReferenceString, requestHistory);
        string prompt = $"""
            Analyze the Virtual Memory Paging simulation.
            Reply EXACTLY following this example style:
            تحليل الأداء:
            - معدل الفشل (X%) (مرتفع/منخفض) بسبب (السبب التقني مثل ظاهرة بيلادي أو نوع الخوارزمية).
            - المشكلة: (شرح لماذا حدثت أخطاء الصفحة).
            - الحل: (اقتراح خوارزمية أفضل أو زيادة عدد الإطارات).

            Current State:
            {context}
            """;

        try
        {
            var history = new ChatHistory();
            history.AddUserMessage(prompt);
            var response = await _chat.GetChatMessageContentAsync(history, cancellationToken: ct);
            return response.Content ?? "No response from AI.";
        }
        catch (Exception ex)
        {
            return $"⚠ AI Error: {ex.Message}";
        }
    }

    public void Dispose() { /* Kernel doesn't hold unmanaged resources */ }

    // ────────────────────────────────────────────────────────────

    private static string BuildContext(
        CoffmanState? coffman,
        List<RagEdge>? edges,
        IEnumerable<Car> threads,
        IEnumerable<Building> resources,
        BankerState? bankerState)
    {
        var sb = new System.Text.StringBuilder();

        // Coffman conditions
        if (coffman != null)
        {
            sb.AppendLine("[Coffman Conditions]");
            sb.AppendLine($"- Mutual Exclusion: {coffman.MutualExclusion}");
            sb.AppendLine($"- Hold and Wait: {coffman.HoldAndWait} (Threads: {string.Join(", ", coffman.HoldAndWaitThreadIds.Select(id => $"T{id:D2}"))})");
            sb.AppendLine($"- No Preemption: {coffman.NoPreemption}");
            sb.AppendLine($"- Circular Wait: {coffman.CircularWait} (Threads: {string.Join(", ", coffman.CircularWaitThreadIds.Select(id => $"T{id:D2}"))})");
        }

        // Thread states
        sb.AppendLine("\n[Threads]");
        foreach (var t in threads.Where(t => t.State != CarState.Dead))
        {
            string holds = t.HeldLockIds.Count > 0
                ? string.Join(", ", t.HeldLockIds)
                : "none";
            string waits = t.WaitingForBuildingId >= 0
                ? t.WaitingForBuildingId.ToString()
                : "none";
            sb.AppendLine($"- {t.Label}: State={t.State}, Holds=[{holds}], WaitsFor={waits}, Route=[{string.Join(",", t.Route)}]");
        }

        // Resources
        sb.AppendLine("\n[Resources]");
        foreach (var r in resources)
        {
            string owner = r.OwnerCarId >= 0 ? $"T{r.OwnerCarId:D2}" : "free";
            sb.AppendLine($"- {r.Name} (ID={r.Id}): Owner={owner}, Locked={r.IsLocked}");
        }

        // RAG edges
        if (edges is { Count: > 0 })
        {
            sb.AppendLine("\n[RAG Edges]");
            foreach (var e in edges)
            {
                string from = e.FromIsThread ? $"T{e.FromId:D2}" : $"R{e.FromId}";
                string to = e.ToIsThread ? $"T{e.ToId:D2}" : $"R{e.ToId}";
                string cycle = e.IsInCycle ? " [IN CYCLE]" : "";
                sb.AppendLine($"- {from} --{e.Type}--> {to}{cycle}");
            }
        }

        if (bankerState != null)
        {
            sb.AppendLine("\n[Banker's Algorithm Matrices]");
            sb.AppendLine($"- Is Safe State: {bankerState.IsSafe}");
            if (bankerState.SafeSequence.Length > 0)
            {
                sb.AppendLine($"- Safe Sequence: {string.Join(", ", bankerState.SafeSequence.Select(i => i < bankerState.ThreadLabels.Length ? bankerState.ThreadLabels[i] : $"T{i}"))}");
            }
            sb.AppendLine($"- Available Resources: [{string.Join(", ", bankerState.Available)}]");
            
            sb.AppendLine("- Matrices (Format: Thread -> Allocation | Max | Need):");
            int rCount = bankerState.ResourceLabels.Length;
            for (int i = 0; i < bankerState.ThreadLabels.Length; i++)
            {
                int[] alloc = new int[rCount];
                int[] max = new int[rCount];
                int[] need = new int[rCount];
                for(int j=0; j < rCount; j++)
                {
                    alloc[j] = bankerState.Allocation[i,j];
                    max[j] = bankerState.MaxDemand[i,j];
                    need[j] = bankerState.Need[i,j];
                }
                sb.AppendLine($"  {bankerState.ThreadLabels[i]} -> Alloc:[{string.Join(",", alloc)}] | Max:[{string.Join(",", max)}] | Need:[{string.Join(",", need)}]");
            }
        }

        return sb.ToString();
    }

    private static AiResolveRecommendation ParseRecommendation(string response)
    {
        int threadId = -1;
        double confidence = 0;
        string reasoning = response;

        foreach (string line in response.Split('\n', StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("THREAD_ID:", StringComparison.OrdinalIgnoreCase))
            {
                string val = line.Split(':', 2)[1].Trim();
                int.TryParse(val, out threadId);
            }
            else if (line.StartsWith("CONFIDENCE:", StringComparison.OrdinalIgnoreCase))
            {
                string val = line.Split(':', 2)[1].Trim();
                double.TryParse(val, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out confidence);
            }
            else if (line.StartsWith("REASONING:", StringComparison.OrdinalIgnoreCase))
            {
                reasoning = line.Split(':', 2)[1].Trim();
            }
        }

        return new AiResolveRecommendation(threadId, reasoning, confidence);
    }

    private static string BuildCpuContext(
        string algorithmName,
        IEnumerable<CpuProcess> processes,
        IEnumerable<GanttBlock> ganttChart,
        int contextSwitchTime,
        double avgWait,
        double avgTurnaround,
        double cpuUtil)
    {
        var sb = new System.Text.StringBuilder();

        sb.AppendLine($"Algorithm Used: {algorithmName}");
        sb.AppendLine($"Context Switch Overhead: {contextSwitchTime} ms");
        sb.AppendLine($"Average Waiting Time: {avgWait:F2} ms");
        sb.AppendLine($"Average Turnaround Time: {avgTurnaround:F2} ms");
        sb.AppendLine($"CPU Utilization: {cpuUtil:F2} %");

        sb.AppendLine("\n[Processes]");
        foreach (var p in processes)
        {
            sb.AppendLine($"- P{p.Id}: Arrival={p.ArrivalTime}, Burst={p.BurstTime}, Priority={p.Priority}, Wait={p.WaitingTime}, Turnaround={p.TurnaroundTime}, State={p.State}");
        }

        sb.AppendLine("\n[Gantt Chart Timeline]");
        foreach (var block in ganttChart)
        {
            string label = block.ProcessId < 0 ? "Context Switch (Idle)" : $"P{block.ProcessId}";
            sb.AppendLine($"- [{block.StartTime} -> {block.EndTime}]: {label}");
        }

        return sb.ToString();
    }

    private static string BuildMemoryContext(
        string algorithmName,
        int totalFrames,
        double pageFaultRate,
        IEnumerable<int> originalReferenceString,
        IEnumerable<MemoryRequest> requestHistory)
    {
        var sb = new System.Text.StringBuilder();

        sb.AppendLine($"Algorithm Used: {algorithmName}");
        sb.AppendLine($"Total RAM Frames: {totalFrames}");
        sb.AppendLine($"Page Fault Rate: {pageFaultRate:F1} %");
        sb.AppendLine($"Reference String: {string.Join(", ", originalReferenceString)}");

        sb.AppendLine("\n[Execution Trace]");
        foreach (var req in requestHistory)
        {
            string outcome = req.IsPageFault ? "FAULT" : "HIT";
            sb.AppendLine($"- Request #{req.RequestId} | Page {req.PageId} -> {outcome}");
        }

        return sb.ToString();
    }
}

/// <summary>AI resolution recommendation.</summary>
public sealed record AiResolveRecommendation(
    int ThreadIdToKill,
    string Reasoning,
    double ConfidenceScore
);
