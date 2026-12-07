using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Db.App.Entities;

/// <summary>
/// Сущность пользователя в базе данных (ASP.NET Identity).
/// </summary>
public class UserEntity : IdentityUser<Guid>, IBaseEntity
{
    public DateTimeOffset CreatedAt { get; set; }

    [JsonIgnore]
    public Guid? CreatedById { get; set; }

    [JsonIgnore]
    public DateTimeOffset? UpdatedAt { get; set; }

    [JsonIgnore]
    public Guid? UpdatedById { get; set; }

    [JsonIgnore]
    public DateTimeOffset? DeletedAt { get; set; }

    [JsonIgnore]
    public Guid? DeletedById { get; set; }
}
