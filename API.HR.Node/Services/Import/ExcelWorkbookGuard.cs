using System.IO.Compression;
using ClosedXML.Excel;

namespace API.HR.Node.Services.Import;

/// <summary>
/// P0-08 (SEC-FILE-04): the only way imported Excel files are opened. An .xlsx is a ZIP
/// archive, so before ClosedXML expands it the archive is checked against size,
/// entry-count and compression-ratio ceilings (ZIP/XML bomb protection), and the file
/// signature must be a ZIP local header (renamed .exe/.csv/.xls files are refused).
/// Rejections throw <see cref="InvalidOperationException"/> with a user-facing message.
/// </summary>
public static class ExcelWorkbookGuard
{
    public const long MaxFileBytes = 20L * 1024 * 1024;           // compressed upload
    public const long MaxTotalUncompressedBytes = 200L * 1024 * 1024;
    public const int MaxEntries = 10_000;
    public const double MaxCompressionRatio = 250d;               // per entry, for entries > 1 MB

    public static XLWorkbook Open(Stream input)
    {
        var stream = EnsureSeekable(input);
        Validate(stream);
        stream.Position = 0;
        return new XLWorkbook(stream);
    }

    public static void Validate(Stream stream)
    {
        if (stream.Length == 0)
        {
            throw new InvalidOperationException("ملف Excel فارغ.");
        }

        if (stream.Length > MaxFileBytes)
        {
            throw new InvalidOperationException($"حجم ملف Excel يتجاوز الحد المسموح ({MaxFileBytes / (1024 * 1024)} ميغابايت).");
        }

        stream.Position = 0;
        Span<byte> signature = stackalloc byte[4];
        if (stream.Read(signature) != 4 || signature[0] != 0x50 || signature[1] != 0x4B || signature[2] != 0x03 || signature[3] != 0x04)
        {
            throw new InvalidOperationException("الملف ليس ملف Excel صالحاً بصيغة .xlsx.");
        }

        stream.Position = 0;
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count > MaxEntries)
            {
                throw new InvalidOperationException("ملف Excel يحتوي على عدد غير طبيعي من المكونات وتم رفضه.");
            }

            long total = 0;
            foreach (var entry in archive.Entries)
            {
                total += entry.Length;
                if (total > MaxTotalUncompressedBytes)
                {
                    throw new InvalidOperationException("حجم محتوى ملف Excel بعد فك الضغط يتجاوز الحد المسموح وتم رفضه.");
                }

                if (entry.Length > 1024 * 1024 && entry.CompressedLength > 0 &&
                    (double)entry.Length / entry.CompressedLength > MaxCompressionRatio)
                {
                    throw new InvalidOperationException("ملف Excel يحتوي على بيانات مضغوطة بنسبة غير طبيعية (ZIP bomb) وتم رفضه.");
                }
            }
        }
        catch (InvalidDataException)
        {
            throw new InvalidOperationException("ملف Excel تالف أو غير صالح.");
        }
        finally
        {
            stream.Position = 0;
        }
    }

    private static Stream EnsureSeekable(Stream input)
    {
        if (input.CanSeek)
        {
            return input;
        }

        // Non-seekable (e.g. browser upload stream): copy with a hard ceiling.
        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = input.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > MaxFileBytes)
            {
                throw new InvalidOperationException($"حجم ملف Excel يتجاوز الحد المسموح ({MaxFileBytes / (1024 * 1024)} ميغابايت).");
            }
            buffer.Write(chunk, 0, read);
        }
        buffer.Position = 0;
        return buffer;
    }
}
