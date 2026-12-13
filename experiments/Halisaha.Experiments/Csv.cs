using System.Globalization;
using System.Text;

namespace Halisaha.Experiments;

/// <summary>Deney sonuçları için küçük CSV yazıcısı: ondalık ayırıcı nokta (kültürden bağımsız), virgül ya da tırnak içeren alan tırnaklı.</summary>
public sealed class Csv
{
    private readonly StringBuilder text = new();
    private readonly int columns;

    public Csv(params string[] header)
    {
        columns = header.Length;
        Line(header);
    }

    public int Rows { get; private set; }

    public void Row(params object?[] values)
    {
        if (values.Length != columns)
        {
            throw new ArgumentException($"Expected {columns} values, got {values.Length}.", nameof(values));
        }

        Line(values.Select(Format));
        Rows++;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public override string ToString() => text.ToString();

    internal static string Format(object? value) => value switch
    {
        null => string.Empty,
        double d => d.ToString("0.######", CultureInfo.InvariantCulture),
        bool b => b ? "1" : "0",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private void Line(IEnumerable<string> fields) =>
        text.Append(string.Join(',', fields.Select(Quote))).Append('\n');

    private static string Quote(string field) =>
        field.IndexOfAny([',', '"', '\n']) >= 0 ? $"\"{field.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : field;
}
