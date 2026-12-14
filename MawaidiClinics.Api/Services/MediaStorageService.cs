namespace MawaidiClinics.Api.Services;

public record MediaUploadResult(
    bool Succeeded,
    string? RelativeUrl,
    string? ErrorMessageAr);

public interface IMediaStorageService
{
    Task<MediaUploadResult> SaveDoctorPhotoAsync(
        int clinicId,
        IFormFile? file,
        CancellationToken ct = default);
}

public sealed class MediaStorageService : IMediaStorageService
{
    private const long MaxPhotoBytes = 5 * 1024 * 1024;
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif"
    };

    private readonly IWebHostEnvironment _env;

    public MediaStorageService(IWebHostEnvironment env)
    {
        _env = env;
    }

    public async Task<MediaUploadResult> SaveDoctorPhotoAsync(
        int clinicId,
        IFormFile? file,
        CancellationToken ct = default)
    {
        if (file == null || file.Length <= 0)
            return new MediaUploadResult(false, null, "يرجى اختيار ملف صورة صالح");

        if (file.Length > MaxPhotoBytes)
            return new MediaUploadResult(false, null, "الحد الأقصى لحجم الصورة 5 ميجابايت");

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (string.IsNullOrEmpty(ext) || !AllowedExtensions.Contains(ext))
        {
            if (file.ContentType.Equals("image/png", StringComparison.OrdinalIgnoreCase)) ext = ".png";
            else if (file.ContentType.Equals("image/webp", StringComparison.OrdinalIgnoreCase)) ext = ".webp";
            else if (file.ContentType.Equals("image/gif", StringComparison.OrdinalIgnoreCase)) ext = ".gif";
            else if (file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) ext = ".jpg";
            else return new MediaUploadResult(false, null, "يُسمح فقط برفع الصور (JPG, PNG, WEBP, GIF)");
        }

        await using (var peek = file.OpenReadStream())
        {
            var header = new byte[12];
            var read = await peek.ReadAsync(header, 0, header.Length, ct);
            if (!IsValidImageHeader(header, read, ext))
                return new MediaUploadResult(false, null, "محتوى الملف لا يطابق صيغة صورة صالحة");
        }

        var webRoot = string.IsNullOrWhiteSpace(_env.WebRootPath)
            ? Path.Combine(_env.ContentRootPath, "wwwroot")
            : _env.WebRootPath;
        var uploadDir = Path.Combine(webRoot, "uploads", "doctors");
        Directory.CreateDirectory(uploadDir);

        var fileName = $"doc_{clinicId}_{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(uploadDir, fileName);

        await using (var stream = new FileStream(fullPath, FileMode.Create))
        {
            await file.CopyToAsync(stream, ct);
        }

        return new MediaUploadResult(true, $"/uploads/doctors/{fileName}", null);
    }

    internal static bool IsValidImageHeader(byte[] bytes, int length, string ext)
    {
        if (length < 4) return false;
        if (ext is ".jpg" or ".jpeg")
            return length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
        if (ext == ".png")
            return length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
        if (ext == ".gif")
            return length >= 4 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38;
        if (ext == ".webp")
            return length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
                && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50;
        return false;
    }
}
