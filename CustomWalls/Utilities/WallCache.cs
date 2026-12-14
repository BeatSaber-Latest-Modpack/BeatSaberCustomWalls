using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CustomWalls.Data;
using IPA.Utilities;

namespace CustomWalls.Utilities;

/// <summary>
/// Remembers what the list shows of every wall, so that they don't have to be loaded on every launch
/// </summary>
internal class WallCache
{
    private const int Version = 1;

    private readonly string cachePath = Path.Combine(UnityGame.UserDataPath, "CustomWalls", "cache");

    private Dictionary<string, Entry> entries = [];
    private Dictionary<string, Entry> newEntries = [];
    private bool hasChanged;

    public void Load()
    {
        entries = [];
        newEntries = [];
        hasChanged = false;
        if (!File.Exists(cachePath)) return;

        try
        {
            using var reader = new BinaryReader(File.OpenRead(cachePath));
            if (reader.ReadInt32() != Version) return;

            var loadedEntries = new Dictionary<string, Entry>();
            for (int i = reader.ReadInt32(); i > 0; i--)
            {
                string fileName = reader.ReadString();
                long length = reader.ReadInt64();
                long lastWriteTicks = reader.ReadInt64();
                string name = reader.ReadString();
                string author = reader.ReadString();
                int iconLength = reader.ReadInt32();
                loadedEntries[fileName] = new(length, lastWriteTicks, new(fileName, name, author, iconLength == 0 ? null : reader.ReadBytes(iconLength)));
            }

            entries = loadedEntries;
        }
        catch (Exception ex)
        {
            Plugin.Log.Warn($"Couldn't read the wall cache, every wall will be loaded again\n{ex}");
        }
    }

    public bool TryGet(string fileName, long length, long lastWriteTicks, out WallInfo info)
    {
        info = null;
        if (!entries.TryGetValue(fileName, out var entry) || entry.Length != length || entry.LastWriteTicks != lastWriteTicks) return false;

        info = entry.Info;
        newEntries[fileName] = entry;
        return true;
    }

    public void Add(WallInfo info, long length, long lastWriteTicks)
    {
        newEntries[info.FileName] = new(length, lastWriteTicks, info);
        hasChanged = true;
    }

    /// <summary>
    /// Writes the walls that were added or used since <see cref="Load"/>, if that's different from what's in the cache
    /// </summary>
    public void Save()
    {
        if (!hasChanged && entries.Keys.All(newEntries.ContainsKey)) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            string temporaryPath = cachePath + ".tmp";

            using (var writer = new BinaryWriter(File.Create(temporaryPath)))
            {
                writer.Write(Version);
                writer.Write(newEntries.Count);
                foreach (var entry in newEntries.Values)
                {
                    writer.Write(entry.Info.FileName);
                    writer.Write(entry.Length);
                    writer.Write(entry.LastWriteTicks);
                    writer.Write(entry.Info.Name);
                    writer.Write(entry.Info.Author);
                    writer.Write(entry.Info.IconData?.Length ?? 0);
                    if (entry.Info.IconData != null) writer.Write(entry.Info.IconData);
                }
            }

            File.Delete(cachePath);
            File.Move(temporaryPath, cachePath);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warn($"Couldn't save the wall cache\n{ex}");
        }
    }

    private class Entry(long length, long lastWriteTicks, WallInfo info)
    {
        public long Length { get; } = length;
        public long LastWriteTicks { get; } = lastWriteTicks;
        public WallInfo Info { get; } = info;
    }
}
