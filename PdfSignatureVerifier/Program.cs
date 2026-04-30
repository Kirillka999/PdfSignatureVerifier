using PdfSignatureVerifier.Models;
using PdfSignatureVerifier.Services;

namespace PdfSignatureVerifier;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        
        builder.Services.AddSingleton<IGoogleDriveDownloader, GoogleDriveDownloader>();
        builder.Services.AddSingleton<ISignatureVerifierService, SignatureVerifierService>();

        var app = builder.Build();

        app.MapPost("/check-pdf-signature", async (VerifyRequest request, IGoogleDriveDownloader downloader, ISignatureVerifierService verifier) =>
        {
            if (string.IsNullOrWhiteSpace(request.Url))
            {
                return Results.BadRequest(new VerifyResponse { IsValid = false, ErrorMessage = "URL не може бути порожнім." });
            }

            try
            {
                var pdfBytes = await downloader.DownloadFileAsync(request.Url);
                var response = verifier.VerifyPdfSignature(pdfBytes);
                return Results.Ok(response);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new VerifyResponse { IsValid = false, ErrorMessage = ex.Message });
            }
            catch (Exception)
            {
                return Results.StatusCode(500);
            }
        });

        app.Run();
    }
}
