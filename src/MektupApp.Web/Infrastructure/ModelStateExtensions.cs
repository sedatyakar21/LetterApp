using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MektupApp.Web.Infrastructure;

public static class ModelStateExtensions
{
    /// <summary>
    /// Adı verilen öneklerden biriyle başlayan alanların "zorunlu" hatalarını kaldırır; diğer hatalar (uzunluk, biçim) kalır.
    /// Durum doğrudan atanır: hatalı işaretlenmiş alanda <see cref="ModelStateDictionary.MarkFieldValid"/> istisna fırlatır.
    /// </summary>
    public static void IgnoreRequiredErrors(this ModelStateDictionary modelState, IReadOnlyCollection<string> prefixes)
    {
        foreach (var (_, entry) in modelState.Where(e => prefixes.Any(p => e.Key.StartsWith(p, StringComparison.Ordinal))).ToList())
        {
            var required = entry.Errors.Where(e => e.ErrorMessage.Contains("zorunlu", StringComparison.OrdinalIgnoreCase)).ToList();
            if (required.Count == 0) continue;
            foreach (var error in required) entry.Errors.Remove(error);
            if (entry.Errors.Count == 0) entry.ValidationState = ModelValidationState.Valid;
        }
    }
}
