namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// "Yukarı / Aşağı taşı" düğme çifti (Shared/_MoveButtons). Her düğme küçük bir POST formudur:
/// <c>direction</c> (Up/Down) ve <paramref name="Fields"/> içindeki gizli alanlar gönderilir; uçtaki düğme pasiftir.
/// </summary>
public sealed record MoveButtonsModel(
    string Action,
    int Id,
    bool CanMoveUp,
    bool CanMoveDown,
    IReadOnlyDictionary<string, string>? Fields = null,
    string? Controller = null);
