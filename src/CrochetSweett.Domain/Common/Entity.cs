namespace CrochetSweett.Domain.Common;

public abstract class Entity
{
    public int Id { get; protected set; }
}

/// <summary>Oluşturma/güncelleme zamanı Infrastructure'daki SaveChanges interceptor'ı tarafından doldurulur.</summary>
public interface IAuditable
{
    DateTimeOffset CreatedAt { get; set; }

    DateTimeOffset UpdatedAt { get; set; }
}
