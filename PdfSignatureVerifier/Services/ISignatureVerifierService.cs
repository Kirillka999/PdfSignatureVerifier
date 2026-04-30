using PdfSignatureVerifier.Models;

namespace PdfSignatureVerifier.Services;

public interface ISignatureVerifierService
{
    VerifyResponse VerifyPdfSignature(byte[] pdfBytes);
}
