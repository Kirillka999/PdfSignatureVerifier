namespace PdfSignatureVerifier.Models;

public class VerifyResponse
{
    public bool IsValid { get; set; }
    public List<SignerInfo> Signers { get; set; } = new();
    public string? ErrorMessage { get; set; }
}