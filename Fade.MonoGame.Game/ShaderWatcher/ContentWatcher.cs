using System;
using System.Collections.Generic;
#if !BROWSER
using System.IO;
using System.Threading;
#endif
using Fade.MonoGame.Core;

namespace Microsoft.Xna.Framework.Content.Pipeline.Extra;

// WatchedAsset<T> lives in both desktop and browser builds because Texture/Effect
// system structs (RuntimeTexture, RuntimeEffect) carry it as a field. On
// browser the asset is set once and the UpdatedAt never changes — no watcher.
public struct WatchedAsset<T>
{
    public T Asset;
    public DateTimeOffset UpdatedAt;
    public string assetName;
}

#if !BROWSER
public class ContentWatcher
{
    private readonly ContentManager _manager;
    private FileSystemWatcher _fw;

    private HashSet<string> changedAssetNames;

    private Dictionary<string, DateTimeOffset> assetFullPathToUpdatedAt = new Dictionary<string, DateTimeOffset>();
    private Dictionary<string, Timer> pathToTimer = new Dictionary<string, Timer>();
    private string _rootDirectory;

    // TryRefreshAsset runs for every texture and effect on every frame. Building each one's full path there made
    // about 7 MB of strings a second, which kept .NET's garbage collector busy. The paths are kept here instead,
    // and until the watcher has seen a file change at all there is nothing to look up.
    private readonly Dictionary<string, string> _assetNameToPath = new Dictionary<string, string>();
    private volatile bool _anyChanged;

    private string AssetPath(string assetName)
    {
        if (!_assetNameToPath.TryGetValue(assetName, out var path))
        {
            path = (Path.Combine(_rootDirectory, assetName) + ".xnb").Replace("\\", "/");
            _assetNameToPath[assetName] = path;
        }
        return path;
    }

    public ContentWatcher(ContentManager manager)
    {
        _manager = manager;
        _rootDirectory = _manager.GetRootDirectoryFullPath();
        Directory.CreateDirectory(_rootDirectory);
    }

    public void Init()
    {
        if (_fw != null) throw new InvalidOperationException("already init");

        _fw = new FileSystemWatcher()
        {
            Path = _rootDirectory,
            Filter = "*.xnb",
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        _fw.Changed += OnFileChanged;
        _fw.Created += OnFileCreated;


        _fw.EnableRaisingEvents = true;
        _fw.Error += (sender, args) =>
        {

        };
    }

    private void OnFileCreated(object sender, FileSystemEventArgs e)
    {
        OnFileChanged(sender, e);
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        lock (assetFullPathToUpdatedAt)
        {
            if (pathToTimer.TryGetValue(e.FullPath, out var timer))
            {
                timer?.Dispose();
            }

            pathToTimer[e.FullPath] = new Timer(_ =>
            {
                lock (assetFullPathToUpdatedAt)
                {
                    assetFullPathToUpdatedAt[e.FullPath.Replace("\\", "/")] = DateTimeOffset.Now;
                    _anyChanged = true;
                }
            }, null, 300, Timeout.Infinite);
        }
    }

    public bool TryRefreshAsset<T>(ref WatchedAsset<T> current)
    {
        // nothing has changed on disk since the game started: every asset is as it was loaded
        if (!_anyChanged) return false;

        lock (assetFullPathToUpdatedAt)
        {
            var assetPath = AssetPath(current.assetName);
            if (assetFullPathToUpdatedAt.TryGetValue(assetPath, out var existing))
            {
                if (existing > current.UpdatedAt)
                {
                    _manager.UnloadAsset(current.assetName);
                    current.Asset = _manager.Load<T>(current.assetName);
                    current.UpdatedAt = existing;
                    return true;
                }
            }
            else
            {
                throw new InvalidOperationException($"Cannot refresh asset that was not watched. {current.assetName}");
            }
        }

        return false;

    }

    public WatchedAsset<T> Watch<T>(string assetName)
    {
        lock (assetFullPathToUpdatedAt)
        {
            var now = DateTimeOffset.Now;
            var assetPath = AssetPath(assetName);

            assetFullPathToUpdatedAt[assetPath] = now;
            var asset = _manager.Load<T>(assetName);
            return new WatchedAsset<T>
            {
                Asset = asset,
                UpdatedAt = now,
                assetName = assetName
            };
        }
    }

    public static string ConvertFullPathToAssetName(string fullPath)
    {
        return "";
    }
}
#endif
