namespace PdfSignatureVerifier.Services;

public interface IGoogleDriveDownloader
{
    Task<byte[]> DownloadFileAsync(string urlOrId);
}
