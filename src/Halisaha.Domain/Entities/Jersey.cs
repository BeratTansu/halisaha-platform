using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Entities;

/// <summary>
/// Hazır avatar (Dilim 29): forma rengi ve sırt numarası. Fotoğraf yüklenmez: dosya deposu, içerik denetimi ve yüz verisi yok.
/// Renk ve numara birlikte vardır; profilde ya ikisi de dolu ya ikisi de boş.
/// </summary>
public sealed record Jersey
{
    public const int MinNumber = 1;
    public const int MaxNumber = 99;

    public JerseyColor Color { get; }

    public int Number { get; }

    public Jersey(JerseyColor color, int number)
    {
        if (!Enum.IsDefined(color))
        {
            throw DomainException.Validation("profile.invalid_jersey_color", "Jersey color must be one of the defined values.");
        }

        if (number is < MinNumber or > MaxNumber)
        {
            throw DomainException.Validation("profile.invalid_jersey_number", $"Jersey number must be between {MinNumber} and {MaxNumber}.");
        }

        (Color, Number) = (color, number);
    }
}
