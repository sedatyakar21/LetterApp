using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Postcards;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MektupApp.Infrastructure.Persistence;

internal sealed class LetterConfiguration : IEntityTypeConfiguration<Letter>
{
    public void Configure(EntityTypeBuilder<Letter> b)
    {
        b.ToTable("Letters");
        b.HasKey(l => l.Id);
        b.Ignore(l => l.DomainEvents);

        b.Property(l => l.SenderName).HasMaxLength(100).IsRequired();
        b.Property(l => l.Content).HasMaxLength(Letter.MaxContentLength);
        b.Property(l => l.FormattedContent).HasMaxLength(LetterRichText.MaxFormattedLength);
        b.Ignore(l => l.ContentHtml);
        b.Property(l => l.Status).HasConversion<string>().HasMaxLength(20);
        // Seçilen koku: katalogdaki kimlik + anlık kopya ad (FK yok; koku silinse de sipariş bilgisi kalır).
        b.ComplexProperty(l => l.Scent, s =>
        {
            s.Property(x => x.ScentId).HasColumnName("ScentId");
            s.Property(x => x.Name).HasColumnName("ScentName").HasMaxLength(MektupApp.Domain.Scents.ScentOption.NameMax);
        });
        // Radyo istek parça: radyonun kimliği + anlık kopya ad (FK yok; radyo silinse de sipariş bilgisi kalır).
        b.ComplexProperty(l => l.SongRequest, s =>
        {
            s.Property(x => x.RadioId).HasColumnName("SongRadioId");
            s.Property(x => x.RadioName).HasColumnName("SongRadioName").HasMaxLength(MektupApp.Domain.Radio.RadioStation.NameMax);
            s.Property(x => x.ProgramName).HasColumnName("SongProgramName").HasMaxLength(MektupApp.Domain.Radio.RadioProgram.NameMax);
            s.Ignore(x => x.RadioText);
            s.Property(x => x.Song).HasColumnName("SongTitle").HasMaxLength(LetterSongRequest.SongMax);
            s.Property(x => x.Artist).HasColumnName("SongArtist").HasMaxLength(LetterSongRequest.ArtistMax);
            s.Property(x => x.Message).HasColumnName("SongMessage").HasMaxLength(LetterSongRequest.MessageMax);
            s.Property(x => x.AirAt).HasColumnName("SongAirAt");
            s.Property(x => x.ForwardAt).HasColumnName("SongForwardAt");
            s.Ignore(x => x.SongText);
        });
        b.Property(l => l.SongRequestStatus).HasConversion<string>().HasMaxLength(20);
        b.Property(l => l.SongRequestNote).HasMaxLength(Letter.SongRequestNoteMax);
        b.HasIndex(l => l.SongRequestStatus);
        b.Property(l => l.PaymentMethod).HasConversion<string>().HasMaxLength(20);
        b.Property(l => l.PaidAmount).HasPrecision(10, 2);
        b.Property(l => l.OrderNo).HasMaxLength(OrderNumber.MaxLength).IsUnicode(false).IsRequired();
        b.HasIndex(l => l.OrderNo).IsUnique();
        b.Property(l => l.TrackingCode).HasMaxLength(13);
        b.HasIndex(l => l.TrackingCode);
        b.HasIndex(l => l.PaidAt);
        b.Property(l => l.PointsUsed).HasPrecision(10, 2);
        b.Property(l => l.PointsDiscount).HasPrecision(10, 2);
        b.Property(l => l.CampaignDiscount).HasPrecision(10, 2);
        b.Property(l => l.CampaignTitle).HasMaxLength(120);
        b.HasIndex(l => new { l.CustomerId, l.CampaignId });

        b.Property(l => l.Carrier).HasMaxLength(20);
        b.Property(l => l.CarrierReference).HasMaxLength(100);
        b.Property(l => l.CarrierLastMovement).HasMaxLength(250);
        b.HasIndex(l => new { l.Status, l.Carrier, l.CarrierCheckedAt });
        b.Property(l => l.PointsToEarn).HasPrecision(10, 2);
        b.Property(l => l.ReferralPointsToEarn).HasPrecision(10, 2);
        b.HasIndex(l => l.ReferrerCustomerId);
        b.HasIndex(l => new { l.Status, l.UpdatedAt });
        b.HasIndex(l => new { l.CustomerId, l.IsDeleted });

        // Value object'ler ayrı tablo değil, Letters tablosunda kolon olarak saklanır.
        b.ComplexProperty(l => l.SenderAddress, a => a.MapAddress("Sender"));
        b.ComplexProperty(l => l.Recipient, r =>
        {
            r.Property(x => x.FullName).HasColumnName("RecipientName").HasMaxLength(100);
            r.Property(x => x.Type).HasColumnName("RecipientType").HasConversion<string>().HasMaxLength(20);
            r.Property(x => x.Detail).HasColumnName("RecipientDetail").HasMaxLength(200);
            r.Property(x => x.FatherName).HasColumnName("RecipientFatherName").HasMaxLength(Recipient.FatherNameMax);
            r.Property(x => x.Ward).HasColumnName("RecipientWard").HasMaxLength(Recipient.WardMax);
            r.Ignore(x => x.Note);
            r.ComplexProperty(x => x.Address, a => a.MapAddress("Recipient"));
        });
        b.ComplexProperty(l => l.Style, s =>
        {
            // Kağıt / zarf: Yönetim → Renkler'deki rengin kodu (başlangıç renklerinin kodları eski enum adlarıyla aynı).
            s.Property(x => x.Paper).HasColumnName("PaperColor").HasMaxLength(LetterColorOption.CodeMax).IsRequired();
            s.Property(x => x.Envelope).HasColumnName("EnvelopeColor").HasMaxLength(LetterColorOption.CodeMax).IsRequired();
            s.Property(x => x.Font).HasColumnName("Font").HasConversion<string>().HasMaxLength(20);
            s.Property(x => x.Ink).HasColumnName("InkColor").HasConversion<string>().HasMaxLength(20);
            s.Property(x => x.Size).HasColumnName("TextSize").HasConversion<string>().HasMaxLength(20);
        });
        // Seçilen kartpostallar: katalogdaki kimlik + anlık kopya (ad, kategori). Katalogdan silinse de sipariş bilgisi kalır (FK yok).
        // Sıra, eklenme sırasıdır (Id artan).
        b.OwnsMany(l => l.Postcards, p =>
        {
            p.ToTable("LetterPostcards");
            p.WithOwner().HasForeignKey("LetterId");
            p.Property<int>("Id").ValueGeneratedOnAdd();
            p.HasKey("Id");
            p.Property(x => x.DesignId).HasColumnName("PostcardId");
            p.HasIndex(x => x.DesignId);
            p.Property(x => x.Title).HasMaxLength(PostcardDesign.TitleMax).IsRequired();
            p.Property(x => x.Category).HasMaxLength(PostcardDesign.CategoryMax).IsRequired();
            p.Ignore(x => x.DisplayText);
        });
        b.Navigation(l => l.Postcards).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.HasMany(l => l.Photos).WithOne().HasForeignKey(p => p.LetterId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(l => l.Photos).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();

        b.HasMany(l => l.Documents).WithOne().HasForeignKey(d => d.LetterId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(l => l.Documents).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();

        b.HasMany(l => l.History).WithOne().HasForeignKey(h => h.LetterId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(l => l.History).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();

        b.HasMany(l => l.Invoices).WithOne().HasForeignKey(i => i.LetterId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(l => l.Invoices).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
    }
}

internal sealed class LetterColorOptionConfiguration : IEntityTypeConfiguration<LetterColorOption>
{
    public void Configure(EntityTypeBuilder<LetterColorOption> b)
    {
        b.ToTable("LetterColors");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.Ignore(c => c.DomainEvents);
        b.Ignore(c => c.IsBase);
        b.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(c => c.Code).HasMaxLength(LetterColorOption.CodeMax).IsRequired();
        b.Property(c => c.Name).HasMaxLength(LetterColorOption.NameMax).IsRequired();
        b.Property(c => c.Hex).HasMaxLength(7).IsRequired();
        b.HasIndex(c => new { c.Kind, c.Code }).IsUnique();

        // Başlangıç renkleri: kodları eski sabit listedeki adlar, böylece mevcut mektuplar aynen çözülür.
        var at = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc);
        object Seed(int n, LetterColorKind kind, string code, string name, string hex) => new
        {
            Id = new Guid($"c0104000-0000-0000-0000-{n:D12}"), Kind = kind, Code = code, Name = name, Hex = hex,
            SortOrder = n % 10, IsDeleted = false, CreatedAt = at, UpdatedAt = at
        };
        b.HasData(
            Seed(1, LetterColorKind.Paper, "White", "Beyaz", "#ffffff"),
            Seed(2, LetterColorKind.Paper, "Cream", "Krem", "#fbf3df"),
            Seed(3, LetterColorKind.Paper, "Pink", "Pembe", "#fde4ea"),
            Seed(4, LetterColorKind.Paper, "Blue", "Mavi", "#e3eefb"),
            Seed(5, LetterColorKind.Paper, "Green", "Yeşil", "#e5f4e3"),
            Seed(11, LetterColorKind.Envelope, "White", "Beyaz", "#ffffff"),
            Seed(12, LetterColorKind.Envelope, "Kraft", "Kraft", "#d2b48c"),
            Seed(13, LetterColorKind.Envelope, "Red", "Kırmızı", "#b8323f"),
            Seed(14, LetterColorKind.Envelope, "Navy", "Lacivert", "#1f2f55"),
            Seed(15, LetterColorKind.Envelope, "Pink", "Pembe", "#f4b6c6"));
    }
}

internal sealed class OrderConfirmationConfiguration : IEntityTypeConfiguration<OrderConfirmation>
{
    public void Configure(EntityTypeBuilder<OrderConfirmation> b)
    {
        b.ToTable("OrderConfirmations");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.Ignore(c => c.DomainEvents);
        b.Property(c => c.Text).HasMaxLength(OrderConfirmation.TextMax).IsRequired();
        b.Property(c => c.Audience).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(c => new { c.IsActive, c.SortOrder });
    }
}

internal sealed class ContactMessageConfiguration : IEntityTypeConfiguration<MektupApp.Domain.Support.ContactMessage>
{
    public void Configure(EntityTypeBuilder<MektupApp.Domain.Support.ContactMessage> b)
    {
        b.ToTable("ContactMessages");
        b.HasKey(m => m.Id);
        b.Property(m => m.Id).ValueGeneratedNever();
        b.Ignore(m => m.DomainEvents);
        b.Ignore(m => m.IsResolved);
        b.Property(m => m.Name).HasMaxLength(MektupApp.Domain.Support.ContactMessage.NameMax).IsRequired();
        b.Property(m => m.Email).HasMaxLength(MektupApp.Domain.Support.ContactMessage.EmailMax).IsRequired();
        b.Property(m => m.Phone).HasMaxLength(MektupApp.Domain.Support.ContactMessage.PhoneMax);
        b.Property(m => m.Topic).HasConversion<string>().HasMaxLength(20);
        b.Property(m => m.Body).HasMaxLength(MektupApp.Domain.Support.ContactMessage.BodyMax).IsRequired();
        b.Property(m => m.Note).HasMaxLength(MektupApp.Domain.Support.ContactMessage.NoteMax);
        b.HasIndex(m => new { m.ResolvedAt, m.CreatedAt });
    }
}

internal sealed class RadioStationConfiguration : IEntityTypeConfiguration<MektupApp.Domain.Radio.RadioStation>
{
    public void Configure(EntityTypeBuilder<MektupApp.Domain.Radio.RadioStation> b)
    {
        b.ToTable("RadioStations");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.Ignore(r => r.DomainEvents);
        b.Ignore(r => r.Slots);
        b.Ignore(r => r.Programs);
        b.Ignore(r => r.ForwardLead);
        b.Property(r => r.Name).HasMaxLength(MektupApp.Domain.Radio.RadioStation.NameMax).IsRequired();
        b.Property(r => r.WhatsAppPhone).HasMaxLength(10).IsUnicode(false).IsRequired();
        // Programlar JSON olarak (program adları Türkçe karakter içerebilir).
        b.Property(r => r.Schedule).HasMaxLength(MektupApp.Domain.Radio.RadioStation.ScheduleMax).IsRequired();
        b.HasIndex(r => r.Name).IsUnique();
        b.HasIndex(r => new { r.IsActive, r.SortOrder });
    }
}

internal sealed class ScentOptionConfiguration : IEntityTypeConfiguration<MektupApp.Domain.Scents.ScentOption>
{
    public void Configure(EntityTypeBuilder<MektupApp.Domain.Scents.ScentOption> b)
    {
        b.ToTable("Scents");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Ignore(s => s.DomainEvents);
        b.Property(s => s.Name).HasMaxLength(MektupApp.Domain.Scents.ScentOption.NameMax).IsRequired();
        b.HasIndex(s => s.Name).IsUnique();
        b.HasIndex(s => new { s.IsActive, s.SortOrder });
    }
}

internal sealed class AcquisitionChannelOptionConfiguration : IEntityTypeConfiguration<AcquisitionChannelOption>
{
    public void Configure(EntityTypeBuilder<AcquisitionChannelOption> b)
    {
        b.ToTable("AcquisitionChannels");
        b.HasKey(o => o.Id);
        b.Property(o => o.Id).ValueGeneratedNever();
        b.Ignore(o => o.DomainEvents);
        b.Ignore(o => o.IsFriend);
        b.Property(o => o.Key).HasMaxLength(AcquisitionChannelOption.KeyMax).IsUnicode(false).IsRequired();
        b.HasIndex(o => o.Key).IsUnique();
        b.Property(o => o.Name).HasMaxLength(AcquisitionChannelOption.NameMax).IsRequired();
        b.HasIndex(o => o.Name).IsUnique();
    }
}

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<MektupApp.Domain.Expenses.Expense>
{
    public void Configure(EntityTypeBuilder<MektupApp.Domain.Expenses.Expense> b)
    {
        b.ToTable("Expenses");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).ValueGeneratedNever();
        b.Ignore(e => e.DomainEvents);
        b.Ignore(e => e.NetAmount);
        b.Property(e => e.Description).HasMaxLength(MektupApp.Domain.Expenses.Expense.DescriptionMax).IsRequired();
        b.Property(e => e.Amount).HasPrecision(18, 2);
        b.Property(e => e.VatRate).HasPrecision(5, 4);
        b.Property(e => e.VatAmount).HasPrecision(18, 2);
        b.Property(e => e.Supplier).HasMaxLength(MektupApp.Domain.Expenses.Expense.SupplierMax);
        b.Property(e => e.DocumentNo).HasMaxLength(MektupApp.Domain.Expenses.Expense.DocumentNoMax);
        b.Property(e => e.PaymentMethod).HasConversion<string>().HasMaxLength(20);
        b.Property(e => e.Note).HasMaxLength(MektupApp.Domain.Expenses.Expense.NoteMax);
        b.Property(e => e.AttachmentKey).HasMaxLength(300);
        b.Property(e => e.AttachmentName).HasMaxLength(MektupApp.Domain.Expenses.Expense.AttachmentNameMax);
        b.Property(e => e.CreatedBy).HasMaxLength(MektupApp.Domain.Expenses.Expense.ByMax).IsRequired();
        b.Property(e => e.UpdatedBy).HasMaxLength(MektupApp.Domain.Expenses.Expense.ByMax);
        b.HasOne<MektupApp.Domain.Expenses.ExpenseCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(e => e.Date);
    }
}

internal sealed class ExpenseCategoryConfiguration : IEntityTypeConfiguration<MektupApp.Domain.Expenses.ExpenseCategory>
{
    /// <summary>Başlangıç kategorileri (sabit kimliklerle; yönetimden değiştirilebilir).</summary>
    private static readonly string[] Initial =
    [
        "Kâğıt ve baskı malzemesi", "Zarf", "Fotoğraf baskısı", "Koku", "PTT / kargo ücreti", "Kira",
        "Elektrik / su / internet", "Personel", "Reklam / pazarlama", "Yazılım / sunucu / SMS", "Ödeme komisyonu",
        "Muhasebe / vergi", "Diğer"
    ];

    public void Configure(EntityTypeBuilder<MektupApp.Domain.Expenses.ExpenseCategory> b)
    {
        b.ToTable("ExpenseCategories");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.Ignore(c => c.DomainEvents);
        b.Property(c => c.Name).HasMaxLength(MektupApp.Domain.Expenses.ExpenseCategory.NameMax).IsRequired();
        b.HasIndex(c => c.Name).IsUnique();
        var createdAt = new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc);
        b.HasData(Initial.Select((name, i) => new
        {
            Id = new Guid($"e8e05e00-0000-0000-0000-{i + 1:000000000000}"),
            Name = name,
            IsActive = true,
            CreatedAt = createdAt
        }));
    }
}

internal sealed class PostcardDesignConfiguration : IEntityTypeConfiguration<PostcardDesign>
{
    public void Configure(EntityTypeBuilder<PostcardDesign> b)
    {
        b.ToTable("Postcards");
        b.HasKey(p => p.Id);
        b.Ignore(p => p.DomainEvents);
        b.Property(p => p.Title).HasMaxLength(PostcardDesign.TitleMax).IsRequired();
        b.Property(p => p.Category).HasMaxLength(PostcardDesign.CategoryMax).IsRequired();
        b.Property(p => p.ImageKey).HasMaxLength(300).IsRequired();
        b.HasIndex(p => new { p.IsActive, p.SortOrder });
    }
}

internal sealed class LetterPhotoConfiguration : IEntityTypeConfiguration<LetterPhoto>
{
    public void Configure(EntityTypeBuilder<LetterPhoto> b)
    {
        b.ToTable("LetterPhotos");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.StorageKey).HasMaxLength(300).IsRequired();
        b.Property(p => p.OriginalFileName).HasMaxLength(255).IsRequired();
    }
}

internal sealed class LetterDocumentConfiguration : IEntityTypeConfiguration<LetterDocument>
{
    public void Configure(EntityTypeBuilder<LetterDocument> b)
    {
        b.ToTable("LetterDocuments");
        b.HasKey(d => d.Id);
        b.Property(d => d.Id).ValueGeneratedNever();
        b.Property(d => d.StorageKey).HasMaxLength(300).IsRequired();
        b.Property(d => d.OriginalFileName).HasMaxLength(255).IsRequired();
        b.Ignore(d => d.IsPdf);
    }
}

internal sealed class LetterInvoiceConfiguration : IEntityTypeConfiguration<LetterInvoice>
{
    public void Configure(EntityTypeBuilder<LetterInvoice> b)
    {
        b.ToTable("LetterInvoices");
        b.HasKey(i => i.Id);
        b.Property(i => i.Id).ValueGeneratedNever();
        b.Property(i => i.StorageKey).HasMaxLength(300).IsRequired();
        b.Property(i => i.OriginalFileName).HasMaxLength(255).IsRequired();
        b.Ignore(i => i.IsPdf);
        b.Ignore(i => i.Format);
    }
}

internal sealed class LetterStatusChangeConfiguration : IEntityTypeConfiguration<LetterStatusChange>
{
    public void Configure(EntityTypeBuilder<LetterStatusChange> b)
    {
        b.ToTable("LetterStatusHistory");
        b.HasKey(h => h.Id);
        b.Property(h => h.Id).ValueGeneratedNever();
        b.Property(h => h.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(h => h.Note).HasMaxLength(300);
    }
}

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.ToTable("Customers");
        b.HasKey(c => c.Id);
        b.Ignore(c => c.DomainEvents);
        b.Property(c => c.FullName).HasMaxLength(100).IsRequired();
        b.Property(c => c.Email).HasConversion(e => e.Value, v => new Email(v)).HasMaxLength(200).IsRequired();
        b.HasIndex(c => c.Email).IsUnique();
        b.Property(c => c.Phone).HasConversion(p => p.Value, v => new PhoneNumber(v)).HasMaxLength(10).IsRequired();
        // Silinen hesaplar aynı yer tutucu numarayı aldığından index yalnızca silinmemiş hesapları kapsar;
        // e-postası onaylanmamış üyeler de numarayı tutmaz.
        b.HasIndex(c => c.Phone).IsUnique().HasFilter("[DeletedAt] IS NULL AND [EmailConfirmedAt] IS NOT NULL");
        b.HasIndex(c => c.EmailConfirmedAt);
        b.Property(c => c.PasswordHash).HasMaxLength(500).IsRequired();
        b.Property(c => c.IsActive);
        b.HasIndex(c => c.CreatedAt);

        b.Property(c => c.AcquisitionChannel).HasMaxLength(AcquisitionChannelOption.KeyMax);
        b.Property(c => c.ReferralCode).HasMaxLength(ReferralCode.Length).IsRequired();
        b.HasIndex(c => c.ReferralCode).IsUnique();
        b.Property(c => c.AdminNote).HasMaxLength(Customer.AdminNoteMaxLength);
        b.Property(c => c.GoogleSubject).HasMaxLength(100);
        b.HasIndex(c => c.GoogleSubject).IsUnique().HasFilter("[GoogleSubject] IS NOT NULL");
        b.HasIndex(c => c.ReferredByCustomerId);
        // Davet eden üyeye referans (silinirse bağ korunmaz, kayıt kalır).
        b.HasOne<Customer>().WithMany().HasForeignKey(c => c.ReferredByCustomerId).OnDelete(DeleteBehavior.NoAction);
        // Daha önce silinmiş (adsız) hesabı: kampanya kullanımları onunla birlikte sayılır.
        b.HasIndex(c => c.PreviousCustomerId);
        b.HasOne<Customer>().WithMany().HasForeignKey(c => c.PreviousCustomerId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class DeletedAccountFingerprintConfiguration : IEntityTypeConfiguration<DeletedAccountFingerprint>
{
    public void Configure(EntityTypeBuilder<DeletedAccountFingerprint> b)
    {
        b.ToTable("DeletedAccountFingerprints");
        b.HasKey(f => f.Id);
        b.Property(f => f.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(f => f.Hash).HasMaxLength(DeletedAccountFingerprint.HashLength).IsUnicode(false).IsRequired();
        b.HasIndex(f => f.Hash);
        b.HasIndex(f => f.ExpiresAt);
        b.HasIndex(f => f.DeletedCustomerId);
    }
}

internal sealed class ContactChangeRequestConfiguration : IEntityTypeConfiguration<ContactChangeRequest>
{
    public void Configure(EntityTypeBuilder<ContactChangeRequest> b)
    {
        b.ToTable("ContactChangeRequests");
        b.HasKey(r => r.Id);
        b.Ignore(r => r.DomainEvents);
        b.Ignore(r => r.RemainingAttempts);
        b.Property(r => r.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(r => r.NewValue).HasMaxLength(200).IsRequired();
        b.Property(r => r.CodeHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        b.HasIndex(r => new { r.CustomerId, r.CreatedAt });
        b.HasOne<Customer>().WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PendingRegistrationConfiguration : IEntityTypeConfiguration<PendingRegistration>
{
    public void Configure(EntityTypeBuilder<PendingRegistration> b)
    {
        b.ToTable("PendingRegistrations");
        b.HasKey(r => r.Id);
        b.Ignore(r => r.DomainEvents);
        b.Ignore(r => r.RemainingAttempts);
        b.Property(r => r.FullName).HasMaxLength(100).IsRequired();
        b.Property(r => r.Email).HasMaxLength(200).IsRequired();
        b.Property(r => r.Phone).HasMaxLength(10).IsUnicode(false).IsRequired();
        b.Property(r => r.PasswordHash).HasMaxLength(500);
        b.Property(r => r.GoogleSubject).HasMaxLength(100);
        b.Property(r => r.Channel).HasMaxLength(AcquisitionChannelOption.KeyMax);
        b.Property(r => r.ReferralCode).HasMaxLength(20);
        b.Property(r => r.CodeHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        b.HasIndex(r => new { r.Email, r.CreatedAt });
        b.HasIndex(r => r.CreatedAt);
    }
}

internal sealed class PasswordResetRequestConfiguration: IEntityTypeConfiguration<PasswordResetRequest>
{
    public void Configure(EntityTypeBuilder<PasswordResetRequest> b)
    {
        b.ToTable("PasswordResetRequests");
        b.HasKey(r => r.Id);
        b.Ignore(r => r.DomainEvents);
        b.Ignore(r => r.RemainingAttempts);
        b.Property(r => r.Method).HasConversion<string>().HasMaxLength(10);
        b.Property(r => r.SecretHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        // Benzersiz değil: 6 haneli SMS kodlarının özeti zamanla tekrar edebilir (e-posta anahtarları 256 bit, çakışmaz).
        b.HasIndex(r => r.SecretHash);
        b.HasIndex(r => new { r.CustomerId, r.CreatedAt });
        b.HasOne<Customer>().WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PasswordResetSettingsConfiguration : IEntityTypeConfiguration<PasswordResetSettings>
{
    public void Configure(EntityTypeBuilder<PasswordResetSettings> b)
    {
        b.ToTable("PasswordResetSettings");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Ignore(s => s.DomainEvents);
        b.Ignore(s => s.AnyEnabled);
        b.Property(s => s.UpdatedBy).HasMaxLength(200);
    }
}

internal sealed class PricingSettingsConfiguration : IEntityTypeConfiguration<PricingSettings>
{
    public void Configure(EntityTypeBuilder<PricingSettings> b)
    {
        b.ToTable("PricingSettings");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Ignore(s => s.DomainEvents);
        b.Property(s => s.UpdatedBy).HasMaxLength(200);
        b.ComplexProperty(s => s.Prices, p =>
        {
            p.Property(x => x.BasePrice).HasColumnName("BasePrice").HasPrecision(10, 2);
            p.Property(x => x.ExtraPage).HasColumnName("ExtraPage").HasPrecision(10, 2);
            p.Property(x => x.Photo).HasColumnName("Photo").HasPrecision(10, 2);
            p.Property(x => x.Document).HasColumnName("Document").HasPrecision(10, 2);
            p.Property(x => x.Postcard).HasColumnName("Postcard").HasPrecision(10, 2);
            p.Property(x => x.ColoredPaper).HasColumnName("ColoredPaper").HasPrecision(10, 2);
            p.Property(x => x.ColoredEnvelope).HasColumnName("ColoredEnvelope").HasPrecision(10, 2);
            p.Property(x => x.Scent).HasColumnName("Scent").HasPrecision(10, 2);
            p.Property(x => x.MobilePaymentSurchargeRate).HasColumnName("MobilePaymentSurchargeRate").HasPrecision(5, 4);
            // Var olan kayıtta kart ödemesi açık başlar. Sentinel true: yeni kayıtta "false" da yazılır (varsayılana düşmez).
            p.Property(x => x.CardPaymentEnabled).HasColumnName("CardPaymentEnabled").HasDefaultValue(true).HasSentinel(true);
            p.Property(x => x.VatRate).HasColumnName("VatRate").HasPrecision(5, 4);
            p.Property(x => x.CalendarEnabled).HasColumnName("CalendarEnabled");
            p.Property(x => x.Calendar).HasColumnName("Calendar").HasPrecision(10, 2);
            p.Property(x => x.CalendarFreeMinExtras).HasColumnName("CalendarFreeMinExtras");
            p.Property(x => x.SongRequestEnabled).HasColumnName("SongRequestEnabled");
            p.Property(x => x.SongRequest).HasColumnName("SongRequest").HasPrecision(10, 2);
        });
        b.Property(s => s.CalendarTitle).HasMaxLength(PricingSettings.CalendarTitleMax);
        b.Property(s => s.CalendarDescription).HasMaxLength(PricingSettings.CalendarDescriptionMax);
        b.Property(s => s.CalendarPreviewKey).HasMaxLength(500);
        b.Property(s => s.CalendarPrintKey).HasMaxLength(500);
        b.Property(s => s.CalendarPrintFileName).HasMaxLength(PricingSettings.CalendarFileNameMax);
        b.Ignore(s => s.CalendarTitleText);
    }
}

internal sealed class WeightSettingsConfiguration : IEntityTypeConfiguration<WeightSettings>
{
    public void Configure(EntityTypeBuilder<WeightSettings> b)
    {
        b.ToTable("WeightSettings");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Ignore(s => s.DomainEvents);
        b.Property(s => s.UpdatedBy).HasMaxLength(200);
        b.ComplexProperty(s => s.Weights, w =>
        {
            w.Property(x => x.LetterSheet).HasColumnName("LetterSheetGrams").HasPrecision(8, 2);
            w.Property(x => x.Photo).HasColumnName("PhotoGrams").HasPrecision(8, 2);
            w.Property(x => x.Postcard).HasColumnName("PostcardGrams").HasPrecision(8, 2);
            w.Property(x => x.DocumentSheet).HasColumnName("DocumentSheetGrams").HasPrecision(8, 2);
            w.Property(x => x.Envelope).HasColumnName("EnvelopeGrams").HasPrecision(8, 2);
        });
    }
}

internal sealed class CarrierSettingsConfiguration : IEntityTypeConfiguration<CarrierSettings>
{
    public void Configure(EntityTypeBuilder<CarrierSettings> b)
    {
        b.ToTable("CarrierSettings");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Ignore(s => s.DomainEvents);
        b.Property(s => s.UpdatedBy).HasMaxLength(200);
    }
}

internal static class AddressMapping
{
    public static void MapAddress(this ComplexPropertyBuilder<PostalAddress> a, string prefix)
    {
        a.Property(x => x.Line).HasColumnName($"{prefix}AddressLine").HasMaxLength(250);
        a.Property(x => x.District).HasColumnName($"{prefix}District").HasMaxLength(60);
        a.Property(x => x.City).HasColumnName($"{prefix}City").HasMaxLength(60);
        a.Property(x => x.PostalCode).HasColumnName($"{prefix}PostalCode").HasMaxLength(5);
    }
}
