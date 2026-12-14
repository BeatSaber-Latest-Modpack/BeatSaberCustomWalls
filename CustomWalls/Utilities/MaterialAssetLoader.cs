using AssetBundleLoadingTools.Utilities;
using CustomWalls.Data;
using CustomWalls.Data.CustomMaterialExtensions;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SiraUtil.Zenject;
using UnityEngine;

namespace CustomWalls.Utilities;

/// <summary>
/// Keeps a list of every wall, and only loads the selected one
/// </summary>
internal class MaterialAssetLoader : IAsyncInitializable, IDisposable
{
    private const string InternalPrefix = @"internalResource\";

    private static readonly string[] InternalFiles =
    [
        "MysticalSnowWalls.pixie",
        "PixelWalls.pixie",
        "PlainWalls.pixie",
        "TransparentWalls.pixie"
    ];

    private readonly PluginConfig config;
    private readonly WallCache cache;
    private readonly SemaphoreSlim loading = new(1, 1);
    private readonly CustomMaterial defaultMaterial = CustomMaterial.DefaultMaterial;
    private readonly WallInfo defaultWall;

    private WallInfo loadedWall;
    private CustomMaterial loadedMaterial;
    private bool isDisposed;

    public MaterialAssetLoader(PluginConfig config, WallCache cache)
    {
        this.config = config;
        this.cache = cache;
        defaultWall = new(defaultMaterial.FileName, defaultMaterial.Descriptor.MaterialName, defaultMaterial.Descriptor.AuthorName, defaultMaterial.Descriptor.Icon);
        Walls = [defaultWall];
    }

    public int SelectedMaterialIdx { get; private set; }
    public IReadOnlyList<WallInfo> Walls { get; private set; }

    /// <summary>
    /// False until the installed walls were found, which can take until after the menu is shown
    /// </summary>
    public bool IsLoaded { get; private set; }

    public event Action WallsLoaded;

    /// <summary>
    /// The selected wall, or the default one while it's still loading
    /// </summary>
    public CustomMaterial GetSelectedMaterial() => loadedMaterial != null && loadedWall == Walls[SelectedMaterialIdx] ? loadedMaterial : defaultMaterial;

    public async Task InitializeAsync(CancellationToken token)
    {
        await LoadWalls();
    }

    /// <summary>
    /// The app context is rebuilt when the game soft restarts; unload the bundle so the new loader can load it again
    /// (Unity refuses to load a bundle that is already loaded).
    /// </summary>
    public void Dispose()
    {
        isDisposed = true;
        Unload();
    }

    /// <summary>
    /// Finds the walls again and loads the selected one
    /// </summary>
    public async Task Reload()
    {
        Plugin.Log.Debug("Reloading the MaterialAssetLoader");
        await LoadWalls();
    }

    /// <summary>
    /// Selects a wall, and loads it in place of the previous one
    /// </summary>
    public async Task<CustomMaterial> Select(int index)
    {
        SelectedMaterialIdx = index;
        config.SelectedWallMaterial = Walls[index].FileName;

        await loading.WaitAsync();
        try
        {
            await LoadSelected();
        }
        finally
        {
            loading.Release();
        }

        return GetSelectedMaterial();
    }

    private async Task LoadWalls()
    {
        await loading.WaitAsync();
        try
        {
            Unload();

            var stopwatch = Stopwatch.StartNew();
            Directory.CreateDirectory(Plugin.AssetPath);
            cache.Load();

            List<WallInfo> walls = [defaultWall];

            foreach (string name in InternalFiles)
            {
                walls.Add(await GetInfo(InternalPrefix + name, Utils.GetResourceLength(GetResourcePath(name)), 0));
            }

            foreach (string fileName in Utils.GetFileNames(Plugin.AssetPath, ["*.pixie", "*.wall"], SearchOption.AllDirectories, true))
            {
                var file = new FileInfo(Path.Combine(Plugin.AssetPath, fileName));
                walls.Add(await GetInfo(fileName, file.Length, file.LastWriteTimeUtc.Ticks));
            }

            cache.Save();
            Walls = walls;
            SelectedMaterialIdx = Math.Max(0, walls.FindIndex(wall => wall.FileName == config.SelectedWallMaterial));
            Plugin.Log.Debug($"Found {walls.Count - 1} walls in {stopwatch.ElapsedMilliseconds}ms");

            await LoadSelected();
        }
        finally
        {
            loading.Release();
        }

        IsLoaded = true;
        WallsLoaded?.Invoke();
    }

    private async Task<WallInfo> GetInfo(string fileName, long length, long lastWriteTicks)
    {
        if (cache.TryGet(fileName, length, lastWriteTicks, out var info)) return info;

        try
        {
            info = await LoadInfo(fileName);
            cache.Add(info, length, lastWriteTicks);
            return info;
        }
        catch (Exception ex)
        {
            var failed = CustomMaterial.CreateError(fileName, ex);
            return new(fileName, failed.Descriptor.MaterialName, failed.Descriptor.AuthorName, failed.Descriptor.Icon);
        }
    }

    /// <summary>
    /// Reads what the list shows of a wall, without converting its shaders
    /// </summary>
    private static async Task<WallInfo> LoadInfo(string fileName)
    {
        var request = IsInternal(fileName, out string resource)
            ? AssetBundle.LoadFromMemoryAsync(Utils.LoadFromResource(resource))
            : AssetBundle.LoadFromFileAsync(Path.Combine(Plugin.AssetPath, fileName));
        var completion = new TaskCompletionSource<AssetBundle>();
        request.completed += _ => completion.SetResult(request.assetBundle);

        var assetBundle = await completion.Task;
        if (!assetBundle) throw new InvalidOperationException("The asset bundle could not be loaded");

        try
        {
            var gameObject = await AssetBundleExtensions.LoadAssetAsync<GameObject>(assetBundle, CustomMaterial.PrefabPath);
            var descriptor = gameObject ? gameObject.GetComponent<MaterialDescriptor>() : null;
            if (!descriptor) throw new InvalidOperationException("The asset bundle has no wall");

            return new(fileName, descriptor.MaterialName, descriptor.AuthorName, descriptor.Icon ? Utils.CreateIcon(descriptor.Icon) : null);
        }
        finally
        {
            assetBundle.Unload(true);
        }
    }

    private async Task LoadSelected()
    {
        var wall = Walls[SelectedMaterialIdx];
        if (wall == loadedWall || isDisposed) return;

        Unload();
        if (wall == defaultWall) return;

        var stopwatch = Stopwatch.StartNew();
        var material = IsInternal(wall.FileName, out string resource)
            ? await CustomMaterial.CreateFromDataAsync(Utils.LoadFromResource(resource), wall.FileName)
            : await CustomMaterial.CreateAsync(wall.FileName);

        if (isDisposed)
        {
            material.Destroy();
            return;
        }

        loadedWall = wall;
        loadedMaterial = material;
        Plugin.Log.Debug($"Loaded '{wall.FileName}' in {stopwatch.ElapsedMilliseconds}ms");
    }

    private void Unload()
    {
        loadedMaterial?.Destroy();
        loadedMaterial = null;
        loadedWall = null;
    }

    private static bool IsInternal(string fileName, out string resource)
    {
        bool isInternal = fileName.StartsWith(InternalPrefix, StringComparison.Ordinal);
        resource = isInternal ? GetResourcePath(fileName.Substring(InternalPrefix.Length)) : null;
        return isInternal;
    }

    private static string GetResourcePath(string name) => $"CustomWalls.Resources.Materials.{name}";
}