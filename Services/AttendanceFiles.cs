using Microsoft.AspNetCore.Hosting;
namespace TSSC.Unified.Services;
public static class AttendanceFiles
{
    public static string? Resolve(IWebHostEnvironment env, string filePath)
    {
        var legacy = filePath.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase);   // files from the first version
        var root = Path.GetFullPath(legacy ? env.WebRootPath : Path.Combine(env.ContentRootPath, "App_Data"));
        var full = Path.GetFullPath(Path.Combine(root, filePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(full) ? full : null;
    }
}
