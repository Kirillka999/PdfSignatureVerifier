using PdfSignatureVerifier.Models;
using PdfSignatureVerifier.EUSignWrapper;

namespace PdfSignatureVerifier.Services;

public class SignatureVerifierService : ISignatureVerifierService
{
    private static readonly object _lock = new object();

    public VerifyResponse VerifyPdfSignature(byte[] pdfBytes)
    {
        var response = new VerifyResponse();

        try
        {
            int bytesToRead = Math.Min(1024, pdfBytes.Length);
            if (!CheckPDFMagicBytes(pdfBytes, bytesToRead))
            {
                response.IsValid = false;
                response.ErrorMessage = "Файл пошкоджений або не є PDF документом.";
                return response;
            }
        }
        catch (Exception ex)
        {
            response.IsValid = false;
            response.ErrorMessage = $"Системна помилка під час перевірки формату: {ex.Message}";
            return response;
        }

        lock (_lock)
        {
            int res = IEUSignCP.Initialize();
            if (res != IEUSignCP.EU_ERROR_NONE)
            {
                response.IsValid = false;
                response.ErrorMessage = $"Помилка ініціалізації: {IEUSignCP.GetErrorDesc(res)} (Код: 0x{res:X})";
                return response;
            }

            try
            {
                string certsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Certs");
                Directory.CreateDirectory(certsDir);

                res = IEUSignCP.SetFileStoreSettings(
                    certsDir, true, true, false, true, true, true, 3600
                );

                if (res != IEUSignCP.EU_ERROR_NONE)
                {
                    response.IsValid = false;
                    response.ErrorMessage = $"Помилка налаштування сховища: {IEUSignCP.GetErrorDesc(res)}";
                    return response;
                }

                int signsCount;
                res = IEUSignCP.PDFGetSignsCount(pdfBytes, out signsCount);
                bool isPades = true;

                if ((res == IEUSignCP.EU_ERROR_PKI_FORMATS_FAILED || res == IEUSignCP.EU_ERROR_NONE) && signsCount == 0)
                {
                    isPades = false;
                    res = IEUSignCP.GetSignsCount(pdfBytes, out signsCount);
                    if (res != IEUSignCP.EU_ERROR_NONE)
                    {
                        response.IsValid = false;
                        response.ErrorMessage = "У цьому файлі не знайдено жодного електронного підпису (ні PAdES, ні CAdES).";
                        return response;
                    }
                }
                else if (res != IEUSignCP.EU_ERROR_NONE)
                {
                    response.IsValid = false;
                    response.ErrorMessage = $"Помилка парсингу PDF: {IEUSignCP.GetErrorDesc(res)}";
                    return response;
                }

                if (signsCount == 0)
                {
                    response.IsValid = false;
                    response.ErrorMessage = "У цьому файлі не знайдено жодного електронного підпису.";
                    return response;
                }

                bool allValid = true;

                for (int i = 0; i < signsCount; i++)
                {
                    IEUSignCP.EU_SIGN_INFO signInfo;
                    if (isPades)
                    {
                        res = IEUSignCP.PDFVerifyData(i, pdfBytes, out signInfo);
                    }
                    else
                    {
                        if (i == 0)
                        {
                            res = IEUSignCP.VerifyDataInternal(pdfBytes, out _, out signInfo);
                        }
                        else
                        {
                            res = IEUSignCP.VerifyDataInternalSpecific(i, pdfBytes, out _, out signInfo);
                        }
                    }

                    var signer = new SignerInfo();
                    if (res == IEUSignCP.EU_ERROR_NONE)
                    {
                        signer.IsValid = true;
                        signer.FullName = signInfo.subjFullName ?? "";
                        signer.Rnokpp = signInfo.subjDRFOCode ?? "";
                        signer.Organization = signInfo.subjOrg ?? "";
                        signer.Title = signInfo.subjTitle ?? "";
                        signer.Issuer = signInfo.issuer ?? "";

                        if (signInfo.timeAvail)
                        {
                            var t = signInfo.time;
                            string timeType = signInfo.timeStamp ? "Позначка часу (TSA)" : "Локальний час ПК";
                            signer.SignTime = $"{t.wDay:D2}.{t.wMonth:D2}.{t.wYear} {t.wHour:D2}:{t.wMinute:D2}:{t.wSecond:D2} [{timeType}]";
                        }

                        IEUSignCP.FreeSignInfo(ref signInfo);
                    }
                    else
                    {
                        signer.IsValid = false;
                        signer.ErrorMessage = $"{IEUSignCP.GetErrorDesc(res)} (Код помилки: 0x{res:X})";
                        allValid = false;
                    }

                    response.Signers.Add(signer);
                }

                response.IsValid = allValid;
            }
            catch (Exception ex)
            {
                response.IsValid = false;
                response.ErrorMessage = $"Системна помилка під час обробки файлу: {ex.Message}";
            }
            finally
            {
                IEUSignCP.Finalize();
            }
        }

        return response;
    }

    private bool CheckPDFMagicBytes(byte[] buffer, int length)
    {
        ReadOnlySpan<byte> magicSpan = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D };
        return buffer.AsSpan(0, length).IndexOf(magicSpan) != -1;
    }
}
