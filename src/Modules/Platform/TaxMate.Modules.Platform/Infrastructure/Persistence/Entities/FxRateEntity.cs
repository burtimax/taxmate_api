using Microsoft.EntityFrameworkCore;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;

/// <summary>
/// Курс валюты к рублю на календарную дату (USD/EUR).
/// </summary>
public class FxRateEntity : BaseEntity
{
    [Comment("Код валюты: USD, EUR.")]
    public string Currency { get; set; } = "";

    [Comment("Дата курса.")]
    public DateOnly RateDate { get; set; }

    [Comment("Курс за 1 единицу валюты в RUB.")]
    public decimal Rate { get; set; }

    [Comment("true — официальный день ЦБ; false — перенос с предыдущего торгового дня.")]
    public bool IsOfficial { get; set; }
}
