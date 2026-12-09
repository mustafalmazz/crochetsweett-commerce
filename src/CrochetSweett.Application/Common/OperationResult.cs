namespace CrochetSweett.Application.Common;

/// <summary>
/// Admin işlemlerinin sonucu. Başarısızsa alan bazlı hatalar döner (alan adı → mesaj);
/// alan adı boş string ise form geneli hatadır. Controller bunları ModelState'e aktarır.
/// </summary>
public sealed class OperationResult
{
    private OperationResult(bool succeeded, int? id, IReadOnlyDictionary<string, string> errors)
    {
        Succeeded = succeeded;
        Id = id;
        Errors = errors;
    }

    public bool Succeeded { get; }

    /// <summary>Oluşturulan/güncellenen kaydın kimliği.</summary>
    public int? Id { get; }

    public IReadOnlyDictionary<string, string> Errors { get; }

    public bool IsNotFound => Errors.ContainsKey(NotFoundKey);

    public bool IsConcurrencyConflict => Errors.ContainsKey(ConcurrencyKey);

    public const string NotFoundKey = "$notfound";
    public const string ConcurrencyKey = "$concurrency";

    public static OperationResult Success(int id) => new(true, id, new Dictionary<string, string>());

    public static OperationResult Fail(string field, string message) =>
        new(false, null, new Dictionary<string, string> { [field] = message });

    public static OperationResult Fail(string message) => Fail(string.Empty, message);

    public static OperationResult NotFound() => Fail(NotFoundKey, "Kayıt bulunamadı.");

    public static OperationResult Conflict() =>
        Fail(ConcurrencyKey, "Bu kayıt siz düzenlerken başka bir yerde değiştirildi. Sayfayı yenileyip tekrar deneyin.");
}
