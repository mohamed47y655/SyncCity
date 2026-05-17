using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using SyncCity.Core.Terminal;
using SyncCity.Models;
using SyncCity.Services;
using System.Windows;
using System.Windows.Threading;

namespace SyncCity.ViewModels;

public class CameraFocusEventArgs : EventArgs
{
    public double TargetX { get; }
    public double TargetZ { get; }
    public CameraFocusEventArgs(double x, double z) { TargetX = x; TargetZ = z; }
}

public class FileReadEventArgs : EventArgs
{
    public string FileName { get; }
    public string Content { get; }
    public FileReadEventArgs(string name, string content) { FileName = name; Content = content; }
}

// A visual wrapper for VfsNode to handle Canvas positioning and animations
public class VisualNode : INotifyPropertyChanged
{
    private double _x;
    private double _y;
    private double _scale = 1.0;
    private double _opacity = 0.0;
    private bool _isCurrentDir;

    public VfsNode Node { get; }

    public double X { get => _x; set { _x = value; OnPropertyChanged(); } }
    public double Y { get => _y; set { _y = value; OnPropertyChanged(); } }
    
    // Animation target properties
    public double Scale { get => _scale; set { _scale = value; OnPropertyChanged(); } }
    public double Opacity { get => _opacity; set { _opacity = value; OnPropertyChanged(); } }

    public bool IsCurrentDir 
    { 
        get => _isCurrentDir; 
        set 
        { 
            _isCurrentDir = value; 
            OnPropertyChanged(); 
            OnPropertyChanged(nameof(GlowRadius)); 
        } 
    }

    public double GlowRadius => IsCurrentDir ? 25.0 : 10.0;
    
    // Layout data
    public double OrbitAngle { get; set; }
    public double OrbitRadius { get; set; }

    public VisualNode(VfsNode node)
    {
        Node = node;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

// Line connection between parent and child
public class VisualLink : INotifyPropertyChanged
{
    public VisualNode Parent { get; }
    public VisualNode Child { get; }
    
    public double X1 => Parent.X + (Parent.Node.IsDirectory ? 25 : 15);
    public double Y1 => Parent.Y + (Parent.Node.IsDirectory ? 25 : 15);
    public double X2 => Child.X + (Child.Node.IsDirectory ? 25 : 15);
    public double Y2 => Child.Y + (Child.Node.IsDirectory ? 25 : 15);

    public VisualLink(VisualNode parent, VisualNode child)
    {
        Parent = parent;
        Child = child;
        Parent.PropertyChanged += (s, e) => RefreshCoords();
        Child.PropertyChanged += (s, e) => RefreshCoords();
    }

    private void RefreshCoords()
    {
        OnPropertyChanged(nameof(X1));
        OnPropertyChanged(nameof(Y1));
        OnPropertyChanged(nameof(X2));
        OnPropertyChanged(nameof(Y2));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class TermiCoreViewModel : INotifyPropertyChanged
{
    private readonly VirtualFileSystem _vfs;
    private readonly Dispatcher _dispatcher;
    private DispatcherTimer? _encryptionTimer;
    private readonly Random _rng = new();

    // Terminal persistence & history
    private string _terminalText = "";
    public string TerminalText
    {
        get => _terminalText;
        set => Set(ref _terminalText, value);
    }

    private readonly List<string> _commandHistory = new();
    private int _historyIndex = -1;
    public IReadOnlyList<string> CommandHistory => _commandHistory;
    public int HistoryIndex { get => _historyIndex; set => _historyIndex = value; }

    public ObservableCollection<VisualNode> Nodes { get; } = new();
    public ObservableCollection<VisualLink> Links { get; } = new();

    public event EventHandler<CameraFocusEventArgs>? CameraFocusRequested;
    public event EventHandler<FileReadEventArgs>? FileReadRequested;

    /// <summary>Raised when ransomware output needs to be appended to the terminal console.</summary>
    public event Action<string>? TerminalOutputRequested;

    private Window? _terminalWindow;
    public ICommand OpenTerminalCommand { get; }

    public TermiCoreViewModel()
    {
        _vfs = new VirtualFileSystem();
        _dispatcher = Dispatcher.CurrentDispatcher;

        OpenTerminalCommand = new RelayCommand<object>(_ => OpenTerminal());

        _vfs.NodeCreated += OnNodeCreated;
        _vfs.NodeDeleted += OnNodeDeleted;
        _vfs.DirectoryChanged += OnDirectoryChanged;

        // Initialize Root Node in the center of the Grid (0, 0)
        var rootVis = new VisualNode(_vfs.Root) { X = 0, Y = 0, Opacity = 1.0, IsCurrentDir = true };
        Nodes.Add(rootVis);

        // Listen for SIGKILL from CpuArena
        EventBus.MalwareKilled += OnMalwareKilled;
    }

    private void OpenTerminal()
    {
        if (_terminalWindow == null)
        {
            _terminalWindow = new SyncCity.Views.TerminalWindow();
            _terminalWindow.DataContext = this;
        }
        
        _terminalWindow.Show();
        // If it was already open but hidden, Show() brings it to the foreground
    }

    public string GetPrompt()
    {
        return $"root@termicore:{_vfs.CurrentDirectory.GetFullPath()}$ ";
    }

    public string ExecuteTerminalCommand(string cmd)
    {
        cmd = cmd.Trim();
        if (string.IsNullOrEmpty(cmd)) return "";

        // Add to command history
        _commandHistory.Add(cmd);
        _historyIndex = _commandHistory.Count; // Reset to end

        // Ransomware trigger detection
        if (cmd == "./ransomware.sh" || cmd == "execute payload")
        {
            StartRansomware();
            return "[CRITICAL] SYSTEM COMPROMISED: UNAUTHORIZED KERNEL ACCESS";
        }

        string output = _vfs.ExecuteCommand(cmd);

        if (cmd.StartsWith("cat ") && !output.StartsWith("cat:") && !output.StartsWith("Error:"))
        {
            string fileName = cmd.Substring(4).Trim();
            FileReadRequested?.Invoke(this, new FileReadEventArgs(fileName, output));
        }

        return output;
    }

    /// <summary>Navigate command history. Returns the command at the new index, or null if at bounds.</summary>
    public string? NavigateHistory(int direction)
    {
        int newIndex = _historyIndex + direction;
        if (newIndex < 0) newIndex = 0;
        if (newIndex >= _commandHistory.Count)
        {
            _historyIndex = _commandHistory.Count;
            return ""; // Clear input when going past end
        }
        _historyIndex = newIndex;
        return _commandHistory[_historyIndex];
    }

    private void StartRansomware()
    {
        // Broadcast to CpuArena
        EventBus.PublishMalwareSpawned();

        // Start encryption timer
        _encryptionTimer?.Stop();
        _encryptionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _encryptionTimer.Tick += (_, _) => EncryptRandomFile();
        _encryptionTimer.Start();
    }

    private void EncryptRandomFile()
    {
        _dispatcher.InvokeAsync(() =>
        {
            // Find all non-directory, non-encrypted visual nodes
            var files = new System.Collections.Generic.List<VisualNode>();
            foreach (var vn in Nodes)
            {
                if (!vn.Node.IsDirectory && !vn.Node.Name.EndsWith(".enc"))
                    files.Add(vn);
            }

            if (files.Count == 0)
            {
                // Everything encrypted
                _encryptionTimer?.Stop();
                TerminalOutputRequested?.Invoke("\n[RANSOMWARE] All files encrypted. Pay 5 BTC to decrypt.");
                return;
            }

            var victim = files[_rng.Next(files.Count)];
            string oldName = victim.Node.Name;
            victim.Node.Name = oldName + ".enc";
            victim.Node.Color = "#FF0000";
            TerminalOutputRequested?.Invoke("\n[RANSOMWARE] Encrypted: " + oldName + " -> " + victim.Node.Name);
        });
    }

    private void OnMalwareKilled()
    {
        _dispatcher.InvokeAsync(() =>
        {
            _encryptionTimer?.Stop();
            _encryptionTimer = null;
            TerminalOutputRequested?.Invoke("\n[SYSTEM] THREAT NEUTRALIZED. KERNEL SECURED.");
        });
    }

    private void OnNodeCreated(VfsNode newNode)
    {
        _dispatcher.InvokeAsync(() =>
        {
            // Find parent visual node
            var parentVis = GetVisualNode(newNode.Parent!);
            if (parentVis == null) return;

            // Calculate a simple radial layout around the parent
            int siblingCount = newNode.Parent!.Children.Count;
            double angle = (siblingCount * 45) * (Math.PI / 180.0); // 45 degrees apart
            double radius = newNode.IsDirectory ? 15.0 : 4.0; // 3D units

            double targetX = parentVis.X + (Math.Cos(angle) * radius);
            double targetY = parentVis.Y + (Math.Sin(angle) * radius);

            var visNode = new VisualNode(newNode)
            {
                X = targetX,
                Y = targetY,
                OrbitAngle = angle,
                OrbitRadius = radius
            };

            var link = new VisualLink(parentVis, visNode);

            Nodes.Add(visNode);
            Links.Add(link);

            // Trigger enter animation manually (simulate via code or let XAML EventTriggers handle it)
            // Here we just set Opacity = 1.0 for now, we'll use XAML EventTriggers for the pop.
            visNode.Opacity = 1.0;
        });
    }

    private void OnNodeDeleted(VfsNode deletedNode)
    {
        _dispatcher.InvokeAsync(() =>
        {
            var visNode = GetVisualNode(deletedNode);
            if (visNode != null)
            {
                Nodes.Remove(visNode);
                // Clean up links
                for (int i = Links.Count - 1; i >= 0; i--)
                {
                    if (Links[i].Child == visNode || Links[i].Parent == visNode)
                    {
                        Links.RemoveAt(i);
                    }
                }
            }
        });
    }

    private void OnDirectoryChanged(VfsNode newDir)
    {
        _dispatcher.InvokeAsync(() =>
        {
            VisualNode? targetVis = null;
            foreach (var node in Nodes)
            {
                node.IsCurrentDir = (node.Node == newDir);
                if (node.IsCurrentDir) targetVis = node;
            }

            if (targetVis != null)
            {
                CameraFocusRequested?.Invoke(this, new CameraFocusEventArgs(targetVis.X, targetVis.Y));
            }
        });
    }

    private VisualNode? GetVisualNode(VfsNode node)
    {
        foreach (var vis in Nodes)
        {
            if (vis.Node == node) return vis;
        }
        return null;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
