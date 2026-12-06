import 'package:flutter/material.dart';

import '../../state/session.dart';
import '../../ui/common.dart';
import '../../ui/theme.dart';
import '../tracking_screen.dart';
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

  /// Şifremi unuttum ekranı; SMS koduyla şifre değişince girilen e-posta giriş formuna geri gelir.
  Future<void> _forgotPassword() async {
    final email = await Navigator.of(context).push<String>(
        MaterialPageRoute(builder: (_) => ForgotPasswordScreen(initialEmail: _email.text.trim())));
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
                        const FieldLabel('E-posta'),
                        TextFormField(
                          controller: _email,
                          keyboardType: TextInputType.emailAddress,
                          autofillHints: const [AutofillHints.email],
                          textInputAction: TextInputAction.next,
                          validator: (v) => (v ?? '').contains('@') ? null : 'Geçerli bir e-posta girin.',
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
                        const SizedBox(height: 14),
                        Center(
                          child: Wrap(alignment: WrapAlignment.center, children: [
                            Text('Hesabın yok mu? ', style: TextStyle(color: Brand.ink)),
                            GestureDetector(
                              onTap: _busy
                                  ? null
                                  : () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const RegisterScreen())),
                              child: Text('Ücretsiz kayıt ol', style: link),
                            ),
                          ]),
                        ),
                      ]),
                    ),
                  ),
                  const SizedBox(height: 16),
                  OutlinedButton.icon(
                    onPressed: () => Navigator.of(context)
                        .push(MaterialPageRoute(builder: (_) => const TrackingScreen(standalone: true))),
                    icon: const Icon(Icons.local_shipping_outlined),
                    label: const Text('Gönderi Takibi'),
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
