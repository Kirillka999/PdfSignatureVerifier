using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;

namespace PdfSignatureVerifier;

public class GoogleDriveDownloader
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

    public async Task<byte[]> DownloadFileAsync(string fileId)
    {
        var request = _service.Files.Get(fileId);
        using var memoryStream = new MemoryStream();
        await request.DownloadAsync(memoryStream);
        return memoryStream.ToArray();
    }
}
