using Recura.Domain.Subscriptions;

namespace Recura.Domain.Billing;

public sealed record ShareAllocation(
    Guid? ShareId,
    string ParticipantName,
    decimal AmountOriginal,
    decimal AmountBase);

public sealed record CostSplitBreakdown(
    decimal FullAmountOriginal,
    decimal OwnerAmountOriginal,
    decimal FullAmountBase,
    decimal OwnerAmountBase,
    IReadOnlyList<ShareAllocation> ParticipantShares);

public static class CostSplitCalculator
{
    public static CostSplitBreakdown Compute(
        decimal fullAmountOriginal,
        decimal fullAmountBase,
        IEnumerable<SubscriptionShare>? shares)
    {
        decimal roundedFullOrig = decimal.Round(Math.Max(0m, fullAmountOriginal), 2, MidpointRounding.AwayFromZero);
        decimal roundedFullBase = decimal.Round(Math.Max(0m, fullAmountBase), 2, MidpointRounding.AwayFromZero);

        if (shares is null)
        {
            return new CostSplitBreakdown(roundedFullOrig, roundedFullOrig, roundedFullBase, roundedFullBase, []);
        }

        List<SubscriptionShare> activeShares = [.. shares.Where(s => s.IsActive)];
        if (activeShares.Count == 0)
        {
            return new CostSplitBreakdown(roundedFullOrig, roundedFullOrig, roundedFullBase, roundedFullBase, []);
        }

        Dictionary<Guid, decimal> origById = new(activeShares.Count);
        decimal nonEqualTotalOrig = 0m;
        List<SubscriptionShare> equalShares = [];

        foreach (SubscriptionShare share in activeShares)
        {
            switch (share.SplitType)
            {
                case ShareSplitType.FixedAmount:
                    {
                        decimal val = decimal.Round(Math.Max(0m, share.SplitValue), 2, MidpointRounding.AwayFromZero);
                        origById[share.Id] = val;
                        nonEqualTotalOrig += val;
                        break;
                    }
                case ShareSplitType.Percentage:
                    {
                        decimal pct = Math.Clamp(share.SplitValue, 0m, 100m);
                        decimal val = decimal.Round(roundedFullOrig * pct / 100m, 2, MidpointRounding.AwayFromZero);
                        origById[share.Id] = val;
                        nonEqualTotalOrig += val;
                        break;
                    }
                case ShareSplitType.Equal:
                default:
                    equalShares.Add(share);
                    break;
            }
        }

        if (equalShares.Count > 0)
        {
            decimal remainingForEqual = Math.Max(0m, roundedFullOrig - nonEqualTotalOrig);
            int equalDivisor = equalShares.Count + 1; // owner + active equal participants
            decimal perEqual = decimal.Round(remainingForEqual / equalDivisor, 2, MidpointRounding.AwayFromZero);
            foreach (SubscriptionShare share in equalShares)
            {
                origById[share.Id] = perEqual;
            }
        }

        List<ShareAllocation> allocations = new(activeShares.Count);
        decimal runningOrig = 0m;
        decimal runningBase = 0m;

        foreach (SubscriptionShare share in activeShares)
        {
            decimal shareOrig = origById.GetValueOrDefault(share.Id);
            decimal clampedOrig = Math.Min(shareOrig, Math.Max(0m, roundedFullOrig - runningOrig));
            runningOrig += clampedOrig;

            decimal shareBase = roundedFullOrig > 0m
                ? decimal.Round(roundedFullBase * clampedOrig / roundedFullOrig, 2, MidpointRounding.AwayFromZero)
                : 0m;
            decimal clampedBase = Math.Min(shareBase, Math.Max(0m, roundedFullBase - runningBase));
            runningBase += clampedBase;

            allocations.Add(new ShareAllocation(share.Id, share.ParticipantName, clampedOrig, clampedBase));
        }

        decimal ownerOrig = Math.Max(0m, roundedFullOrig - runningOrig);
        decimal ownerBase = Math.Max(0m, roundedFullBase - runningBase);

        return new CostSplitBreakdown(roundedFullOrig, ownerOrig, roundedFullBase, ownerBase, allocations);
    }

    public static string? ValidateShares(
        decimal subscriptionAmount,
        IEnumerable<(ShareSplitType SplitType, decimal SplitValue, bool IsActive)> shares)
    {
        ArgumentNullException.ThrowIfNull(shares);

        decimal totalPct = 0m;
        decimal totalFixed = 0m;
        foreach ((ShareSplitType splitType, decimal splitValue, bool isActive) in shares)
        {
            if (!isActive)
            {
                continue;
            }

            if (splitType == ShareSplitType.Percentage)
            {
                if (splitValue <= 0m || splitValue > 100m)
                {
                    return "Percentage split must be greater than 0 and at most 100.";
                }

                totalPct += splitValue;
            }
            else if (splitType == ShareSplitType.FixedAmount)
            {
                if (splitValue <= 0m)
                {
                    return "Fixed split amount must be greater than 0.";
                }

                totalFixed += splitValue;
            }
        }

        if (totalPct > 100m)
        {
            return "Total percentage assigned to participants cannot exceed 100%.";
        }

        if (subscriptionAmount > 0m)
        {
            decimal pctAmount = decimal.Round(subscriptionAmount * totalPct / 100m, 2, MidpointRounding.AwayFromZero);
            if (totalFixed + pctAmount > subscriptionAmount)
            {
                return "Combined participant shares cannot exceed the subscription amount.";
            }
        }

        return null;
    }
}
