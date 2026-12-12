namespace TaxMate.TaxKit.Models;

public enum OperationStatus
{
    Ok,
    NeedsManualExpense,
    Warning
}

public enum IncomeKind
{
    Fixing,
    DerivativeClose,
    Dividend,
    DividendTaxWithholding,
    Coupon,
    SecuritySale,
    SecurityPurchase,
    BrokerFee
}

/// <summary>
/// Ручная правка / новая операция. Старые ManualExpense JSON
/// (OperationId + PurchaseDate + ExpenseAmountFx) десериализуются сюда же.
/// </summary>
public sealed class ManualAdjustment
{
    public string OperationId { get; set; } = "";
    public bool IsNew { get; set; }

    public string? Kind { get; set; }
    public string? IncomeCode { get; set; }
    public string? Description { get; set; }
    public string? Currency { get; set; }
    public string? Note { get; set; }

    public DateOnly? IncomeDate { get; set; }
    public decimal? IncomeAmountFx { get; set; }
    public decimal? IncomeFxRateOverride { get; set; }

    /// <summary>Дата расхода (ранее PurchaseDate в ManualExpense).</summary>
    public DateOnly? ExpenseDate { get; set; }
    public decimal? ExpenseAmountFx { get; set; }
    public decimal? ExpenseFxRateOverride { get; set; }

    /// <summary>Alias для обратной совместимости JSON: PurchaseDate → ExpenseDate.</summary>
    public DateOnly? PurchaseDate
    {
        get => ExpenseDate;
        set => ExpenseDate ??= value;
    }

    /// <summary>Alias: FxRateOverride → ExpenseFxRateOverride.</summary>
    public decimal? FxRateOverride
    {
        get => ExpenseFxRateOverride;
        set => ExpenseFxRateOverride ??= value;
    }

    public DateOnly? CommissionDate { get; set; }
    public decimal? CommissionFx { get; set; }
    public decimal? CommissionFxRateOverride { get; set; }
}

/// <summary>Часть комиссии в валюте на конкретную дату курса ЦБ.</summary>
public sealed class CommissionFxLeg
{
    public decimal AmountFx { get; set; }
    public DateOnly Date { get; set; }
}

public sealed class TaxOperation
{
    public string Id { get; set; } = "";
    public IncomeKind Kind { get; set; }
    public string IncomeCode { get; set; } = "";
    public DateOnly IncomeDate { get; set; }
    public DateOnly? TaxWithheldDate { get; set; }
    public string Currency { get; set; } = "USD";
    public string CurrencyNumericCode { get; set; } = "840";
    public string Description { get; set; } = "";
    public string? TradeId { get; set; }
    /// <summary>Trade ID покупок (FIFO / ПФИ), чтобы найти расход в документе.</summary>
    public List<string> ExpenseTradeIds { get; set; } = [];
    public string? Isin { get; set; }
    public string? Ticker { get; set; }
    public string? Venue { get; set; }
    public decimal? Quantity { get; set; }

    public decimal IncomeAmountFx { get; set; }
    public decimal? ExpenseAmountFx { get; set; }
    public decimal? TaxWithheldFx { get; set; }
    public decimal? TaxRatePercent { get; set; }
    public decimal? CommissionFx { get; set; }

    /// <summary>
    /// Комиссии с разными датами курса (покупка FIFO vs продажа).
    /// Если пусто — CommissionFx конвертируется курсом IncomeDate.
    /// </summary>
    public List<CommissionFxLeg> CommissionLegs { get; set; } = [];

    public decimal? IncomeFxRate { get; set; }
    public decimal? ExpenseFxRate { get; set; }
    public DateOnly? ExpenseDate { get; set; }
    public DateOnly? CommissionDate { get; set; }
    public decimal? CommissionFxRate { get; set; }

    public decimal IncomeAmountRub { get; set; }
    public decimal ExpenseAmountRub { get; set; }
    public decimal CommissionAmountRub { get; set; }
    public decimal TaxWithheldRub { get; set; }
    public decimal FinancialResultRub { get; set; }

    public OperationStatus Status { get; set; } = OperationStatus.Ok;
    public string? StatusMessage { get; set; }
    public bool IncomeIsManual { get; set; }
    public bool ExpenseIsManual { get; set; }
    public bool CommissionIsManual { get; set; }
    public bool IsManualOperation { get; set; }
}

public sealed class TaxCodeSummary
{
    public string IncomeCode { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal IncomeRub { get; set; }
    public decimal ExpenseRub { get; set; }
    public decimal CommissionRub { get; set; }
    public decimal FinancialResultRub { get; set; }
    public decimal TaxWithheldRub { get; set; }
    public decimal TaxBaseRub { get; set; }
    public decimal CarryForwardLossRub { get; set; }
}

public sealed class DeclarationGroupSummary
{
    public string GroupCode { get; set; } = "";
    public string Title { get; set; } = "";
    public IReadOnlyList<string> IncomeCodes { get; set; } = [];
    public decimal IncomeRub { get; set; }
    public decimal ExpenseRub { get; set; }
    public decimal TaxBaseRub { get; set; }
    public decimal TaxWithheldRub { get; set; }
    public decimal Tax13Rub { get; set; }
    public decimal Tax15Rub { get; set; }
    public decimal TaxDueRub { get; set; }
}

public sealed class TaxCalculationResult
{
    public string ReportTypeId { get; set; } = "";
    public string? ClientName { get; set; }
    public string? Agreement { get; set; }
    public string? BrokerName { get; set; }
    public string? PeriodFrom { get; set; }
    public string? PeriodTo { get; set; }
    public int TaxYear { get; set; }
    public List<TaxOperation> Operations { get; set; } = [];
    public List<TaxCodeSummary> CodeSummaries { get; set; } = [];
    public List<DeclarationGroupSummary> DeclarationGroups { get; set; } = [];
    public List<OpenPositionCarry> OpenPositions { get; set; } = [];
    public List<LotConsumption> PriorLotConsumptions { get; set; } = [];
    public List<string> Issues { get; set; } = [];
    public int NeedsManualExpenseCount => Operations.Count(o => o.Status == OperationStatus.NeedsManualExpense);
}
