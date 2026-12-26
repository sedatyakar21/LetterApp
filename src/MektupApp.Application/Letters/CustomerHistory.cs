using System.Globalization;
using System.Text.RegularExpressions;
using MektupApp.Domain.Letters;

namespace MektupApp.Application.Letters;

/// <summary>
/// Durum geçmişinin müşteriye gösterilen hali (web sipariş detayı, gönderi takibi, mobil uygulama).
/// Yönetim ekranları geçmişi olduğu gibi gösterir; kayıtlar değişmez, yalnızca gösterim süzülür:
/// <list type="bullet">
/// <item>Taşıyıcının iç işlemleri ("Torbaya Eklendi") gösterilmez.</item>
/// <item>Mektup teslim edildiyse taşıyıcının ayrıca gelen "Teslim Edildi" hareketi gösterilmez; tek teslim kaydı kalır.</item>
/// <item>Teslim alan kişinin adı baş harfleriyle gösterilir (ör. "E*** K***").</item>
/// </list>
/// </summary>
public static partial class CustomerHistory
{
    private static readonly CompareInfo Turkish = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;

    /// <summary>Müşteriye gösterilmeyen taşıyıcı hareketleri.</summary>
    private static readonly string[] HiddenMovements = ["Torbaya Eklendi"];

    public static IReadOnlyList<StatusChangeDto> ForCustomer(IEnumerable<StatusChangeDto> history)
    {
        var list = history.ToList();
        var delivered = list.Any(h => h.Status == LetterStatus.Delivered);
        return list
            .Where(h => h.Status != LetterStatus.Shipped || !IsHiddenMovement(h.Note, delivered))
            .Select(h => h with { Note = MaskReceiver(h.Note) })
            .ToList();
    }

    /// <summary>
    /// Müşteriye gösterilecek son taşıyıcı hareketi: son hareket gizliyse ondan önceki görünür hareket
    /// (süzülmüş geçmişteki en yeni taşıyıcı kaydı, "PTT: " öneki olmadan).
    /// </summary>
    public static (string? Text, DateTime? At) LastMovementForCustomer(
        string? lastMovement, DateTime? lastMovementAt, string? carrier, IReadOnlyList<StatusChangeDto> customerHistory)
    {
        if (lastMovement is null) return (null, null);
        if (!IsHiddenMovement(lastMovement, delivered: false)) return (MaskReceiver(lastMovement), lastMovementAt);
        var prefix = $"{carrier ?? "Posta"}: ";
        var previous = customerHistory.LastOrDefault(h => h.Status == LetterStatus.Shipped && h.Note.StartsWith(prefix, StringComparison.Ordinal));
        return previous is null ? (null, null) : (previous.Note[prefix.Length..], previous.At);
    }

    /// <summary>Gizli hareket mi; teslim edilmiş mektupta taşıyıcının "Teslim Edildi" hareketi de (teslim kaydıyla aynı).</summary>
    private static bool IsHiddenMovement(string note, bool delivered) =>
        HiddenMovements.Any(m => Contains(note, m)) || (delivered && Contains(note, "Teslim Edildi"));

    private static bool Contains(string text, string value) =>
        Turkish.IndexOf(text, value, CompareOptions.IgnoreCase) >= 0;

    /// <summary>"(teslim alan: ENIS KUVRAĞ)" → "(teslim alan: E*** K***)".</summary>
    public static string MaskReceiver(string note) =>
        ReceiverPattern().Replace(note, m => m.Groups[1].Value + Initials(m.Groups[2].Value));

    /// <summary>Her kelimenin ilk harfi ve "***" (uzunluk da sızmasın diye sabit).</summary>
    public static string Initials(string fullName) =>
        string.Join(" ", fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p[0] + "***"));

    [GeneratedRegex(@"(teslim alan:\s*)([^)]+?)(?=\s*\))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReceiverPattern();
}
