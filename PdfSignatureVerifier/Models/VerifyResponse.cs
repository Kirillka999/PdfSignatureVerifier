using System.Collections.Generic;

namespace PdfSignatureVerifier.Models;

public class VerifyResponse
{
    public bool IsValid { get; set; }
    public List<SignerInfo> Signers { get; set; } = new();
    public string? ErrorMessage { get; set; }
}

public class SignerInfo
{
    public string FullName { get; set; } = string.Empty;
    public string Rnokpp { get; set; } = string.Empty;
    public string Organization { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string SignTime { get; set; } = string.Empty;
    public bool IsValid { get; set; }
    public string? ErrorMessage { get; set; }
}
