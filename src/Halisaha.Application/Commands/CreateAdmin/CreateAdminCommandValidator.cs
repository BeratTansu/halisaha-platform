using FluentValidation;
using Halisaha.Application.Commands.Register;

namespace Halisaha.Application.Commands.CreateAdmin;

/// <summary>
/// Register ile aynı e-posta kuralları (aynı sabitler); parola yalnızca "boş olamaz", politika Identity'de (C3).
/// </summary>
public sealed class CreateAdminCommandValidator : AbstractValidator<CreateAdminCommand>
{
    public CreateAdminCommandValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(c => c.Email)
            .NotEmpty()
            .MaximumLength(RegisterCommandValidator.MaxEmailLength)
            .EmailAddress();

        RuleFor(c => c.Password)
            .NotEmpty();
    }
}
