using PdfSignatureVerifier.EUSignWrapper;
using MagicBytesValidator.Services;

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
        
        var validator = new Validator();
        var pdfFileType = validator.Mapping.FindByExtension("pdf")!;


        bool isPdfFormat;
        try 
        {
            await using var fileStream = File.OpenRead(documentPath);
            
            isPdfFormat = await validator.IsValidAsync(
                fileStream, 
                pdfFileType, 
                CancellationToken.None
            );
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
            res = IEUSignCP.PDFGetSignsCount(pdfBytes, out signsCount);

            if (res != IEUSignCP.EU_ERROR_NONE)
            {
                if (res == IEUSignCP.EU_ERROR_PKI_FORMATS_FAILED)
                {
                    Console.WriteLine("⚠️ У цьому PDF файлі не знайдено жодного електронного підпису (PAdES).");
                }
                else
                {
                    Console.WriteLine($"❌ Помилка парсингу PDF: {IEUSignCP.GetErrorDesc(res)}");
                }
                return;
            }

            if (signsCount == 0)
            {
                Console.WriteLine("⚠️ У цьому PDF файлі не знайдено жодного електронного підпису (PAdES).");
                return;
            }

            Console.WriteLine($"Знайдено підписів: {signsCount}\n");

            for (int i = 0; i < signsCount; i++)
            {
                Console.WriteLine($"--- Перевірка підпису #{i + 1} ---");
                
                IEUSignCP.EU_SIGN_INFO signInfo;
                res = IEUSignCP.PDFVerifyData(i, pdfBytes, out signInfo);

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
                IEUSignCP.FreeSignInfo(ref signInfo);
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
