using PdfSignatureVerifier.EUSignWrapper;

namespace PdfSignatureVerifier;

public class Program
{
    static async Task Main(string[] args)
    {
        // Включаем поддержку UTF-8 для корректного вывода украинских букв в консоль
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        // 1. Проверяем, передан ли аргумент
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

        // 2. Инициализация криптографического ядра
        // ВНИМАНИЕ: рядом с исполняемым файлом (или в докере) должны лежать .cap файлы!
        int res = IEUSignCP.Initialize();
        if (res != IEUSignCP.EU_ERROR_NONE)
        {
            Console.WriteLine($"❌ Помилка ініціалізації: {IEUSignCP.GetErrorDesc(res)} (Код: 0x{res:X})");
            Console.WriteLine("💡 Перевірте наявність файлів *.cap та euscp.so/dylib у робочій директорії.");
            return;
        }

        // 3. Настройка файлового хранилища (для скачивания CRL и сертификатов ЦСК)
        string certsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Certs");
        Directory.CreateDirectory(certsDir);

        res = IEUSignCP.SetFileStoreSettings(
            certsDir, // Путь к сертификатам
            true,     // checkCRLs - проверять списки отзыва
            true,     // autoRefresh - автообновление
            false,    // ownCRLsOnly - качать не только свои
            true,     // fullAndDeltaCRLs - полные и частичные CRL
            true,     // autoDownloadCRLs - САМА скачает списки отзыва из интернета
            true,     // saveLoadedCerts - сохранять скачанные сертификаты серверов
            3600      // expireTime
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
            // 4. Читаем PDF в память (для PAdES библиотека требует массив байт)
            byte[] pdfBytes = await File.ReadAllBytesAsync(documentPath);

            // 5. Получаем количество подписей внутри PDF
            int signsCount;
            res = IEUSignCP.PDFGetSignsCount(pdfBytes, out signsCount);

            if (res != IEUSignCP.EU_ERROR_NONE)
            {
                Console.WriteLine($"❌ Помилка парсингу PDF або формат не підтримується: {IEUSignCP.GetErrorDesc(res)}");
                return;
            }

            if (signsCount == 0)
            {
                Console.WriteLine("⚠️ У цьому PDF файлі не знайдено жодного електронного підпису (PAdES).");
                return;
            }

            Console.WriteLine($"Знайдено підписів: {signsCount}\n");

            // 6. Проверяем каждую подпись в документе
            for (int i = 0; i < signsCount; i++)
            {
                Console.WriteLine($"--- Перевірка підпису #{i + 1} ---");
                
                IEUSignCP.EU_SIGN_INFO signInfo;
                
                // Вызываем проверку конкретной подписи по индексу 'i'
                res = IEUSignCP.PDFVerifyData(i, pdfBytes, out signInfo);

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

                // ВАЖНО: Очищаем память, выделенную под структуру C++, чтобы не было утечек
                IEUSignCP.FreeSignInfo(ref signInfo);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Системна помилка під час обробки файлу: {ex.Message}");
        }
        finally
        {
            // 7. Правильное завершение работы библиотеки (вызывается всегда)
            IEUSignCP.Finalize(); 
        }
    }
}