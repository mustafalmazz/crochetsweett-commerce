namespace CrochetSweett.Domain.Common;

/// <summary>
/// Sitede satış yapılan para birimleri. Değerler veritabanında string (ISO 4217 kodu) olarak saklanır;
/// sayısal değerlere güvenme, sırayı değiştirmek veri bozmaz.
/// </summary>
public enum Currency
{
    TRY,
    USD,
    EUR,
}
