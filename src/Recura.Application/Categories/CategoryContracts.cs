using FluentValidation;

namespace Recura.Application.Categories;

public sealed record CategoryRequest(
    string Name,
    string ColorHex,
    string? Icon = null,
    decimal? MonthlyBudgetLimit = null);

public sealed record CategoryResponse(
    Guid Id,
    string Name,
    string ColorHex,
    string? Icon,
    DateTimeOffset UpdatedAt,
    decimal? MonthlyBudgetLimit = null);

public sealed class CategoryRequestValidator : AbstractValidator<CategoryRequest>
{
    public CategoryRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.ColorHex)
            .NotEmpty()
            .Matches("^#[0-9A-Fa-f]{6}$")
            .WithMessage("ColorHex must be a valid 6-digit hex color code (for example, #00D2FF).");

        RuleFor(x => x.Icon)
            .MaximumLength(50)
            .When(x => x.Icon is not null);

        RuleFor(x => x.MonthlyBudgetLimit)
            .GreaterThan(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true)
            .When(x => x.MonthlyBudgetLimit.HasValue);
    }
}
