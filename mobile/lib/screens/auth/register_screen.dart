import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../state/session.dart';
import '../../ui/common.dart';
import '../../ui/theme.dart';
import 'confirm_email_screen.dart';

class RegisterScreen extends StatefulWidget {
  const RegisterScreen({super.key});

  @override
  State<RegisterScreen> createState() => _RegisterScreenState();
}

class _RegisterScreenState extends State<RegisterScreen> {
  final _form = GlobalKey<FormState>();
  final _name = TextEditingController();
  final _email = TextEditingController();
  final _phone = TextEditingController();
  final _password = TextEditingController();
  final _password2 = TextEditingController();
  final _referral = TextEditingController();
  String? _channel;
  DateTime? _birthDate;
  bool _accept = false;
  bool _privacyPolicy = false;
  bool _busy = false;

  @override
  void dispose() {
    for (final c in [_name, _email, _phone, _password, _password2, _referral]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    final missing = !_accept
        ? 'Üyelik sözleşmesini onaylamalısınız.'
        : !_privacyPolicy
            ? 'Gizlilik ve Çerez Politikası\'nı okuduğunuzu onaylamalısınız.'
            : null;
    if (missing != null) {
      showMessage(context, missing, error: true);
      return;
    }
    setState(() => _busy = true);
    final session = AppScope.read(context);
    try {
      final pending = await session.api.register(
        fullName: _name.text.trim(),
        email: _email.text.trim(),
        phone: _phone.text.trim(),
        password: _password.text,
        channel: _channel,
        referralCode: _channel == 'Friend' ? _referral.text.trim() : null,
        birthDate: _birthDate,
        acceptTerms: _accept,
        acceptPrivacyPolicy: _privacyPolicy,
      );
      // Üyelik, e-postaya gelen kod girilince oluşur; geri dönülürse form dolu kalır.
      if (mounted) {
        Navigator.of(context).push(MaterialPageRoute(builder: (_) => ConfirmEmailScreen(pending: pending)));
      }
    } catch (e) {
      if (mounted) showMessage(context, errorText(e), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// Yönetim panelinden girilen yasal metin (sitede açılır).
  Widget _link(String text, String slug) => InkWell(
        onTap: () => launchUrl(Uri.parse('${AppScope.read(context).api.client.baseUrl}/sozlesme/$slug'),
            mode: LaunchMode.externalApplication),
        child: Text(text, style: TextStyle(color: Brand.burgundy, decoration: TextDecoration.underline)),
      );

  /// Bağlantılı cümle: metin bağlantıdan sonra aynı satırda akar (Wrap'teki gibi bütünüyle alt satıra inmez).
  Widget _sentence(String before, String linkText, String slug, String after, {TextStyle? style}) => Text.rich(
        TextSpan(style: style, children: [
          if (before.isNotEmpty) TextSpan(text: before),
          WidgetSpan(alignment: PlaceholderAlignment.baseline, baseline: TextBaseline.alphabetic, child: _link(linkText, slug)),
          TextSpan(text: after),
        ]),
      );

  Future<void> _pickBirthDate() async {
    FocusManager.instance.primaryFocus?.unfocus();
    final now = DateTime.now();
    final picked = await showDatePicker(
      context: context,
      initialDate: _birthDate ?? DateTime(now.year - 25, now.month, now.day),
      firstDate: DateTime(now.year - 110),
      lastDate: now,
      helpText: 'Doğum tarihiniz',
      initialEntryMode: DatePickerEntryMode.calendarOnly,
    );
    if (picked != null) setState(() => _birthDate = picked);
  }

  @override
  Widget build(BuildContext context) {
    final settings = AppScope.of(context).settings!;
    return Scaffold(
      appBar: SiteAppBar(title: const Text('Kayıt Ol')),
      body: SafeArea(
        child: Form(
          key: _form,
          child: ListView(padding: const EdgeInsets.all(20), children: [
            TextFormField(
              controller: _name,
              textCapitalization: TextCapitalization.words,
              autofillHints: const [AutofillHints.name],
              decoration: const InputDecoration(labelText: 'Ad Soyad'),
              validator: (v) => (v ?? '').trim().length < 3 ? 'Ad soyad zorunludur.' : null,
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _email,
              keyboardType: TextInputType.emailAddress,
              autofillHints: const [AutofillHints.email],
              decoration: const InputDecoration(labelText: 'E-posta', helperText: 'Bu adrese onay kodu gönderilir'),
              validator: (v) => (v ?? '').contains('@') ? null : 'Geçerli bir e-posta girin.',
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _phone,
              keyboardType: TextInputType.phone,
              autofillHints: const [AutofillHints.telephoneNumber],
              decoration: const InputDecoration(labelText: 'Cep telefonu', hintText: '05XX XXX XX XX'),
              validator: (v) => (v ?? '').replaceAll(RegExp(r'\D'), '').length < 10 ? 'Geçerli bir cep telefonu girin.' : null,
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _password,
              obscureText: true,
              autofillHints: const [AutofillHints.newPassword],
              decoration: InputDecoration(labelText: 'Şifre', helperText: 'En az ${settings.minPasswordLength} karakter'),
              validator: (v) =>
                  (v ?? '').length < settings.minPasswordLength ? 'Şifre en az ${settings.minPasswordLength} karakter olmalıdır.' : null,
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _password2,
              obscureText: true,
              decoration: const InputDecoration(labelText: 'Şifre (tekrar)'),
              validator: (v) => v != _password.text ? 'Şifreler eşleşmiyor.' : null,
            ),
            const SizedBox(height: 12),
            DropdownButtonFormField<String>(
              initialValue: _channel,
              decoration: const InputDecoration(labelText: 'Bizi nereden duydunuz?'),
              onTap: () => FocusManager.instance.primaryFocus?.unfocus(), // klavye kapanır, odak metin alanına dönmez
              items: [for (final o in settings.acquisitionChannels) DropdownMenuItem(value: o.value, child: Text(o.label))],
              onChanged: (v) => setState(() => _channel = v),
              validator: (v) => v == null ? 'Lütfen bir seçenek seçin.' : null,
            ),
            if (_channel == 'Friend') ...[
              const SizedBox(height: 12),
              TextFormField(
                controller: _referral,
                textCapitalization: TextCapitalization.characters,
                decoration: const InputDecoration(
                    labelText: 'Arkadaşınızın referans no\'su (isteğe bağlı)', hintText: 'Ör. AY482915'),
              ),
            ],
            const SizedBox(height: 12),
            InkWell(
              borderRadius: BorderRadius.circular(12),
              onTap: _pickBirthDate,
              child: InputDecorator(
                decoration: InputDecoration(
                  labelText: 'Doğum tarihi (isteğe bağlı)',
                  helperText: 'Doğum günü kampanyalarından yararlanmak için',
                  suffixIcon: _birthDate == null
                      ? const Icon(Icons.cake_outlined)
                      : IconButton(
                          tooltip: 'Temizle',
                          icon: const Icon(Icons.clear),
                          onPressed: () => setState(() => _birthDate = null)),
                ),
                child: Text(_birthDate == null ? 'Seçin' : dateText(_birthDate!),
                    style: TextStyle(color: _birthDate == null ? Brand.muted : Brand.ink)),
              ),
            ),
            const SizedBox(height: 8),
            CheckboxListTile(
              value: _accept,
              onChanged: (v) => setState(() => _accept = v ?? false),
              contentPadding: EdgeInsets.zero,
              controlAffinity: ListTileControlAffinity.leading,
              title: _sentence('', 'Üyelik sözleşmesini', 'uyelik-sozlesmesi', ' okudum, onaylıyorum.'),
            ),
            CheckboxListTile(
              value: _privacyPolicy,
              onChanged: (v) => setState(() => _privacyPolicy = v ?? false),
              contentPadding: EdgeInsets.zero,
              controlAffinity: ListTileControlAffinity.leading,
              title: _sentence('', 'Gizlilik ve Çerez Politikası', 'gizlilik-ve-cerez-politikasi', '\'nı okudum.'),
            ),
            // KVKK Aydınlatma Metni için onay kutusu yok: web'deki kayıt formundaki gibi bilgi verilir.
            const SizedBox(height: 4),
            DefaultTextStyle.merge(
              style: TextStyle(color: Brand.muted, fontSize: 13),
              child: _sentence('Kayıt olarak ', 'KVKK Aydınlatma Metni', 'kvkk-aydinlatma-metni',
                  '\'ni okuduğumu ve onayladığımı kabul ediyorum.'),
            ),
            const SizedBox(height: 16),
            FilledButton(
              onPressed: _busy ? null : _submit,
              child: _busy
                  ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
                  : const Text('Kayıt Ol'),
            ),
          ]),
        ),
      ),
    );
  }
}
