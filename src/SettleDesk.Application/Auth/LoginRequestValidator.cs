using FluentValidation;
using SettleDesk.Contracts.Auth;
using SettleDesk.Domain.Users;

namespace SettleDesk.Application.Auth;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(r => r.Email).NotEmpty().EmailAddress().MaximumLength(User.EmailMaxLength);
        RuleFor(r => r.Password).NotEmpty().MaximumLength(256);
    }
}
