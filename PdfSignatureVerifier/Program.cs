using PdfSignatureVerifier.EUSignWrapper;

namespace PdfSignatureVerifier;

public class Program
{
    static async Task Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        if (args.Length == 0)
        {
            Console.WriteLine("❌ Помилка: Не вказано шлях до PDF файлу.");
            Console.WriteLine("💡 Використання: PDFSignatureVerifier <шлях_до_файлу.pdf>");
            return;
        }

        string documentPath = args[0];

        if (!File.Exists(documentPath))
        {
            Console.WriteLine($"❌ Файл '{documentPath}' не знайдено!");
            return;
        }

        bool isPdfFormat = false;
        try 
        {
            await using var fileStream = File.OpenRead(documentPath);
            
            // ISO 32000-1: The %PDF- marker should be within the first 1024 bytes.
            int bytesToRead = (int)Math.Min(1024, fileStream.Length);
            var buffer = new byte[bytesToRead];
            int bytesRead = await fileStream.ReadAsync(buffer, 0, bytesToRead, CancellationToken.None);

            // Search for %PDF- (0x25, 0x50, 0x44, 0x46, 0x2D)
            isPdfFormat = CheckPDFMagicBytes(buffer, bytesRead);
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

        Console.WriteLine($"🔍 Читання PDF файлу '{documentPath}'...\n");

        try
        {
            byte[] pdfBytes = await File.ReadAllBytesAsync(documentPath);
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
