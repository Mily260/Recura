export type PaymentMethodType = 'Card' | 'BankAccount' | 'PayPal' | 'Other';
export type BillingIntervalUnit = 'Day' | 'Week' | 'Month' | 'Year';
export type SubscriptionStatus = 'Active' | 'Trial' | 'Paused' | 'Cancelled';

export interface Category {
  id: string;
  name: string;
  colorHex: string;
  icon: string | null;
  updatedAt: string;
  monthlyBudgetLimit?: number | null;
}

export interface CategoryRequest {
  name: string;
  colorHex: string;
  icon?: string | null;
  monthlyBudgetLimit?: number | null;
}

export interface PaymentMethod {
  id: string;
  name: string;
  type: PaymentMethodType;
  expiryMonth: number | null;
  expiryYear: number | null;
  updatedAt: string;
}

export interface PaymentMethodRequest {
  name: string;
  type: PaymentMethodType;
  expiryMonth?: number | null;
  expiryYear?: number | null;
}

export interface SubscriptionRequest {
  name: string;
  notes?: string | null;
  icon?: string | null;
  catalogSlug?: string | null;
  categoryId?: string | null;
  paymentMethodId?: string | null;
  status: SubscriptionStatus;
  amount: number;
  promoAmount?: number | null;
  promoEndsOn?: string | null;
  currency: string;
  intervalUnit: BillingIntervalUnit;
  intervalCount: number;
  billingAnchorDate: string;
  trialEndDate?: string | null;
  notifyDaysBefore: number;
  cancelUrl?: string | null;
  isUnderReview?: boolean;
  auditIntervalMonths?: number | null;
  contractEndDate?: string | null;
  noticePeriodDays?: number | null;
  autoRenewMonths?: number | null;
}

export interface Subscription {
  id: string;
  name: string;
  notes: string | null;
  icon: string | null;
  catalogSlug: string | null;
  categoryId: string | null;
  categoryName: string | null;
  categoryColorHex: string | null;
  paymentMethodId: string | null;
  paymentMethodName: string | null;
  status: SubscriptionStatus;
  amount: number;
  promoAmount?: number | null;
  promoEndsOn?: string | null;
  currency: string;
  intervalUnit: BillingIntervalUnit;
  intervalCount: number;
  billingAnchorDate: string;
  nextBillingDate: string;
  trialEndDate: string | null;
  notifyDaysBefore: number;
  cancelUrl: string | null;
  isUnderReview?: boolean;
  auditIntervalMonths?: number | null;
  lastAuditedAt?: string | null;
  nextAuditDate?: string | null;
  cancelledAt?: string | null;
  contractEndDate?: string | null;
  noticePeriodDays?: number | null;
  autoRenewMonths?: number | null;
  cancellationDeadline?: string | null;
  activeSharesCount?: number;
  ownerAmountOriginal?: number | null;
  createdAt: string;
  updatedAt: string;
}

export interface SubscriptionFilters {
  status?: SubscriptionStatus | '';
  categoryId?: string;
  underReview?: boolean;
  q?: string;
}

export interface CatalogPlan {
  name: string;
  price: number;
  intervalUnit: BillingIntervalUnit;
  intervalCount: number;
}

export interface CatalogService {
  slug: string;
  name: string;
  aliases: string[];
  category: string;
  icon: string;
  websiteUrl: string;
  cancelUrl: string;
  defaultCurrency: string;
  plans: CatalogPlan[];
}

export interface CategoryBreakdownItem {
  categoryId: string | null;
  categoryName: string;
  colorHex: string;
  monthlyAmount: number;
  yearlyAmount: number;
  percentage: number;
  subscriptionCount: number;
}

export interface UpcomingPaymentItem {
  subscriptionId: string;
  name: string;
  icon: string | null;
  status: SubscriptionStatus;
  dueDate: string;
  daysUntilDue: number;
  amountOriginal: number;
  currencyOriginal: string;
  amountBase: number | null;
  isTrialEnding: boolean;
}

export interface CategoryBudgetItem {
  categoryId: string;
  categoryName: string;
  colorHex: string;
  monthlyLimit: number | null;
  currentMonthlySpend: number;
  utilizationPercent: number | null;
  isWarning: boolean;
  isExceeded: boolean;
}

export interface BudgetSummaryResponse {
  baseCurrency: string;
  overallMonthlyLimit: number | null;
  overallMonthlySpend: number;
  overallUtilizationPercent: number | null;
  isOverallWarning: boolean;
  isOverallExceeded: boolean;
  categories: CategoryBudgetItem[];
}

export interface UpcomingContractDeadlineItem {
  subscriptionId: string;
  name: string;
  icon: string | null;
  contractEndDate: string;
  cancellationDeadline: string;
  daysUntilDeadline: number;
  noticePeriodDays: number;
  autoRenewMonths: number | null;
}

export interface DashboardResponse {
  baseCurrency: string;
  asOfDate: string;
  exchangeRateDate: string | null;
  missingCurrencies: string[];
  normalizedMonthlyTotal: number;
  normalizedYearlyTotal: number;
  currentMonthSpent: number;
  currentMonthRemaining: number;
  activeSubscriptionsCount: number;
  trialSubscriptionsCount: number;
  categoryBreakdown: CategoryBreakdownItem[];
  upcoming7Days: UpcomingPaymentItem[];
  upcoming30Days: UpcomingPaymentItem[];
  underReviewCount?: number;
  underReviewMonthlyTotal?: number;
  ownerNormalizedMonthlyTotal?: number;
  ownerNormalizedYearlyTotal?: number;
  hasSharedSubscriptions?: boolean;
  pendingSettlementsTotal?: number;
  pendingSettlementsCount?: number;
  budgetSummary?: BudgetSummaryResponse | null;
  upcomingContractDeadlines?: UpcomingContractDeadlineItem[];
}
