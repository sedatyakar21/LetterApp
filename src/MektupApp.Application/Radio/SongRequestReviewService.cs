using MektupApp.Application.Abstractions;
using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Application.Radio;

/// <summary>
/// Yönetim → İstek Parçalar: ödemesi alınan istekler yönetici onayından geçer. Onaylanan istek iletim saatinde radyoya
/// gönderilir; reddedilen iletilmez (ücret iadesi yok, müşteri sipariş geçmişinde sebebi görür).
/// </summary>
public sealed class SongRequestReviewService(ISongRequestStore store, ILetterRepository letters, IUnitOfWork unitOfWork)
{
    public Task<IReadOnlyList<SongRequestRowDto>> ListAsync(SongRequestQueue queue, CancellationToken ct = default) =>
        store.ListForAdminAsync(queue, DateTime.UtcNow, ct);

    public Task<int> CountAwaitingApprovalAsync(CancellationToken ct = default) => store.CountAwaitingApprovalAsync(DateTime.UtcNow, ct);

    public async Task ApproveAsync(Guid letterId, string approvedBy, CancellationToken ct = default)
    {
        var letter = await LoadAsync(letterId, ct);
        letter.ApproveSongRequest(approvedBy, DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RejectAsync(Guid letterId, string reason, string rejectedBy, CancellationToken ct = default)
    {
        var letter = await LoadAsync(letterId, ct);
        letter.RejectSongRequest(reason, rejectedBy, DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<Letter> LoadAsync(Guid id, CancellationToken ct) =>
        await letters.GetAsync(id, ct) is { SongRequest: not null } l ? l : throw new AppException("İstek parça bulunamadı.");
}
