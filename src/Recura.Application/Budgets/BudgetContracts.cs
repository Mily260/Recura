using FluentValidation;

namespace Recura.Application.Budgets;

public sealed record CategoryBudgetItemResponse(
    Guid CategoryId,
    string CategoryName,
    string ColorHex,
    decimal? MonthlyLimit,
    decimal CurrentMonthlySpend,
    decimal? UtilizationPercent,
    bool IsWarning,
    bool IsExceeded);

public sealed record BudgetSummaryResponse(
    string BaseCurrency,
    decimal? OverallMonthlyLimit,
    decimal OverallMonthlySpend,
    decimal? OverallUtilizationPercent,
    bool IsOverallWarning,
    bool IsOverallExceeded,
    IReadOnlyList<CategoryBudgetItemResponse> Categories);

public sealed record CategoryBudgetLimitInput(
    Guid CategoryId,
    decimal? MonthlyBudgetLimit);

public sealed record UpdateBudgetsRequest(
    decimal? OverallMonthlyLimit,
    IReadOnlyList<CategoryBudgetLimitInput> CategoryLimits);

public sealed class UpdateBudgetsRequestValidator : AbstractValidator<UpdateBudgetsRequest>
{
    public UpdateBudgetsRequestValidator()
    {
        RuleFor(x => x.OverallMonthlyLimit)
            .GreaterThan(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true)
            .When(x => x.OverallMonthlyLimit.HasValue);

        RuleFor(x => x.CategoryLimits)
            .NotNull()
            .Must(list => list.Count <= 500)
            .WithMessage("At most 500 category budgets can be updated at once.");

        RuleForEach(x => x.CategoryLimits).ChildRules(item =>
        {
            item.RuleFor(c => c.CategoryId).NotEmpty();
            item.RuleFor(c => c.MonthlyBudgetLimit)
                .GreaterThan(0m)
                .PrecisionScale(12, 2, ignoreTrailingZeros: true)
                .When(c => c.MonthlyBudgetLimit.HasValue);
        });
    }
}
