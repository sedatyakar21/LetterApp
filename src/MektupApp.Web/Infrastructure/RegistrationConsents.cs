namespace MektupApp.Web.Infrastructure;

/// <summary>Kayıtta işaretlenmesi zorunlu üç kutu: üyelik sözleşmesi, KVKK aydınlatma metni, gizlilik ve çerez politikası.</summary>
public static class RegistrationConsents
{
    public const string TermsMessage = "Üyelik sözleşmesini onaylamalısınız.";
    public const string PrivacyNoticeMessage = "KVKK Aydınlatma Metni'ni okuduğunuzu onaylamalısınız.";
    public const string PrivacyPolicyMessage = "Gizlilik ve Çerez Politikası'nı okuduğunuzu onaylamalısınız.";

    /// <summary>İşaretlenmeyen kutuların (alan adı, mesaj) listesi; hepsi işaretliyse boş.</summary>
    public static IEnumerable<(string Field, string Message)> Missing(bool terms, bool privacyNotice, bool privacyPolicy)
    {
        if (!terms) yield return ("AcceptTerms", TermsMessage);
        if (!privacyNotice) yield return ("AcceptPrivacyNotice", PrivacyNoticeMessage);
        if (!privacyPolicy) yield return ("AcceptPrivacyPolicy", PrivacyPolicyMessage);
    }
}
