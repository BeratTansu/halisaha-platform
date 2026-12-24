using Halisaha.Domain.Common;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Sahanın telefonu (Dilim 36b). Google Haritalar'dan ya da tabeladan her biçimde kopyalanır ("(0216) 555 12 34", "+90 532…");
/// tek biçimde saklanır: başında 0 olan 11 hane ya da 444'lü 7 hane.
/// </summary>
public static class VenuePhones
{
    public static string? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        if (trimmed.Any(c => !char.IsAsciiDigit(c) && !" ()-./+".Contains(c, StringComparison.Ordinal)))
        {
            throw Invalid();
        }

        var digits = string.Concat(trimmed.Where(char.IsAsciiDigit));
        if (digits.Length == 7 && digits.StartsWith("444", StringComparison.Ordinal))
        {
            return digits;
        }

        // Ülke kodu ve baştaki 0 atılır; kalan 10 hane alan kodu (2xx–5xx, 8xx) ve numara.
        var national = digits.Length switch
        {
            // "+49 30 123456" de 10 hane: artıyla başlayan numara Türkiye'nin kodunu taşımalı.
            not 12 when trimmed[0] == '+' => throw Invalid(),
            14 when digits.StartsWith("0090", StringComparison.Ordinal) => digits[4..],
            12 when digits.StartsWith("90", StringComparison.Ordinal) => digits[2..],
            11 when digits[0] == '0' => digits[1..],
            10 => digits,
            _ => throw Invalid(),
        };
        return national[0] is >= '2' and <= '5' or '8' ? "0" + national : throw Invalid();
    }

    private static DomainException Invalid() =>
        DomainException.Validation("venue.invalid_phone", "The phone number must be a Turkish number.");
}
