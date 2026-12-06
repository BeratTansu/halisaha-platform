using FluentValidation;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Matches;

/// <summary>
/// Bir +1 (Dilim 17): var olanın <paramref name="Id"/>'si (yenide <c>null</c>), adı ve pozisyonu (ikisi de isteğe bağlı).
/// Ad sunucuda kısaltılır ("Eren Erkul" → "Eren E."); tamamı saklanmaz.
/// </summary>
public sealed record GuestInput(Guid? Id, string? Name, Position? Position)
{
    public GuestEntry ToEntry() => new(Id, Name, Position);

    // Ad kişi verisi (üçüncü kişinin): ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Id = {Id}, Name = {(Name is null ? "null" : "***")}, Position = {Position}");
        return true;
    }
}

/// <summary>Liste şekli: en fazla kapasite kadar, satır boş değil. Ad kuralı domain'in (<see cref="GuestNames"/>).</summary>
internal static class GuestRules
{
    public static void ForGuests<T>(this AbstractValidator<T> validator, System.Linq.Expressions.Expression<Func<T, IReadOnlyList<GuestInput?>?>> guests)
    {
        validator.RuleFor(guests!)
            .Must(list => list!.Count <= MatchRules.MaxCapacity)
            .WithMessage($"At most {MatchRules.MaxCapacity} guests.")
            .Must(list => list!.All(g => g is not null))
            .WithMessage("A guest entry cannot be empty.")
            .When(c => guests.Compile()(c) is not null);
    }
}
