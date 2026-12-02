using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace MektupApp.Web.Infrastructure;

/// <summary>
/// İşaretlenmesi zorunlu onay kutusu. Tarayıcıda da denetlenir (data-val-mustbechecked, validation-extra.js):
/// form gönderilmeden uyarı çıkar, yazılan alanlar (şifreler dahil) kaybolmaz.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class MustBeCheckedAttribute(string message) : ValidationAttribute(message), IClientModelValidator
{
    public override bool IsValid(object? value) => value is true;

    public void AddValidation(ClientModelValidationContext context)
    {
        context.Attributes.TryAdd("data-val", "true");
        context.Attributes["data-val-mustbechecked"] = FormatErrorMessage(context.ModelMetadata.GetDisplayName());
    }
}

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
