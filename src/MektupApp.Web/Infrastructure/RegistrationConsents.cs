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

/// <summary>
/// Kayıtta işaretlenmesi zorunlu iki kutu: üyelik sözleşmesi ve gizlilik ve çerez politikası.
/// KVKK Aydınlatma Metni için kutu yoktur: formun altında "Kayıt olarak … kabul ediyorum." bilgisi gösterilir
/// (<see cref="PrivacyNoticeText"/>); kayıt olan kişi bu bilgiyi görmüş sayılır.
/// </summary>
public static class RegistrationConsents
{
    public const string TermsMessage = "Üyelik sözleşmesini onaylamalısınız.";
    public const string PrivacyPolicyMessage = "Gizlilik ve Çerez Politikası'nı okuduğunuzu onaylamalısınız.";

    /// <summary>Kayıt formlarının altındaki bilgi (mobil uygulama da aynı metni göstermelidir).</summary>
    public const string PrivacyNoticeText = "Kayıt olarak KVKK Aydınlatma Metni'ni okuduğumu ve onayladığımı kabul ediyorum.";

    /// <summary>İşaretlenmeyen kutuların (alan adı, mesaj) listesi; hepsi işaretliyse boş.</summary>
    public static IEnumerable<(string Field, string Message)> Missing(bool terms, bool privacyPolicy)
    {
        if (!terms) yield return ("AcceptTerms", TermsMessage);
        if (!privacyPolicy) yield return ("AcceptPrivacyPolicy", PrivacyPolicyMessage);
    }
}
