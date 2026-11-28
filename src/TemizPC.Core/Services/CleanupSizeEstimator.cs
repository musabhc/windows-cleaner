using System.Runtime.InteropServices;
using TemizPC.Core.Models;

namespace TemizPC.Core.Services;

public sealed class CleanupSizeEstimator
{
    private static readonly EnumerationOptions RecursiveFiles = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint,
        RecurseSubdirectories = true
    };

    private static readonly EnumerationOptions TopLevelFiles = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    public Task<IReadOnlyDictionary<CleanupTaskId, long?>> EstimateAsync(
        IReadOnlyList<CleanupTaskDefinition> tasks,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyDictionary<CleanupTaskId, long?>>(() =>
        {
            var sizes = new Dictionary<CleanupTaskId, long?>(tasks.Count);
            foreach (var task in tasks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                sizes[task.Id] = EstimateTask(task, cancellationToken);
            }

            return sizes;
        }, cancellationToken);
    }

    private static long? EstimateTask(CleanupTaskDefinition task, CancellationToken cancellationToken)
    {
        try
        {
            return task.Strategy switch
            {
                CleanupExecutionStrategy.FileSystem => EstimateFileSystem(task, cancellationToken),
                CleanupExecutionStrategy.RecycleBin when OperatingSystem.IsWindows() => EstimateRecycleBin(),
                _ => null
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static long EstimateFileSystem(CleanupTaskDefinition task, CancellationToken cancellationToken)
    {
        long bytes = 0;
        foreach (var path in task.TargetPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(path);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                continue;
            }

            if (attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            if (attributes.HasFlag(FileAttributes.Directory))
            {
                var directory = new DirectoryInfo(path);
                bytes += task.Id == CleanupTaskId.ThumbnailCache
                    ? ReadSizes(directory, CleanupTaskCatalog.ThumbnailCachePatterns, TopLevelFiles, cancellationToken)
                    : ReadSizes(directory, ["*"], RecursiveFiles, cancellationToken);
            }
            else if (task.Id == CleanupTaskId.CrashDumps)
            {
                bytes += new FileInfo(path).Length;
            }
        }

        return bytes;
    }

    private static long ReadSizes(
        DirectoryInfo directory,
        IReadOnlyList<string> patterns,
        EnumerationOptions options,
        CancellationToken cancellationToken)
    {
        long bytes = 0;
        foreach (var pattern in patterns)
        {
            foreach (var file in directory.EnumerateFiles(pattern, options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                bytes += file.Length;
            }
        }

        return bytes;
    }

    private static long? EstimateRecycleBin()
    {
        // ShellAPI uses byte packing in 32-bit processes.
        if (!Environment.Is64BitProcess)
        {
            var packedInfo = new PackedRecycleBinInfo { StructureSize = Marshal.SizeOf<PackedRecycleBinInfo>() };
            return QueryRecycleBin32(null, ref packedInfo) == 0 ? packedInfo.Size : null;
        }

        var info = new RecycleBinInfo { StructureSize = Marshal.SizeOf<RecycleBinInfo>() };
        return QueryRecycleBin64(null, ref info) == 0 ? info.Size : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RecycleBinInfo
    {
        public int StructureSize;
        public long Size;
        public long ItemCount;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct PackedRecycleBinInfo
    {
        public int StructureSize;
        public long Size;
        public long ItemCount;
    }

    [DllImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int QueryRecycleBin64(string? rootPath, ref RecycleBinInfo info);

    [DllImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int QueryRecycleBin32(string? rootPath, ref PackedRecycleBinInfo info);
}
