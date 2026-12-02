// Ek tarayıcı doğrulamaları (jQuery Validation Unobtrusive).
// mustbechecked: işaretlenmesi zorunlu onay kutusu (sunucuda MustBeCheckedAttribute). Form gönderilmeden uyarı çıkar,
// böylece yazılan alanlar (şifreler dahil) kaybolmaz.
(function ($) {
    if (!$ || !$.validator || !$.validator.unobtrusive) return;
    $.validator.addMethod("mustbechecked", (value, element) => element.checked);
    $.validator.unobtrusive.adapters.addBool("mustbechecked");
})(window.jQuery);
