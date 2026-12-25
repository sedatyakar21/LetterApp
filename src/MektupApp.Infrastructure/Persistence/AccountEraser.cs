using MektupApp.Application.Customers;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Notifications;
using MektupApp.Domain.Reviews;
using Microsoft.EntityFrameworkCore;

namespace MektupApp.Infrastructure.Persistence;

internal sealed class AccountEraser(AppDbContext db) : IAccountEraser
{
    public async Task<IReadOnlyList<Letter>> ListAllLettersAsync(Guid customerId, CancellationToken ct = default) =>
        await db.Letters.Where(l => l.CustomerId == customerId).AsSplitQuery().ToListAsync(ct);

    public async Task RemovePersonalRecordsAsync(Guid customerId, string email, CancellationToken ct = default)
    {
        db.RemoveRange(await db.Set<CustomerReview>().Where(r => r.CustomerId == customerId).ToListAsync(ct));
        db.RemoveRange(await db.Set<BlogComment>().Where(c => c.CustomerId == customerId).ToListAsync(ct));
        db.RemoveRange(await db.Set<ContactChangeRequest>().Where(r => r.CustomerId == customerId).ToListAsync(ct));
        db.RemoveRange(await db.Set<PasswordResetRequest>().Where(r => r.CustomerId == customerId).ToListAsync(ct));
        db.RemoveRange(await db.Set<PendingRegistration>().Where(r => r.Email == email).ToListAsync(ct));
        db.RemoveRange(await db.Set<PushDevice>().Where(d => d.CustomerId == customerId).ToListAsync(ct));
        // İletişim formundan gönderdiği mesajlar (üye olarak ya da aynı e-postayla).
        db.RemoveRange(await db.Set<MektupApp.Domain.Support.ContactMessage>()
            .Where(m => m.CustomerId == customerId || m.Email == email).ToListAsync(ct));
        // Yöneticiye giden "yeni üye" e-postası ve (eski) günlük onaysız üyelik raporu da üyenin iletişim bilgilerini içerir;
        // onaysız üyelik uyarısı üyeye bağlı olduğu için CustomerId ile silinir.
        db.RemoveRange(await db.Set<Notification>()
            .Where(n => n.CustomerId == customerId
                        || ((n.Type == NotificationType.AdminNewCustomer || n.Type == NotificationType.AdminUnconfirmedDaily) && n.Body.Contains(email)))
            .ToListAsync(ct));
    }
}
