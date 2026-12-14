using CustomWalls.Utilities;
using UnityEngine;

namespace CustomWalls.Data;

/// <summary>
/// What the list shows of a wall, so it doesn't have to be loaded for that
/// </summary>
/// <param name="fileName">Path in the CustomWalls folder, or the name of an internal wall</param>
/// <param name="name">Name of the wall</param>
/// <param name="author">Who made the wall</param>
/// <param name="iconData">The icon as a PNG, or null if there is none</param>
internal class WallInfo(string fileName, string name, string author, byte[] iconData)
{
    private Texture2D icon;

    public WallInfo(string fileName, string name, string author, Texture2D icon) : this(fileName, name, author, (byte[])null)
    {
        this.icon = icon;
    }

    public string FileName { get; } = fileName;
    public string Name { get; } = name ?? string.Empty;
    public string Author { get; } = author ?? string.Empty;
    public byte[] IconData { get; } = iconData;

    public Texture2D Icon
    {
        get
        {
            if (!icon && IconData != null) icon = Utils.LoadTextureRaw(IconData);
            return icon;
        }
    }
}
