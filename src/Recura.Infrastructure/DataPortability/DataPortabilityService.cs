using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Recura.Application.Common;
using Recura.Application.DataPortability;
using Recura.Domain.Billing;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Persistence;

namespace Recura.Infrastructure.DataPortability;

public sealed class DataPortabilityService(
    RecuraDbContext dbContext,
    TimeProvider timeProvider)
{
    public async Task<(RecuraExportDocument Document, string FileName)?> ExportJsonAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        User? user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow().ToUniversalTime();
        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, user.Timezone);

        List<ExportCategory> categories = await dbContext.Categories
            .AsNoTracking()
            .Where(c => c.UserId == userId && c.DeletedAt == null)
            .OrderBy(c => c.Name)
            .Select(c => new ExportCategory(c.Id, c.Name, c.ColorHex, c.Icon, c.MonthlyBudgetLimit))
            .ToListAsync(cancellationToken);

        List<ExportPaymentMethod> paymentMethods = await dbContext.PaymentMethods
            .AsNoTracking()
            .Where(pm => pm.UserId == userId && pm.DeletedAt == null)
            .OrderBy(pm => pm.Name)
            .Select(pm => new ExportPaymentMethod(pm.Id, pm.Name, pm.Type, pm.ExpiryMonth, pm.ExpiryYear))
            .ToListAsync(cancellationToken);

        List<Subscription> activeSubscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.DeletedAt == null)
            .OrderBy(s => s.Name)
            .ToListAsync(cancellationToken);

        HashSet<Guid> activeSubscriptionIds = activeSubscriptions
            .Select(s => s.Id)
            .ToHashSet();

        List<ExportSubscription> subscriptions = activeSubscriptions
            .Select(s => new ExportSubscription(
                s.Id,
                s.CategoryId,
                s.PaymentMethodId,
                s.CatalogSlug,
                s.Name,
                s.Notes,
                s.Icon,
                s.Status,
                s.Amount,
                s.Currency,
                s.IntervalUnit,
                s.IntervalCount,
                s.BillingAnchorDate,
                BillingDateCalculator.GetNextBillingDate(
                    s.BillingAnchorDate,
                    s.IntervalUnit,
                    s.IntervalCount,
                    userToday),
                s.TrialEndDate,
                s.NotifyDaysBefore,
                s.CancelUrl,
                s.PromoAmount,
                s.PromoEndsOn,
                s.IsUnderReview,
                s.AuditIntervalMonths,
                s.LastAuditedAt?.ToUniversalTime(),
                s.NextAuditDate,
                s.CancelledAt?.ToUniversalTime(),
                s.ContractEndDate,
                s.NoticePeriodDays,
                s.AutoRenewMonths))
            .ToList();

        List<ExportSubscriptionShare> subscriptionShares = activeSubscriptionIds.Count == 0
            ? []
            : await dbContext.SubscriptionShares
                .AsNoTracking()
                .Where(sh => activeSubscriptionIds.Contains(sh.SubscriptionId))
                .OrderBy(sh => sh.CreatedAt)
                .Select(sh => new ExportSubscriptionShare(
                    sh.Id,
                    sh.SubscriptionId,
                    sh.ParticipantName,
                    sh.ParticipantEmail,
                    sh.SplitType,
                    sh.SplitValue,
                    sh.IsActive,
                    sh.CreatedAt.ToUniversalTime()))
                .ToListAsync(cancellationToken);

        List<ExportPaymentRecord> paymentRecords = activeSubscriptionIds.Count == 0
            ? []
            : await dbContext.PaymentRecords
                .AsNoTracking()
                .Where(pr => pr.UserId == userId && activeSubscriptionIds.Contains(pr.SubscriptionId))
                .OrderBy(pr => pr.BillingDate)
                .ThenBy(pr => pr.CreatedAt)
                .Select(pr => new ExportPaymentRecord(
                    pr.SubscriptionId,
                    pr.BillingDate,
                    pr.AmountOriginal,
                    pr.CurrencyOriginal,
                    pr.ExchangeRateUsed,
                    pr.AmountBase,
                    pr.CurrencyBase,
                    pr.CreatedAt.ToUniversalTime(),
                    pr.Id,
                    pr.IsManualOverride,
                    pr.IsManualEntry,
                    pr.IsRefunded,
                    pr.RefundedAmountBase,
                    pr.Notes))
                .ToListAsync(cancellationToken);

        HashSet<Guid> exportedPaymentIds = paymentRecords
            .Where(pr => pr.Id.HasValue)
            .Select(pr => pr.Id!.Value)
            .ToHashSet();

        List<ExportShareSettlement> shareSettlements = exportedPaymentIds.Count == 0
            ? []
            : await dbContext.ShareSettlements
                .AsNoTracking()
                .Where(st => st.UserId == userId && exportedPaymentIds.Contains(st.PaymentRecordId))
                .OrderBy(st => st.CreatedAt)
                .Select(st => new ExportShareSettlement(
                    st.PaymentRecordId,
                    st.SubscriptionShareId,
                    st.ParticipantName,
                    st.AmountOriginal,
                    st.CurrencyOriginal,
                    st.AmountBase,
                    st.CurrencyBase,
                    st.IsPaid,
                    st.PaidAt.HasValue ? st.PaidAt.Value.ToUniversalTime() : null,
                    st.CreatedAt.ToUniversalTime()))
                .ToListAsync(cancellationToken);

        ExportProfile profile = new(
            user.BaseCurrency,
            user.Timezone,
            user.Locale,
            user.NotifyTimeLocal,
            user.MonthlyBudgetLimit,
            user.MonthlySummaryEnabled,
            user.YearlySummaryEnabled);

        RecuraExportDocument document = new(
            RecuraExportDocumentValidator.CurrentVersion,
            utcNow,
            profile,
            categories,
            paymentMethods,
            subscriptions,
            paymentRecords,
            subscriptionShares,
            shareSettlements);

        string fileName = $"recura-backup-{userToday:yyyy-MM-dd}.json";
        return (document, fileName);
    }

    public async Task<(byte[] Bytes, string FileName)?> ExportCsvAsync(
        Guid userId,
        CsvDataset dataset,
        CancellationToken cancellationToken)
    {
        string? timezone = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Timezone)
            .FirstOrDefaultAsync(cancellationToken);

        if (timezone is null)
        {
            return null;
        }

        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, timezone);

        if (dataset == CsvDataset.Subscriptions)
        {
            List<Subscription> subscriptions = await dbContext.Subscriptions
                .AsNoTracking()
                .Include(s => s.Category)
                .Include(s => s.PaymentMethod)
                .Where(s => s.UserId == userId && s.DeletedAt == null)
                .OrderBy(s => s.NextBillingDate)
                .ThenBy(s => s.Name)
                .ToListAsync(cancellationToken);

            IEnumerable<SubscriptionCsvRow> rows = subscriptions.Select(s => new SubscriptionCsvRow(
                s.Name,
                s.Status,
                s.Amount,
                s.Currency,
                s.IntervalUnit,
                s.IntervalCount,
                s.BillingAnchorDate,
                BillingDateCalculator.GetNextBillingDate(
                    s.BillingAnchorDate,
                    s.IntervalUnit,
                    s.IntervalCount,
                    userToday),
                s.TrialEndDate,
                s.Category is { DeletedAt: null } ? s.Category.Name : null,
                s.PaymentMethod is { DeletedAt: null } ? s.PaymentMethod.Name : null,
                s.CancelUrl,
                s.Notes));

            string csv = CsvExportFormatter.FormatSubscriptions(rows);
            return (CsvExportFormatter.ToUtf8Bytes(csv), $"recura-subscriptions-{userToday:yyyy-MM-dd}.csv");
        }

        List<PaymentCsvRow> paymentRows = await dbContext.PaymentRecords
            .AsNoTracking()
            .Include(pr => pr.Subscription)
            .Where(pr => pr.UserId == userId)
            .OrderByDescending(pr => pr.BillingDate)
            .ThenByDescending(pr => pr.CreatedAt)
            .Select(pr => new PaymentCsvRow(
                pr.Subscription.Name,
                pr.BillingDate,
                pr.AmountOriginal,
                pr.CurrencyOriginal,
                pr.ExchangeRateUsed,
                pr.AmountBase,
                pr.CurrencyBase,
                pr.CreatedAt))
            .ToListAsync(cancellationToken);

        string paymentsCsv = CsvExportFormatter.FormatPayments(paymentRows);
        return (CsvExportFormatter.ToUtf8Bytes(paymentsCsv), $"recura-payments-{userToday:yyyy-MM-dd}.csv");
    }

    public async Task<ImportDataResponse?> ImportJsonAsync(
        Guid userId,
        ImportDataRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        User? user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow().ToUniversalTime();
        RecuraExportDocument data = request.Data;

        user.BaseCurrency = data.Profile.BaseCurrency.Trim().ToUpperInvariant();
        user.Timezone = data.Profile.Timezone.Trim();
        user.Locale = data.Profile.Locale.Trim().ToLowerInvariant();
        user.NotifyTimeLocal = data.Profile.NotifyTimeLocal;
        if (request.Mode == ImportMode.Replace || data.Profile.MonthlyBudgetLimit.HasValue)
        {
            user.MonthlyBudgetLimit = data.Profile.MonthlyBudgetLimit is decimal budgetLimit
                ? decimal.Round(budgetLimit, 2, MidpointRounding.AwayFromZero)
                : null;
        }

        if (data.Profile.MonthlySummaryEnabled is bool monthlySummary)
        {
            user.MonthlySummaryEnabled = monthlySummary;
        }

        if (data.Profile.YearlySummaryEnabled is bool yearlySummary)
        {
            user.YearlySummaryEnabled = yearlySummary;
        }

        user.UpdatedAt = utcNow;

        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, user.Timezone);

        Dictionary<string, Category> activeCategoriesByName = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, PaymentMethod> activePaymentMethodsByName = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<SubscriptionMergeKey, Subscription> activeSubscriptionsByKey = [];
        HashSet<(Guid SubscriptionId, DateOnly BillingDate)> existingPaymentKeys = [];

        bool isRelational = dbContext.Database.IsRelational();
        await using IDbContextTransaction? transaction =
            request.Mode == ImportMode.Replace && isRelational
                ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;

        if (request.Mode == ImportMode.Replace)
        {
            List<Subscription> existingSubs = await dbContext.Subscriptions
                .Where(s => s.UserId == userId && s.DeletedAt == null)
                .ToListAsync(cancellationToken);
            foreach (Subscription existingSub in existingSubs)
            {
                existingSub.DeletedAt = utcNow;
                existingSub.UpdatedAt = utcNow;
            }

            List<Category> existingCats = await dbContext.Categories
                .Where(c => c.UserId == userId && c.DeletedAt == null)
                .ToListAsync(cancellationToken);
            foreach (Category existingCat in existingCats)
            {
                existingCat.DeletedAt = utcNow;
                existingCat.UpdatedAt = utcNow;
            }

            List<PaymentMethod> existingPms = await dbContext.PaymentMethods
                .Where(pm => pm.UserId == userId && pm.DeletedAt == null)
                .ToListAsync(cancellationToken);
            foreach (PaymentMethod existingPm in existingPms)
            {
                existingPm.DeletedAt = utcNow;
                existingPm.UpdatedAt = utcNow;
            }

            if (isRelational)
            {
                await dbContext.PaymentRecords
                    .Where(pr => pr.UserId == userId)
                    .ExecuteDeleteAsync(cancellationToken);
            }
            else
            {
                List<ShareSettlement> existingSettlements = await dbContext.ShareSettlements
                    .Where(st => st.UserId == userId)
                    .ToListAsync(cancellationToken);
                dbContext.ShareSettlements.RemoveRange(existingSettlements);

                List<PaymentRecord> existingPayments = await dbContext.PaymentRecords
                    .Where(pr => pr.UserId == userId)
                    .ToListAsync(cancellationToken);
                dbContext.PaymentRecords.RemoveRange(existingPayments);
            }
        }
        else
        {
            List<Category> existingCats = await dbContext.Categories
                .AsNoTracking()
                .Where(c => c.UserId == userId && c.DeletedAt == null)
                .ToListAsync(cancellationToken);
            foreach (Category existingCat in existingCats)
            {
                activeCategoriesByName.TryAdd(existingCat.Name.Trim(), existingCat);
            }

            List<PaymentMethod> existingPms = await dbContext.PaymentMethods
                .AsNoTracking()
                .Where(pm => pm.UserId == userId && pm.DeletedAt == null)
                .ToListAsync(cancellationToken);
            foreach (PaymentMethod existingPm in existingPms)
            {
                activePaymentMethodsByName.TryAdd(existingPm.Name.Trim(), existingPm);
            }

            List<Subscription> existingActiveSubs = await dbContext.Subscriptions
                .AsNoTracking()
                .Where(s => s.UserId == userId && s.DeletedAt == null)
                .ToListAsync(cancellationToken);
            foreach (Subscription existingSub in existingActiveSubs)
            {
                activeSubscriptionsByKey.TryAdd(BuildSubscriptionMergeKey(
                    existingSub.Name,
                    existingSub.Currency,
                    existingSub.BillingAnchorDate,
                    existingSub.IntervalUnit,
                    existingSub.IntervalCount,
                    existingSub.Amount), existingSub);
            }

            List<(Guid SubscriptionId, DateOnly BillingDate)> existingPrKeys = await dbContext.PaymentRecords
                .AsNoTracking()
                .Where(pr => pr.UserId == userId)
                .Select(pr => new ValueTuple<Guid, DateOnly>(pr.SubscriptionId, pr.BillingDate))
                .ToListAsync(cancellationToken);
            existingPaymentKeys = [.. existingPrKeys];
        }

        Dictionary<Guid, Guid> categoryIdMap = [];
        int categoriesImported = 0;

        foreach (ExportCategory incomingCategory in data.Categories)
        {
            string trimmedName = incomingCategory.Name.Trim();
            Guid targetCategoryId;

            if (request.Mode == ImportMode.Merge &&
                activeCategoriesByName.TryGetValue(trimmedName, out Category? existingCategory))
            {
                targetCategoryId = existingCategory.Id;
            }
            else
            {
                Category newCategory = new()
                {
                    UserId = userId,
                    Name = trimmedName,
                    ColorHex = incomingCategory.ColorHex.Trim().ToUpperInvariant(),
                    Icon = NormalizeOptional(incomingCategory.Icon),
                    MonthlyBudgetLimit = incomingCategory.MonthlyBudgetLimit is decimal catLimit
                        ? decimal.Round(catLimit, 2, MidpointRounding.AwayFromZero)
                        : null,
                    UpdatedAt = utcNow,
                };
                dbContext.Categories.Add(newCategory);
                targetCategoryId = newCategory.Id;
                categoriesImported++;

                if (request.Mode == ImportMode.Merge)
                {
                    activeCategoriesByName.TryAdd(trimmedName, newCategory);
                }
            }

            if (incomingCategory.Id != Guid.Empty)
            {
                categoryIdMap.TryAdd(incomingCategory.Id, targetCategoryId);
            }
        }

        Dictionary<Guid, Guid> paymentMethodIdMap = [];
        int paymentMethodsImported = 0;

        foreach (ExportPaymentMethod incomingPm in data.PaymentMethods)
        {
            string trimmedName = incomingPm.Name.Trim();
            Guid targetPmId;

            if (request.Mode == ImportMode.Merge &&
                activePaymentMethodsByName.TryGetValue(trimmedName, out PaymentMethod? existingPm))
            {
                targetPmId = existingPm.Id;
            }
            else
            {
                PaymentMethod newPm = new()
                {
                    UserId = userId,
                    Name = trimmedName,
                    Type = incomingPm.Type,
                    ExpiryMonth = incomingPm.ExpiryMonth,
                    ExpiryYear = incomingPm.ExpiryYear,
                    UpdatedAt = utcNow,
                };
                dbContext.PaymentMethods.Add(newPm);
                targetPmId = newPm.Id;
                paymentMethodsImported++;

                if (request.Mode == ImportMode.Merge)
                {
                    activePaymentMethodsByName.TryAdd(trimmedName, newPm);
                }
            }

            if (incomingPm.Id != Guid.Empty)
            {
                paymentMethodIdMap.TryAdd(incomingPm.Id, targetPmId);
            }
        }

        Dictionary<Guid, Guid> subscriptionIdMap = [];
        HashSet<Guid> newlyImportedSubIds = [];
        int subscriptionsImported = 0;

        foreach (ExportSubscription incomingSub in data.Subscriptions)
        {
            decimal roundedAmount = decimal.Round(incomingSub.Amount, 2, MidpointRounding.AwayFromZero);
            SubscriptionMergeKey mergeKey = BuildSubscriptionMergeKey(
                incomingSub.Name,
                incomingSub.Currency,
                incomingSub.BillingAnchorDate,
                incomingSub.IntervalUnit,
                incomingSub.IntervalCount,
                roundedAmount);

            if (request.Mode == ImportMode.Merge &&
                activeSubscriptionsByKey.TryGetValue(mergeKey, out Subscription? existingSub))
            {
                if (incomingSub.Id != Guid.Empty)
                {
                    subscriptionIdMap.TryAdd(incomingSub.Id, existingSub.Id);
                }

                continue;
            }

            Guid? resolvedCategoryId = incomingSub.CategoryId.HasValue &&
                categoryIdMap.TryGetValue(incomingSub.CategoryId.Value, out Guid mappedCategoryId)
                ? mappedCategoryId
                : null;

            Guid? resolvedPaymentMethodId = incomingSub.PaymentMethodId.HasValue &&
                paymentMethodIdMap.TryGetValue(incomingSub.PaymentMethodId.Value, out Guid mappedPmId)
                ? mappedPmId
                : null;

            DateOnly nextBillingDate = BillingDateCalculator.GetNextBillingDate(
                incomingSub.BillingAnchorDate,
                incomingSub.IntervalUnit,
                incomingSub.IntervalCount,
                userToday);

            Subscription newSubscription = new()
            {
                UserId = userId,
                CategoryId = resolvedCategoryId,
                PaymentMethodId = resolvedPaymentMethodId,
                CatalogSlug = NormalizeOptional(incomingSub.CatalogSlug),
                Name = incomingSub.Name.Trim(),
                Notes = NormalizeOptional(incomingSub.Notes),
                Icon = NormalizeOptional(incomingSub.Icon),
                Status = incomingSub.Status,
                Amount = roundedAmount,
                PromoAmount = incomingSub.PromoAmount is decimal promo ? decimal.Round(promo, 2, MidpointRounding.AwayFromZero) : null,
                PromoEndsOn = incomingSub.PromoEndsOn,
                Currency = incomingSub.Currency.Trim().ToUpperInvariant(),
                IntervalUnit = incomingSub.IntervalUnit,
                IntervalCount = incomingSub.IntervalCount,
                BillingAnchorDate = incomingSub.BillingAnchorDate,
                NextBillingDate = nextBillingDate,
                TrialEndDate = incomingSub.TrialEndDate,
                NotifyDaysBefore = incomingSub.NotifyDaysBefore,
                CancelUrl = NormalizeOptional(incomingSub.CancelUrl),
                IsUnderReview = incomingSub.IsUnderReview,
                AuditIntervalMonths = incomingSub.AuditIntervalMonths,
                LastAuditedAt = incomingSub.LastAuditedAt?.ToUniversalTime(),
                NextAuditDate = incomingSub.NextAuditDate,
                CancelledAt = incomingSub.CancelledAt?.ToUniversalTime(),
                ContractEndDate = incomingSub.ContractEndDate,
                NoticePeriodDays = incomingSub.NoticePeriodDays,
                AutoRenewMonths = incomingSub.AutoRenewMonths,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            };

            dbContext.Subscriptions.Add(newSubscription);
            newlyImportedSubIds.Add(newSubscription.Id);
            subscriptionsImported++;

            if (request.Mode == ImportMode.Merge)
            {
                activeSubscriptionsByKey.TryAdd(mergeKey, newSubscription);
            }

            if (incomingSub.Id != Guid.Empty)
            {
                subscriptionIdMap.TryAdd(incomingSub.Id, newSubscription.Id);
            }
        }

        Dictionary<Guid, Guid> shareIdMap = [];
        if (data.SubscriptionShares is { Count: > 0 })
        {
            foreach (ExportSubscriptionShare incomingShare in data.SubscriptionShares)
            {
                if (!subscriptionIdMap.TryGetValue(incomingShare.SubscriptionId, out Guid targetSubId) ||
                    !newlyImportedSubIds.Contains(targetSubId))
                {
                    continue;
                }

                // Never restore LinkedUserId from backups to avoid cross-user linking/enumeration.
                SubscriptionShare newShare = new()
                {
                    SubscriptionId = targetSubId,
                    ParticipantName = incomingShare.ParticipantName.Trim(),
                    ParticipantEmail = NormalizeOptional(incomingShare.ParticipantEmail),
                    LinkedUserId = null,
                    SplitType = incomingShare.SplitType,
                    SplitValue = decimal.Round(incomingShare.SplitValue, 2, MidpointRounding.AwayFromZero),
                    IsActive = incomingShare.IsActive,
                    CreatedAt = incomingShare.CreatedAt.ToUniversalTime(),
                    UpdatedAt = utcNow,
                };
                dbContext.SubscriptionShares.Add(newShare);
                if (incomingShare.Id != Guid.Empty)
                {
                    shareIdMap.TryAdd(incomingShare.Id, newShare.Id);
                }
            }
        }

        HashSet<(Guid SubscriptionId, DateOnly BillingDate)> seenPaymentRecords = [.. existingPaymentKeys];
        Dictionary<Guid, Guid> paymentRecordIdMap = [];
        int paymentRecordsImported = 0;
        int paymentRecordsSkipped = 0;

        foreach (ExportPaymentRecord incomingPr in data.PaymentRecords)
        {
            if (!subscriptionIdMap.TryGetValue(incomingPr.SubscriptionId, out Guid targetSubscriptionId) ||
                !seenPaymentRecords.Add((targetSubscriptionId, incomingPr.BillingDate)))
            {
                paymentRecordsSkipped++;
                continue;
            }

            PaymentRecord newPaymentRecord = new()
            {
                SubscriptionId = targetSubscriptionId,
                UserId = userId,
                BillingDate = incomingPr.BillingDate,
                AmountOriginal = decimal.Round(incomingPr.AmountOriginal, 2, MidpointRounding.AwayFromZero),
                CurrencyOriginal = incomingPr.CurrencyOriginal.Trim().ToUpperInvariant(),
                ExchangeRateUsed = decimal.Round(incomingPr.ExchangeRateUsed, 6, MidpointRounding.AwayFromZero),
                AmountBase = decimal.Round(incomingPr.AmountBase, 2, MidpointRounding.AwayFromZero),
                CurrencyBase = incomingPr.CurrencyBase.Trim().ToUpperInvariant(),
                IsManualOverride = incomingPr.IsManualOverride,
                IsManualEntry = incomingPr.IsManualEntry,
                IsRefunded = incomingPr.IsRefunded,
                RefundedAmountBase = incomingPr.RefundedAmountBase is decimal refunded
                    ? decimal.Round(refunded, 2, MidpointRounding.AwayFromZero)
                    : null,
                Notes = NormalizeOptional(incomingPr.Notes),
                CreatedAt = incomingPr.CreatedAt.ToUniversalTime(),
                UpdatedAt = utcNow,
            };

            dbContext.PaymentRecords.Add(newPaymentRecord);
            paymentRecordsImported++;

            if (incomingPr.Id is Guid incomingPrId && incomingPrId != Guid.Empty)
            {
                paymentRecordIdMap.TryAdd(incomingPrId, newPaymentRecord.Id);
            }
        }

        if (data.ShareSettlements is { Count: > 0 })
        {
            foreach (ExportShareSettlement incomingSt in data.ShareSettlements)
            {
                if (!paymentRecordIdMap.TryGetValue(incomingSt.PaymentRecordId, out Guid targetPrId))
                {
                    continue;
                }

                Guid? targetShareId = incomingSt.SubscriptionShareId.HasValue &&
                    shareIdMap.TryGetValue(incomingSt.SubscriptionShareId.Value, out Guid mappedShareId)
                    ? mappedShareId
                    : null;

                dbContext.ShareSettlements.Add(new ShareSettlement
                {
                    PaymentRecordId = targetPrId,
                    SubscriptionShareId = targetShareId,
                    UserId = userId,
                    ParticipantName = incomingSt.ParticipantName.Trim(),
                    AmountOriginal = decimal.Round(incomingSt.AmountOriginal, 2, MidpointRounding.AwayFromZero),
                    CurrencyOriginal = incomingSt.CurrencyOriginal.Trim().ToUpperInvariant(),
                    AmountBase = decimal.Round(incomingSt.AmountBase, 2, MidpointRounding.AwayFromZero),
                    CurrencyBase = incomingSt.CurrencyBase.Trim().ToUpperInvariant(),
                    IsPaid = incomingSt.IsPaid,
                    PaidAt = incomingSt.PaidAt?.ToUniversalTime(),
                    CreatedAt = incomingSt.CreatedAt.ToUniversalTime(),
                    UpdatedAt = utcNow,
                });
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return new ImportDataResponse(
            request.Mode,
            categoriesImported,
            paymentMethodsImported,
            subscriptionsImported,
            paymentRecordsImported,
            paymentRecordsSkipped);
    }

    private static SubscriptionMergeKey BuildSubscriptionMergeKey(
        string name,
        string currency,
        DateOnly billingAnchorDate,
        BillingIntervalUnit intervalUnit,
        int intervalCount,
        decimal amount) =>
        new(
            name.Trim().ToUpperInvariant(),
            currency.Trim().ToUpperInvariant(),
            billingAnchorDate,
            intervalUnit,
            intervalCount,
            decimal.Round(amount, 2, MidpointRounding.AwayFromZero));

    private sealed record SubscriptionMergeKey(
        string NormalizedName,
        string NormalizedCurrency,
        DateOnly BillingAnchorDate,
        BillingIntervalUnit IntervalUnit,
        int IntervalCount,
        decimal Amount);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
