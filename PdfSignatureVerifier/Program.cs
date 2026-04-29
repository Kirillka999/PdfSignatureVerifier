using System.Text.RegularExpressions;
using PdfSignatureVerifier.EUSignWrapper;

namespace PdfSignatureVerifier;

public class Program
{
    static async Task Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;   

        if (args.Length == 0)
        {
            Console.WriteLine("❌ Помилка: Не вказано посилання на Google Drive.");
            Console.WriteLine("💡 Використання: PDFSignatureVerifier <посилання_на_Google_Drive>");
            return;
        }

        string inputArgument = args[0];
        byte[] pdfBytes;

        var match = Regex.Match(inputArgument, @"(?:id=|\/d\/)([a-zA-Z0-9_-]{25,})");
        if (!match.Success)
        {
            Console.WriteLine("❌ Помилка: Невірний формат посилання на Google Drive. Очікується посилання з ідентифікатором файлу.");
            return;
        }

        string fileId = match.Groups[1].Value;
        Console.WriteLine($"⬇️ Завантаження файлу з Google Drive (ID: {fileId})...");

        // Перевіряємо чи є файл для локального запуску, але в Docker він буде в /app
        string credPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "service_account.json");
        if (File.Exists(credPath) && Environment.GetEnvironmentVariable("GOOGLE_APPLICATION_CREDENTIALS") == null)
        {
            Environment.SetEnvironmentVariable("GOOGLE_APPLICATION_CREDENTIALS", credPath);
        }

        try
        {
            var downloader = new GoogleDriveDownloader();
            pdfBytes = await downloader.DownloadFileAsync(fileId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Помилка завантаження файлу з Google Drive: {ex.Message}");
            return;
        }

        bool isPdfFormat = false;
        try 
        {
            // ISO 32000-1: The %PDF- marker should be within the first 1024 bytes.
            int bytesToRead = Math.Min(1024, pdfBytes.Length);
            isPdfFormat = CheckPDFMagicBytes(pdfBytes, bytesToRead);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Системна помилка під час перевірки формату: {ex.Message}");
            return;
        }

        if (!isPdfFormat)
        {
            Console.WriteLine($"❌ Файл пошкоджений або не є PDF документом.");
            return;
        }

        bool CheckPDFMagicBytes(byte[] buffer, int length)
        {
            ReadOnlySpan<byte> magicSpan = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D };
            return buffer.AsSpan(0, length).IndexOf(magicSpan) != -1;
        }

        int res = IEUSignCP.Initialize();
        if (res != IEUSignCP.EU_ERROR_NONE)
        {
            Console.WriteLine($"❌ Помилка ініціалізації: {IEUSignCP.GetErrorDesc(res)} (Код: 0x{res:X})");
            return;
        }

        string certsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Certs");
        Directory.CreateDirectory(certsDir);

        res = IEUSignCP.SetFileStoreSettings(
            certsDir, true, true, false, true, true, true, 3600
        );

        if (res != IEUSignCP.EU_ERROR_NONE)
        {
            Console.WriteLine($"❌ Помилка налаштування сховища: {IEUSignCP.GetErrorDesc(res)}");
            IEUSignCP.Finalize();
            return;
        }

        Console.WriteLine($"🔍 Обробка документа...\n");

        try
        {
            int signsCount;
            
            // Спочатку перевіряємо як PAdES (вбудований у PDF підпис)
            res = IEUSignCP.PDFGetSignsCount(pdfBytes, out signsCount);

            bool isPades = true;

            // Якщо сталася помилка формату PKI або підписів не знайдено, 
            // можливо це CAdES (CMS) контейнер, який містить PDF всередині
            if ((res == IEUSignCP.EU_ERROR_PKI_FORMATS_FAILED || res == IEUSignCP.EU_ERROR_NONE) && signsCount == 0)
            {
                isPades = false;
                res = IEUSignCP.GetSignsCount(pdfBytes, out signsCount);
                if (res != IEUSignCP.EU_ERROR_NONE)
                {
                    Console.WriteLine("⚠️ У цьому файлі не знайдено жодного електронного підпису (ні PAdES, ні CAdES).");
                    return;
                }
            }
            else if (res != IEUSignCP.EU_ERROR_NONE)
            {
                Console.WriteLine($"❌ Помилка парсингу PDF: {IEUSignCP.GetErrorDesc(res)}");
                return;
            }

            if (signsCount == 0)
            {
                Console.WriteLine("⚠️ У цьому файлі не знайдено жодного електронного підпису.");
                return;
            }

            Console.WriteLine($"Знайдено підписів: {signsCount} (Формат: {(isPades ? "PAdES" : "CAdES / CMS")})\n");

            for (int i = 0; i < signsCount; i++)
            {
                Console.WriteLine($"--- Перевірка підпису #{i + 1} ---");
                
                IEUSignCP.EU_SIGN_INFO signInfo;

                if (isPades)
                {
                    res = IEUSignCP.PDFVerifyData(i, pdfBytes, out signInfo);
                }
                else
                {
                    // Для CAdES ми отримуємо також і розпаковані дані, але вони нам тут не потрібні
                    if (i == 0) 
                    {
                        res = IEUSignCP.VerifyDataInternal(pdfBytes, out _, out signInfo);
                    } 
                    else 
                    {
                         // Якщо підписів більше одного, використовуємо Specific для конкретного індексу
                         res = IEUSignCP.VerifyDataInternalSpecific(i, pdfBytes, out _, out signInfo);
                    }
                }

                if (res == IEUSignCP.EU_ERROR_NONE)
                {
                    Console.WriteLine("✅ ПІДПИС ДІЙСНИЙ (Математика + Сертифікат зійшлися)");
                    Console.WriteLine($"ПІБ (Власник):   {signInfo.subjFullName}");
                    Console.WriteLine($"РНОКПП (ДРФО):   {signInfo.subjDRFOCode}");
                    Console.WriteLine($"Організація:     {signInfo.subjOrg}");
                    Console.WriteLine($"Посада:          {signInfo.subjTitle}");
                    Console.WriteLine($"Видавець (АЦСК): {signInfo.issuer}");

                    if (signInfo.timeAvail)
                    {
                        var t = signInfo.time;
                        string timeType = signInfo.timeStamp ? "Позначка часу (TSA)" : "Локальний час ПК";
                        Console.WriteLine($"Час підпису:     {t.wDay:D2}.{t.wMonth:D2}.{t.wYear} {t.wHour:D2}:{t.wMinute:D2}:{t.wSecond:D2} [{timeType}]");
                    }
                }
                else
                {
                    Console.WriteLine($"❌ Підпис недійсний або пошкоджений!");
                    Console.WriteLine($"Причина: {IEUSignCP.GetErrorDesc(res)} (Код помилки: 0x{res:X})");
                }
                Console.WriteLine("---------------------------------\n");
                
                if (res == IEUSignCP.EU_ERROR_NONE)
                {
                    IEUSignCP.FreeSignInfo(ref signInfo);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Системна помилка під час обробки файлу: {ex.Message}");
        }
        finally
        {
            IEUSignCP.Finalize(); 
        }
    }
}
