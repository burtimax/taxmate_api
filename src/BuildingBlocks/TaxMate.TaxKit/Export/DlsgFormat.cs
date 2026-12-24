using System.Globalization;
using System.Text;

namespace TaxMate.TaxKit.Export;

/// <summary>
/// Формат файлов программы «Декларация» (DLSG): заголовок 60 байт,
/// затем записи «4 цифры длины в байтах CP1251 + значение».
/// </summary>
public static class DlsgFormat
{
    public const int HeaderLength = 60;
    public const string EncodingName = "windows-1251";

    private static readonly Encoding Cp1251;
    private static readonly DateTime ExcelEpoch = new(1899, 12, 30);

    static DlsgFormat()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Cp1251 = Encoding.GetEncoding(EncodingName);
    }

    public static Encoding Encoding1251 => Cp1251;

    public static string BuildHeader(int taxYear) =>
        "DLSG            Decl" + taxYear.ToString("0000", CultureInfo.InvariantCulture) + "0103" + new string('F', 32);

    public static int ToExcelSerial(DateTime date) =>
        (int)(date.Date - ExcelEpoch).TotalDays;

    public static DateTime FromExcelSerial(int serial) =>
        ExcelEpoch.AddDays(serial);
}

public sealed class DlsgWriter
{
    private readonly MemoryStream _stream = new();
    private readonly Encoding _encoding = DlsgFormat.Encoding1251;

    public DlsgWriter(int taxYear)
    {
        var header = DlsgFormat.BuildHeader(taxYear);
        if (header.Length != DlsgFormat.HeaderLength)
            throw new InvalidOperationException($"Некорректная длина заголовка DLSG: {header.Length}.");

        var headerBytes = Encoding.ASCII.GetBytes(header);
        _stream.Write(headerBytes, 0, headerBytes.Length);
    }

    public void WriteRecord(string? value)
    {
        value ??= "";
        var payload = _encoding.GetBytes(value);
        if (payload.Length > 9999)
            throw new InvalidOperationException("Запись DLSG длиннее 9999 байт.");

        var lengthPrefix = Encoding.ASCII.GetBytes(payload.Length.ToString("0000", CultureInfo.InvariantCulture));
        _stream.Write(lengthPrefix, 0, lengthPrefix.Length);
        _stream.Write(payload, 0, payload.Length);
    }

    public void WriteSection(string tag) => WriteRecord("@" + tag);

    public byte[] ToArray() => _stream.ToArray();
}

public sealed class DlsgDocument
{
    public string Header { get; init; } = "";
    public int TaxYear { get; init; }
    public List<string> Records { get; init; } = [];
}

public static class DlsgReader
{
    public static DlsgDocument Read(byte[] content)
    {
        if (content.Length < DlsgFormat.HeaderLength)
            throw new InvalidOperationException("Файл короче заголовка DLSG.");

        var header = Encoding.ASCII.GetString(content, 0, DlsgFormat.HeaderLength);
        if (!header.StartsWith("DLSG", StringComparison.Ordinal) || !header.Contains("Decl", StringComparison.Ordinal))
            throw new InvalidOperationException("Неожиданный заголовок DLSG: " + header);

        var yearText = header.Substring(20, 4);
        if (!int.TryParse(yearText, NumberStyles.None, CultureInfo.InvariantCulture, out var year))
            throw new InvalidOperationException("Не удалось прочитать год из заголовка DLSG.");

        var encoding = DlsgFormat.Encoding1251;
        var records = new List<string>();
        var pos = DlsgFormat.HeaderLength;
        while (pos + 4 <= content.Length)
        {
            var lengthText = Encoding.ASCII.GetString(content, pos, 4);
            if (!int.TryParse(lengthText, NumberStyles.None, CultureInfo.InvariantCulture, out var length))
                throw new InvalidOperationException($"Некорректная длина записи DLSG на позиции {pos}: '{lengthText}'.");

            pos += 4;
            if (pos + length > content.Length)
                throw new InvalidOperationException("Обрезанная запись DLSG.");

            records.Add(encoding.GetString(content, pos, length));
            pos += length;
        }

        if (pos != content.Length)
            throw new InvalidOperationException("Хвост файла DLSG не разобран.");

        return new DlsgDocument
        {
            Header = header,
            TaxYear = year,
            Records = records
        };
    }

    public static List<DlsgSection> SplitSections(IReadOnlyList<string> records)
    {
        var sections = new List<DlsgSection>();
        var i = 0;
        while (i < records.Count)
        {
            var name = records[i];
            if (!name.StartsWith('@'))
                throw new InvalidOperationException("Ожидалась секция DLSG, получено: " + name);

            i++;
            var fields = new List<string>();
            while (i < records.Count && !records[i].StartsWith('@'))
            {
                fields.Add(records[i]);
                i++;
            }

            sections.Add(new DlsgSection { Name = name, Fields = fields });
        }

        return sections;
    }
}

public sealed class DlsgSection
{
    public string Name { get; init; } = "";
    public List<string> Fields { get; init; } = [];
}
