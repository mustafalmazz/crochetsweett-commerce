using CrochetSweett.Application.Common;
using CrochetSweett.Application.Engagement;
using CrochetSweett.Domain.Engagement;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>Yorumlar: onay bekleyen / yayında / reddedilen sekmeleri; onay, ret, silme ve herkese açık satıcı cevabı.</summary>
public sealed class ReviewsController(IEngagementAdminService engagement) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(ReviewStatus status = ReviewStatus.Pending, CancellationToken cancellationToken = default) =>
        await ListAsync(status, cancellationToken);

    [HttpPost]
    public Task<IActionResult> Approve(int id, ReviewStatus tab, CancellationToken cancellationToken) =>
        RunAsync(tab, "Yorum onaylandı ve yayınlandı.", engagement.ApproveReviewAsync(id, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> Reject(int id, ReviewStatus tab, CancellationToken cancellationToken) =>
        RunAsync(tab, "Yorum reddedildi.", engagement.RejectReviewAsync(id, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> Delete(int id, ReviewStatus tab, CancellationToken cancellationToken) =>
        RunAsync(tab, "Yorum silindi.", engagement.DeleteReviewAsync(id, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> Reply(int id, ReviewStatus tab, string? reply, CancellationToken cancellationToken) =>
        RunAsync(
            tab,
            string.IsNullOrWhiteSpace(reply) ? "Cevap kaldırıldı." : "Cevap kaydedildi.",
            engagement.ReplyToReviewAsync(id, reply, cancellationToken),
            cancellationToken);

    private async Task<IActionResult> RunAsync(ReviewStatus tab, string successMessage, Task<OperationResult> operation, CancellationToken cancellationToken)
    {
        var result = await operation;
        if (!Apply(result))
        {
            return await ListAsync(tab, cancellationToken);
        }

        Flash(successMessage);
        return RedirectToAction(nameof(Index), new { status = tab });
    }

    private async Task<IActionResult> ListAsync(ReviewStatus status, CancellationToken cancellationToken) =>
        View("Index", new ReviewListPage(status, await engagement.ListReviewsAsync(status, cancellationToken), await engagement.CountsAsync(cancellationToken)));
}

public sealed record ReviewListPage(ReviewStatus Status, IReadOnlyList<ReviewAdminItem> Reviews, EngagementCounts Counts);
