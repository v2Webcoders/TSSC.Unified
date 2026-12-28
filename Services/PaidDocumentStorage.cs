using Microsoft.AspNetCore.Http;

namespace TSSC.Unified.Services
{
    // Stores one private document per registration under App_Data (not web-accessible).
    public static class PaidDocumentStorage
    {
        public const long MaxBytes = 5 * 1024 * 1024; // 5 MB
        private static readonly string[] Allowed = { ".pdf", ".jpg", ".jpeg", ".png" };

        public static string ContentTypeFor(string ext) => ext.ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            _ => "application/octet-stream"
        };

        // Returns an error message, or null when the file is acceptable.
        public static async Task<string?> ValidateAsync(IFormFile? file)
        {
            if (file == null || file.Length == 0) return "Choose a file.";
            if (file.Length > MaxBytes) return "The file must be 5 MB or smaller.";

            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!Allowed.Contains(ext)) return "Only PDF, JPG or PNG files are allowed.";

            var head = new byte[8];
            await using (var s = file.OpenReadStream())
                _ = await s.ReadAsync(head, 0, head.Length);

            bool pdf = head[0] == 0x25 && head[1] == 0x50 && head[2] == 0x44 && head[3] == 0x46;
            bool jpg = head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF;
            bool png = head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47;

            var ok = ext == ".pdf" ? pdf : ext == ".png" ? png : jpg;
            return ok ? null : "The file content does not match its type. Upload a real PDF, JPG or PNG.";
        }

        public static string Root(string contentRoot) =>
            Path.Combine(contentRoot, "App_Data", "paid-candidate-docs");

        // Saves the file and returns the relative path (projectId/regId.ext).
        public static async Task<string> SaveAsync(string contentRoot, int projectId, int registrationId, IFormFile file)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            var rel = Path.Combine(projectId.ToString(), $"{registrationId}_{Guid.NewGuid():N}{ext}");
            var full = Path.Combine(Root(contentRoot), rel);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await using var fs = new FileStream(full, FileMode.Create);
            await file.CopyToAsync(fs);
            return rel.Replace('\\', '/');
        }

        public static string? Resolve(string contentRoot, string? rel)
        {
            if (string.IsNullOrWhiteSpace(rel)) return null;
            var root = Path.GetFullPath(Root(contentRoot));
            var full = Path.GetFullPath(Path.Combine(root, rel));
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : null;
        }

        public static void Delete(string contentRoot, string? rel)
        {
            var full = Resolve(contentRoot, rel);
            if (full != null) { try { File.Delete(full); } catch { } }
        }
    }
}
