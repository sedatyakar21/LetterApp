import 'package:flutter/material.dart';

import '../../api/models.dart';
import '../../state/session.dart';
import '../../ui/common.dart';
import '../../ui/theme.dart';

/// Üyelikte e-posta onayı: e-postaya gelen 6 haneli kod girilince üyelik oluşur ve oturum açılır.
class ConfirmEmailScreen extends StatefulWidget {
  const ConfirmEmailScreen({super.key, required this.pending});
  final PendingRegistration pending;

  @override
  State<ConfirmEmailScreen> createState() => _ConfirmEmailScreenState();
}

class _ConfirmEmailScreenState extends State<ConfirmEmailScreen> {
  final _form = GlobalKey<FormState>();
  final _code = TextEditingController();
  late PendingRegistration _pending = widget.pending;
  bool _busy = false;

  @override
  void dispose() {
    _code.dispose();
    super.dispose();
  }

  Future<void> _run(Future<void> Function(Session session) action) async {
    setState(() => _busy = true);
    try {
      await action(AppScope.read(context));
    } catch (e) {
      if (mounted) showMessage(context, errorText(e), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _confirm() async {
    if (!_form.currentState!.validate()) return;
    await _run((session) async {
      await session.api.confirmRegistration(_pending.id, _code.text.trim());
      await session.afterRegister();
      if (mounted) Navigator.of(context).popUntil((r) => r.isFirst);
    });
  }

  Future<void> _resend() => _run((session) async {
        final p = await session.api.resendRegistrationCode(_pending.id);
        if (!mounted) return;
        setState(() {
          _pending = p;
          _code.clear();
        });
        showMessage(context, 'Yeni onay kodu e-postanıza gönderildi.');
      });

  @override
  Widget build(BuildContext context) {
    final t = _pending.expiresAt;
    return Scaffold(
      appBar: SiteAppBar(title: const Text('E-postanızı Onaylayın')),
      body: SafeArea(
        child: Form(
          key: _form,
          child: ListView(padding: const EdgeInsets.all(20), children: [
            Text('${_pending.email} adresine 6 haneli onay kodu gönderdik. '
                'Kod ${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}\'e kadar geçerli.'),
            const SizedBox(height: 16),
            TextFormField(
              controller: _code,
              keyboardType: TextInputType.number,
              autofillHints: const [AutofillHints.oneTimeCode],
              maxLength: 6,
              textAlign: TextAlign.center,
              style: const TextStyle(fontSize: 22, letterSpacing: 6, fontWeight: FontWeight.w700),
              decoration: const InputDecoration(labelText: 'Onay kodu', counterText: ''),
              validator: (v) => (v ?? '').replaceAll(RegExp(r'\D'), '').length != 6 ? '6 haneli kodu girin.' : null,
            ),
            const SizedBox(height: 16),
            FilledButton(
              onPressed: _busy ? null : _confirm,
              child: _busy
                  ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
                  : const Text('Onayla ve Üyeliği Tamamla'),
            ),
            TextButton(onPressed: _busy ? null : _resend, child: const Text('Kodu tekrar gönder')),
            TextButton(
                onPressed: _busy ? null : () => Navigator.of(context).pop(), child: const Text('E-posta yanlış mı? Forma dön')),
            const SizedBox(height: 8),
            Text('E-posta birkaç dakika içinde gelmezse spam klasörünü kontrol edin. Üyeliğiniz kodu girince oluşur.',
                style: TextStyle(color: Brand.muted, fontSize: 12)),
          ]),
        ),
      ),
    );
  }
}
