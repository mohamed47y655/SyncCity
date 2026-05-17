using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SyncCity.Models;

namespace SyncCity.Core.Terminal;

public class VirtualFileSystem
{
    public VfsNode Root { get; }
    public VfsNode CurrentDirectory { get; private set; }

    public event Action<VfsNode>? NodeCreated;
    public event Action<VfsNode>? NodeDeleted;

    public string? ActiveFileCoreColor { get; private set; }
    public string? ActiveFolderColor { get; private set; }

    private readonly Dictionary<string, string> _colorPalette = new(StringComparer.OrdinalIgnoreCase)
    {
        { "red", "#FF0000" },
        { "green", "#00FF00" },
        { "blue", "#0000FF" },
        { "yellow", "#FFFF00" },
        { "cyan", "#00FFFF" },
        { "magenta", "#FF00FF" },
        { "white", "#FFFFFF" },
        { "orange", "#FFA500" },
        { "purple", "#800080" },
        { "lime", "#00FF00" }
    };
    public event Action<VfsNode>? DirectoryChanged;

    public VirtualFileSystem()
    {
        Root = new VfsNode("root", true); // Core system node
        CurrentDirectory = Root;
    }

    private readonly List<string> _commandHistory = new();

    public string ExecuteCommand(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        
        _commandHistory.Add(input);

        // Handle redirection for echo
        string redirectTarget = "";
        bool isRedirect = false;
        
        if (input.Contains(" > "))
        {
            var redirParts = input.Split(new[] { " > " }, 2, StringSplitOptions.None);
            input = redirParts[0].Trim();
            redirectTarget = redirParts[1].Trim();
            isRedirect = true;
        }

        // Basic parsing (handles quotes for echo)
        var parts = new List<string>();
        var currentPart = new System.Text.StringBuilder();
        bool inQuotes = false;

        foreach (char c in input)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (currentPart.Length > 0)
                {
                    parts.Add(currentPart.ToString());
                    currentPart.Clear();
                }
            }
            else
            {
                currentPart.Append(c);
            }
        }
        if (currentPart.Length > 0) parts.Add(currentPart.ToString());

        if (parts.Count == 0) return "";

        string cmd = parts[0].ToLowerInvariant();
        string[] args = parts.Skip(1).ToArray();

        try
        {
            string output = cmd switch
            {
                "pwd" => CurrentDirectory.GetFullPath(),
                "ls" => ExecuteLs(args),
                "mkdir" => ExecuteMkdir(args),
                "rmdir" => ExecuteRmdir(args),
                "touch" => ExecuteTouch(args),
                "cat" => ExecuteCat(args),
                "cd" => ExecuteCd(args),
                "rm" => ExecuteRm(args),
                "cp" => ExecuteCp(args),
                "mv" => ExecuteMv(args),
                "echo" => ExecuteEcho(args),
                "grep" => ExecuteGrep(args),
                "colors" => ExecuteColors(),
                "setcolor" => ExecuteSetColor(args),
                "ps" => ExecutePs(args),
                "kill" => ExecuteKill(args),
                "history" => ExecuteHistory(args),
                "top" => ExecuteTop(),
                "help" => ExecuteHelp(),
                "clear" => "CLEAR",
                _ => $"bash: {cmd}: command not found"
            };

            if (isRedirect && !string.IsNullOrEmpty(redirectTarget) && output != "CLEAR" && !output.StartsWith("bash:"))
            {
                var file = CurrentDirectory.Children.FirstOrDefault(c => !c.IsDirectory && c.Name == redirectTarget);
                if (file == null)
                {
                    file = new VfsNode(redirectTarget, false, CurrentDirectory);
                    CurrentDirectory.Children.Add(file);
                    NodeCreated?.Invoke(file);
                }
                file.Content = output;
                return ""; // Output went to file
            }

            return output;
        }
        catch (Exception ex)
        {
            return $"Error: {ex.Message}";
        }
    }

    private string ExecuteHelp()
    {
        return @"=== TermiCore Command Reference (RedHat RH104 Emulator) ===

[ DIRECTORY MANAGEMENT ]
pwd             : Print Working Directory.
ls              : List directory contents.
cd              : Change directory (e.g., 'cd myfolder' or 'cd ..').
mkdir           : Create a new directory (e.g., 'mkdir newdir').
rmdir           : Remove an empty directory.

[ FILE MANIPULATION ]
touch           : Create a new empty file (e.g., 'touch file.txt').
cat             : Display file contents on the screen.
cp              : Copy files or directories (e.g., 'cp file1 file2').
mv              : Move or rename files/directories.
rm              : Remove a file (use 'rm -r' for directories).

[ PROCESS MANAGEMENT ]
ps              : Report a snapshot of current processes (use -A for all).
top             : Display dynamic real-time view of running processes.
kill            : Send a signal to a process (e.g., 'kill -9 <PID>').

[ SYSTEM & SIMULATION ]
echo            : Print text to the screen or write to a file.
grep            : Search for a specific word/pattern within a file.
history         : Show command history (modifiers: tail, less).
colors          : Display all available colors for 3D simulation cores.
setcolor        : Usage -> setcolor <file|folder> <color_name>.
clear           : Clear the terminal screen.
help            : Display this command reference list.

[ CYBER ATTACKS ]
./ransomware.sh : Execute a simulated ransomware attack payload.";
    }

    private string ExecuteColors()
    {
        return "Available core colors:\n" + string.Join(", ", _colorPalette.Keys);
    }

    private string ExecuteSetColor(string[] args)
    {
        if (args.Length < 2) return "[-] Usage: setcolor <file|folder> <color_name>";
        
        string target = args[0].ToLower();
        string colorName = args[1].ToLower();

        if (target != "file" && target != "folder")
            return "[-] Unknown target. Use 'file' or 'folder'.";

        if (_colorPalette.TryGetValue(colorName, out string? hexColor))
        {
            bool isFolder = target == "folder";
            
            if (isFolder)
                ActiveFolderColor = hexColor;
            else
                ActiveFileCoreColor = hexColor;

            ApplyColorToTree(Root, hexColor, isFolder);
            return $"[+] Core color set to {colorName.ToUpper()}.";
        }
        return "[-] Unknown color. Type 'colors' to see available options.";
    }

    private void ApplyColorToTree(VfsNode node, string hexColor, bool targetIsFolder)
    {
        if (node.IsDirectory == targetIsFolder)
        {
            node.Color = hexColor;
        }

        foreach (var child in node.Children)
        {
            ApplyColorToTree(child, hexColor, targetIsFolder);
        }
    }

    private string ExecutePs(string[] args)
    {
        bool allUsers = args.Length > 0 && args[0] == "-a";
        
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(allUsers ? "  PID TTY          TIME CMD                 USER" : "  PID TTY          TIME CMD");
        sb.AppendLine(allUsers ? "    1 ?        00:00:02 systemd             root" : " 4591 pts/0    00:00:00 bash");
        sb.AppendLine(allUsers ? "   42 ?        00:00:00 kworker/u4:2        root" : " 5892 pts/0    00:00:00 termicore");
        sb.AppendLine(allUsers ? "  450 ?        00:00:01 NetworkManager      root" : " 5893 pts/0    00:00:00 ps");
        if (allUsers)
        {
            sb.AppendLine("  892 tty1     00:00:00 Xorg                root");
            sb.AppendLine(" 4591 pts/0    00:00:00 bash                student");
            sb.AppendLine(" 5892 pts/0    00:00:00 termicore           student");
        }
        return sb.ToString().TrimEnd();
    }

    private string ExecuteKill(string[] args)
    {
        if (args.Length == 0) return "[-] Usage: kill [-signal] <PID>";

        string signal = "-15";
        string pid = args[0];

        if (args.Length > 1)
        {
            signal = args[0];
            pid = args[1];
        }

        return signal switch
        {
            "-9" => $"[!] Sent SIGKILL (9) to PID {pid}. Process killed forcefully (Potential data corruption).",
            "-1" => $"[+] Sent SIGHUP (1) to PID {pid}. Process restarting.",
            "-15" or _ => $"[-] Sent SIGTERM (15) to PID {pid}. Process terminating gracefully."
        };
    }

    private string ExecuteHistory(string[] args)
    {
        if (_commandHistory.Count == 0) return "";

        bool isTail = args.Length > 0 && args[0].ToLower() == "tail";
        bool isLess = args.Length > 0 && args[0].ToLower() == "less";

        var historyToPrint = isTail ? _commandHistory.Skip(Math.Max(0, _commandHistory.Count - 10)).ToList() : _commandHistory;
        int startIndex = isTail ? Math.Max(1, _commandHistory.Count - 9) : 1;

        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < historyToPrint.Count; i++)
        {
            sb.AppendLine($"{startIndex + i,5}  {historyToPrint[i]}");
        }

        if (isLess)
        {
            sb.AppendLine();
            sb.AppendLine("(END) - Press 'q' to quit less mode");
        }

        return sb.ToString().TrimEnd();
    }

    private string ExecuteTop()
    {
        return @"top - 15:30:02 up 1 day,  2:14,  1 user,  load average: 0.14, 0.08, 0.01
Tasks: 145 total,   1 running, 144 sleeping,   0 stopped,   0 zombie
%Cpu(s):  1.5 us,  0.5 sy,  0.0 ni, 98.0 id,  0.0 wa,  0.0 hi,  0.0 si,  0.0 st
MiB Mem :   7954.2 total,   2453.1 free,   3102.5 used,   2398.6 buff/cache
MiB Swap:   2048.0 total,   2048.0 free,      0.0 used.   4201.3 avail Mem

  PID USER      PR  NI    VIRT    RES    SHR S  %CPU  %MEM     TIME+ COMMAND
 5892 student   20   0 1542304 452140  89420 S   4.2   5.5   0:14.23 termicore
  892 root      20   0 2415120 185200 125100 S   1.5   2.2   2:45.10 Xorg
 1045 student   20   0 3512800 651200 241000 S   0.8   8.0   5:12.33 chrome
    1 root      20   0  168540  12400   8500 S   0.0   0.1   0:02.15 systemd";
    }

    private string ExecuteLs(string[] args)
    {
        if (CurrentDirectory.Children.Count == 0) return "";
        var output = new List<string>();
        foreach (var child in CurrentDirectory.Children.OrderByDescending(c => c.IsDirectory).ThenBy(c => c.Name))
        {
            string marker = child.IsDirectory ? "/" : "";
            output.Add($"{child.Permissions} {child.Name}{marker}");
        }
        return string.Join("\n", output);
    }

    private string ExecuteMkdir(string[] args)
    {
        if (args.Length == 0) return "mkdir: missing operand";
        string name = args[0];
        if (CurrentDirectory.Children.Any(c => c.Name == name)) return $"mkdir: cannot create directory '{name}': File exists";
        var newNode = new VfsNode(name, true, CurrentDirectory);
        CurrentDirectory.Children.Add(newNode);
        NodeCreated?.Invoke(newNode);
        return "";
    }

    private string ExecuteRmdir(string[] args)
    {
        if (args.Length == 0) return "rmdir: missing operand";
        string name = args[0];
        var target = CurrentDirectory.Children.FirstOrDefault(c => c.Name == name);
        if (target == null) return $"rmdir: failed to remove '{name}': No such file or directory";
        if (!target.IsDirectory) return $"rmdir: failed to remove '{name}': Not a directory";
        if (target.Children.Count > 0) return $"rmdir: failed to remove '{name}': Directory not empty";

        CurrentDirectory.Children.Remove(target);
        NodeDeleted?.Invoke(target);
        return "";
    }

    private string ExecuteTouch(string[] args)
    {
        if (args.Length == 0) return "touch: missing file operand";
        string name = args[0];
        if (CurrentDirectory.Children.Any(c => c.Name == name)) return ""; 
        var newNode = new VfsNode(name, false, CurrentDirectory);
        CurrentDirectory.Children.Add(newNode);
        NodeCreated?.Invoke(newNode);
        return "";
    }

    private string ExecuteCat(string[] args)
    {
        if (args.Length == 0) return "cat: missing file operand";
        string name = args[0];
        var target = CurrentDirectory.Children.FirstOrDefault(c => c.Name == name);
        if (target == null) return $"cat: {name}: No such file or directory";
        if (target.IsDirectory) return $"cat: {name}: Is a directory";
        return target.Content;
    }

    private string ExecuteCd(string[] args)
    {
        if (args.Length == 0 || args[0] == "/")
        {
            CurrentDirectory = Root;
            DirectoryChanged?.Invoke(CurrentDirectory);
            return "";
        }
        string path = args[0];
        if (path == "..")
        {
            if (CurrentDirectory.Parent != null)
            {
                CurrentDirectory = CurrentDirectory.Parent;
                DirectoryChanged?.Invoke(CurrentDirectory);
            }
            return "";
        }
        var target = CurrentDirectory.Children.FirstOrDefault(c => c.IsDirectory && c.Name == path);
        if (target != null)
        {
            CurrentDirectory = target;
            DirectoryChanged?.Invoke(CurrentDirectory);
            return "";
        }
        return $"bash: cd: {path}: No such file or directory";
    }

    private string ExecuteRm(string[] args)
    {
        if (args.Length == 0) return "rm: missing operand";
        bool recursive = false;
        string name = args[0];
        if (args[0] == "-r" || args[0] == "-rf")
        {
            recursive = true;
            if (args.Length < 2) return "rm: missing operand";
            name = args[1];
        }
        var target = CurrentDirectory.Children.FirstOrDefault(c => c.Name == name);
        if (target == null) return $"rm: cannot remove '{name}': No such file or directory";
        if (target.IsDirectory && !recursive) return $"rm: cannot remove '{name}': Is a directory";

        // Collect all nodes to delete recursively to fire events
        void DeleteRecursive(VfsNode n)
        {
            foreach (var child in n.Children.ToList()) DeleteRecursive(child);
            NodeDeleted?.Invoke(n);
        }
        DeleteRecursive(target);
        CurrentDirectory.Children.Remove(target);
        return "";
    }

    private string ExecuteCp(string[] args)
    {
        if (args.Length < 2) return "cp: missing file operand";
        string srcName = args[0];
        string destName = args[1];

        var src = CurrentDirectory.Children.FirstOrDefault(c => c.Name == srcName);
        if (src == null) return $"cp: cannot stat '{srcName}': No such file or directory";

        var destDir = CurrentDirectory;
        var destTarget = CurrentDirectory.Children.FirstOrDefault(c => c.Name == destName);

        if (destTarget != null && destTarget.IsDirectory)
        {
            destDir = destTarget;
            destName = srcName;
        }

        var clone = src.Clone(destDir);
        clone.Name = destName;

        destDir.Children.Add(clone);
        
        void NotifyRecursive(VfsNode n)
        {
            NodeCreated?.Invoke(n);
            foreach (var child in n.Children) NotifyRecursive(child);
        }
        NotifyRecursive(clone);

        return "";
    }

    private string ExecuteMv(string[] args)
    {
        if (args.Length < 2) return "mv: missing file operand";
        string srcName = args[0];
        string destName = args[1];

        var src = CurrentDirectory.Children.FirstOrDefault(c => c.Name == srcName);
        if (src == null) return $"mv: cannot stat '{srcName}': No such file or directory";

        var destTarget = CurrentDirectory.Children.FirstOrDefault(c => c.Name == destName);
        
        // Rename in place
        if (destTarget == null)
        {
            src.Name = destName;
            return "";
        }

        // Move to directory
        if (destTarget.IsDirectory)
        {
            CurrentDirectory.Children.Remove(src);
            NodeDeleted?.Invoke(src);

            src.Parent = destTarget;
            destTarget.Children.Add(src);
            NodeCreated?.Invoke(src);
            return "";
        }

        // Overwrite file
        CurrentDirectory.Children.Remove(destTarget);
        NodeDeleted?.Invoke(destTarget);
        src.Name = destName;
        return "";
    }

    private string ExecuteEcho(string[] args)
    {
        if (args.Length == 0) return "";
        return string.Join(" ", args);
    }

    private string ExecuteGrep(string[] args)
    {
        if (args.Length < 2) return "grep: missing pattern or file operand";
        string pattern = args[0];
        string name = args[1];

        var file = CurrentDirectory.Children.FirstOrDefault(c => c.Name == name);
        if (file == null) return $"grep: {name}: No such file or directory";
        if (file.IsDirectory) return $"grep: {name}: Is a directory";

        var matches = new List<string>();
        var lines = file.Content.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            if (Regex.IsMatch(line, pattern, RegexOptions.IgnoreCase))
            {
                matches.Add(line);
            }
        }
        return string.Join("\n", matches);
    }
}
