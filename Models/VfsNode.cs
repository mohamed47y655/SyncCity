using System;
using System.Collections.Generic;

namespace SyncCity.Models;

public class VfsNode
{
    public string Id { get; } = Guid.NewGuid().ToString();
    public string Name { get; set; }
    public bool IsDirectory { get; }
    public string Permissions { get; set; } = "rwxr-xr-x";
    public string Content { get; set; } = "";
    public VfsNode? Parent { get; set; }
    public List<VfsNode> Children { get; } = new();

    // Visual tracking properties
    public double VisualX { get; set; }
    public double VisualY { get; set; }
    public string Color { get; set; }

    public VfsNode(string name, bool isDirectory, VfsNode? parent = null)
    {
        Name = name;
        IsDirectory = isDirectory;
        Parent = parent;
        Color = isDirectory ? "#00FFFF" : "#FF00FF"; // Cyan for dirs, Magenta for files
    }

    public string GetFullPath()
    {
        if (Parent == null) return "/";
        string parentPath = Parent.GetFullPath();
        if (parentPath == "/") return "/" + Name;
        return parentPath + "/" + Name;
    }

    public VfsNode Clone(VfsNode? newParent)
    {
        var clone = new VfsNode(Name, IsDirectory, newParent)
        {
            Permissions = Permissions,
            Content = Content,
            Color = Color
        };

        foreach (var child in Children)
        {
            clone.Children.Add(child.Clone(clone));
        }

        return clone;
    }
}
