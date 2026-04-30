using System.Text.RegularExpressions;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;

namespace PdfSignatureVerifier.Services;

public class GoogleDriveDownloader : IGoogleDriveDownloader
{
    private readonly DriveService _service;

    public GoogleDriveDownloader()
    {
        var credential = GoogleCredential.GetApplicationDefault()
            .CreateScoped(DriveService.ScopeConstants.DriveReadonly);

        _service = new DriveService(new BaseClientService.Initializer()
        {
            HttpClientInitializer = credential,
            ApplicationName = "PdfSignatureVerifier"
        });
    }

    public async Task<byte[]> DownloadFileAsync(string urlOrId)
    {
        string fileId = ExtractId(urlOrId);
        
        if (string.IsNullOrEmpty(fileId))
        {
            throw new ArgumentException("Невірний формат посилання на Google Drive. Очікується посилання з ідентифікатором файлу.");
        }

        var request = _service.Files.Get(fileId);
        using var memoryStream = new MemoryStream();
        await request.DownloadAsync(memoryStream);
        return memoryStream.ToArray();
    }

    private string ExtractId(string input)
    {
        var match = Regex.Match(input, @"(?:id=|\/d\/)([a-zA-Z0-9_-]{25,})");
        if (match.Success)
        {
            return match.Groups[1].Value;
        }
        return input;
    }
}
