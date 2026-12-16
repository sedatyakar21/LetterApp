import 'package:flutter/material.dart';

import '../../state/session.dart';
import '../../ui/common.dart';
import '../../ui/theme.dart';
import 'forgot_password_screen.dart';
import 'register_screen.dart';
import '../site_menu.dart';

class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key});

  @override
  State<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends State<LoginScreen> {
  final _form = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _password = TextEditingController();
  bool _busy = false;
  bool _obscure = true;
  String? _error;

  @override
  void initState() {
    super.initState();
    _error = AppScope.read(context).message;
  }

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await AppScope.read(context).login(_email.text.trim(), _password.text);
    } catch (e) {
      if (mounted) setState(() => _error = errorText(e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// E-posta ("@" içerir) ya da Türkiye cep numarası (0 / +90 öneki olabilir, 5 ile başlayan 10 hane).
  static bool _validLogin(String v) {
    final t = v.trim();
    if (t.contains('@')) return t.length > 3;
    var d = t.replaceAll(RegExp(r'\D'), '');
    if (d.startsWith('90')) d = d.substring(2);
    if (d.startsWith('0')) d = d.substring(1);
    return d.length == 10 && d.startsWith('5');
  }

  /// Şifremi unuttum ekranı; SMS koduyla şifre değişince girilen e-posta giriş formuna geri gelir.
  Future<void> _forgotPassword() async {
    final email = await Navigator.of(context).push<String>(
        MaterialPageRoute(builder: (_) => ForgotPasswordScreen(
            initialEmail: _email.text.contains('@') ? _email.text.trim() : '')));
    if (!mounted || email == null || email.isEmpty) return;
    setState(() {
      _email.text = email;
      _password.clear();
      _error = null;
    });
  }

  @override
  Widget build(BuildContext context) {
    // Web sitesindeki giriş sayfası: logolu üst çubuk, Lora başlık, etiketleri üstte duran alanlarla beyaz kart.
    final link = TextStyle(color: Brand.navy, decoration: TextDecoration.underline, decorationColor: Brand.navy.withValues(alpha: 0.35));
    return Scaffold(
      appBar: SiteAppBar.brand(actions: const [SiteMenuButton()]),
      body: Align(
        alignment: Alignment.topCenter,
        child: SingleChildScrollView(
          padding: const EdgeInsets.fromLTRB(16, 20, 16, 24),
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 460),
            child: Form(
              key: _form,
              child: AutofillGroup(
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  const PageHeading('Giriş Yap', subtitle: 'Sevdiklerinize kağıt kokan bir mektup gönderin.'),
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.fromLTRB(16, 18, 16, 18),
                      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                        if (_error != null) ...[
                          _ErrorBox(_error!),
                          const SizedBox(height: 16),
                        ],
                        const FieldLabel('E-posta veya cep telefonu'),
                        TextFormField(
                          controller: _email,
                          keyboardType: TextInputType.emailAddress,
                          autofillHints: const [AutofillHints.username, AutofillHints.email, AutofillHints.telephoneNumber],
                          textInputAction: TextInputAction.next,
                          decoration: const InputDecoration(hintText: 'ornek@mail.com ya da 05XX XXX XX XX'),
                          validator: (v) => _validLogin(v ?? '') ? null : 'Geçerli bir e-posta ya da cep telefonu girin.',
                        ),
                        const SizedBox(height: 16),
                        FieldLabel(
                          'Şifre',
                          trailing: GestureDetector(
                            onTap: _busy ? null : _forgotPassword,
                            child: Text('Şifremi unuttum', style: link.copyWith(fontSize: 14)),
                          ),
                        ),
                        TextFormField(
                          controller: _password,
                          obscureText: _obscure,
                          autofillHints: const [AutofillHints.password],
                          onFieldSubmitted: (_) => _submit(),
                          decoration: InputDecoration(
                            suffixIcon: IconButton(
                              tooltip: _obscure ? 'Şifreyi göster' : 'Şifreyi gizle',
                              icon: Icon(_obscure ? Icons.visibility_outlined : Icons.visibility_off_outlined),
                              onPressed: () => setState(() => _obscure = !_obscure),
                            ),
                          ),
                          validator: (v) => (v ?? '').isEmpty ? 'Şifre zorunludur.' : null,
                        ),
                        const SizedBox(height: 20),
                        FilledButton(
                          onPressed: _busy ? null : _submit,
                          child: _busy
                              ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
                              : const Text('Giriş Yap'),
                        ),
                      ]),
                    ),
                  ),
                  const SizedBox(height: 16),
                  // Yeni müşteriyi kayda yönlendiren belirgin kart (giriş kartının hemen altında).
                  Container(
                    padding: const EdgeInsets.fromLTRB(16, 16, 16, 16),
                    decoration: BoxDecoration(
                      color: Brand.burgundy.withValues(alpha: 0.06),
                      borderRadius: BorderRadius.circular(14),
                      border: Border.all(color: Brand.burgundy.withValues(alpha: 0.35), width: 1.5),
                    ),
                    child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                      Text('Hesabın yok mu?',
                          textAlign: TextAlign.center,
                          style: TextStyle(color: Brand.ink, fontSize: 17, fontWeight: FontWeight.w700)),
                      const SizedBox(height: 4),
                      Text('Ücretsiz üye ol, ilk mektubunu birkaç dakikada gönder.',
                          textAlign: TextAlign.center, style: TextStyle(color: Brand.muted, fontSize: 14)),
                      const SizedBox(height: 12),
                      OutlinedButton.icon(
                        style: OutlinedButton.styleFrom(
                          foregroundColor: Brand.burgundy,
                          side: BorderSide(color: Brand.burgundy, width: 1.5),
                          minimumSize: const Size.fromHeight(50),
                          textStyle: const TextStyle(fontSize: 16, fontWeight: FontWeight.w700),
                        ),
                        onPressed: _busy
                            ? null
                            : () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const RegisterScreen())),
                        icon: const Icon(Icons.person_add_alt_1_outlined),
                        label: const Text('Ücretsiz Kayıt Ol'),
                      ),
                    ]),
                  ),
                ]),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _ErrorBox extends StatelessWidget {
  const _ErrorBox(this.text);
  final String text;

  @override
  Widget build(BuildContext context) {
    final c = Theme.of(context).colorScheme.error;
    return Container(
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: c.withValues(alpha: 0.08),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: c.withValues(alpha: 0.3)),
      ),
      child: Row(children: [
        Icon(Icons.error_outline, color: c),
        const SizedBox(width: 10),
        Expanded(child: Text(text, style: TextStyle(color: c))),
      ]),
    );
  }
}
