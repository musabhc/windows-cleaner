using TemizPC.Core.Models;
using TemizPC.Core.Services;

namespace TemizPC.Tests;

public sealed class CleanupSizeEstimatorTests
{
    [Fact]
    public async Task Estimates_only_targeted_files_and_does_not_modify_them()
    {
        var root = Directory.CreateTempSubdirectory("TemizPC-");
        try
        {
            var nested = root.CreateSubdirectory("nested");
            var thumbnail = Path.Combine(root.FullName, "thumbcache_32.db");
            await File.WriteAllBytesAsync(thumbnail, new byte[70]);
            await File.WriteAllBytesAsync(Path.Combine(root.FullName, "other.db"), new byte[40]);
            await File.WriteAllBytesAsync(Path.Combine(nested.FullName, "iconcache_nested.db"), new byte[90]);

            var estimates = await new CleanupSizeEstimator().EstimateAsync(
            [
                Definition(CleanupTaskId.ThumbnailCache, CleanupExecutionStrategy.FileSystem, root.FullName),
                Definition(CleanupTaskId.LocalTemp, CleanupExecutionStrategy.FileSystem, root.FullName),
                Definition(CleanupTaskId.CrashDumps, CleanupExecutionStrategy.FileSystem, thumbnail),
                Definition(CleanupTaskId.WindowsTemp, CleanupExecutionStrategy.FileSystem, Path.Combine(root.FullName, "absent")),
                Definition(CleanupTaskId.DismStartComponentCleanup, CleanupExecutionStrategy.Command, root.FullName)
            ]);

            Assert.Equal(70, estimates[CleanupTaskId.ThumbnailCache]);
            Assert.Equal(200, estimates[CleanupTaskId.LocalTemp]);
            Assert.Equal(70, estimates[CleanupTaskId.CrashDumps]);
            Assert.Equal(0, estimates[CleanupTaskId.WindowsTemp]);
            Assert.Null(estimates[CleanupTaskId.DismStartComponentCleanup]);
            Assert.Equal(3, root.EnumerateFiles("*", SearchOption.AllDirectories).Count());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static CleanupTaskDefinition Definition(CleanupTaskId id, CleanupExecutionStrategy strategy, string path)
    {
        return new(id, "", "", null, CleanupPreset.Recommended, CleanupRiskLevel.Safe, true, true, strategy, [path]);
    }
}
