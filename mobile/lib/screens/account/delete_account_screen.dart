import 'package:flutter/material.dart';

import '../../api/models.dart';
import '../../state/session.dart';
import '../../ui/common.dart';
import '../../ui/theme.dart';

/// Hesabı kalıcı olarak silme: neyin silineceği / saklanacağı gösterilir, şifre (Google hesabında "SİL") ile onaylanır.
class DeleteAccountScreen extends StatefulWidget {
  const DeleteAccountScreen({super.key});

  @override
  State<DeleteAccountScreen> createState() => _DeleteAccountScreenState();
}

class _DeleteAccountScreenState extends State<DeleteAccountScreen> {
  final _form = GlobalKey<FormState>();
  final _confirm = TextEditingController();
  Future<AccountDeletionInfo>? _info;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _info = AppScope.read(context).api.accountDeletionInfo();
  }

  @override
  void dispose() {
    _confirm.dispose();
    super.dispose();
  }

  void _reload() {
    final f = AppScope.read(context).api.accountDeletionInfo();
    setState(() {
      _info = f;
    });
  }

  Future<void> _delete(AccountDeletionInfo info) async {
    if (!_form.currentState!.validate()) return;
    if (!await confirm(context,
        title: 'Hesabınız silinsin mi?', message: 'Hesabınız kalıcı olarak silinecek. Bu işlem geri alınamaz.', ok: 'Sil', danger: true)) {
      return;
    }
    if (!mounted) return;
    setState(() => _busy = true);
    final session = AppScope.read(context);
    final navigator = Navigator.of(context);
    try {
      await session.api.deleteAccount(
        password: info.hasPassword ? _confirm.text : null,
        confirmWord: info.hasPassword ? null : _confirm.text,
      );
      if (mounted) showMessage(context, 'Hesabınız silindi.');
      navigator.popUntil((r) => r.isFirst);
      await session.logout();
    } catch (e) {
      if (mounted) showMessage(context, errorText(e), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: SiteAppBar(title: const Text('Hesabımı Sil')),
      body: SafeArea(
        child: AsyncView<AccountDeletionInfo>(future: _info, onRetry: _reload, builder: (_, info) => _content(info)),
      ),
    );
  }

  Widget _content(AccountDeletionInfo info) {
    if (!info.canDelete) {
      return ListView(padding: const EdgeInsets.all(20), children: [
        SectionCard(
          title: info.isAdmin ? 'Yönetici hesabı silinemez' : 'Devam eden siparişiniz var',
          child: Text(info.isAdmin
              ? 'Önce yönetici yetkinizin kaldırılması gerekir.'
              : 'Sipariş no: ${info.activeOrders.join(', ')}\n\nSiparişiniz postaya verildikten sonra veya siparişi iptal ederek hesabınızı silebilirsiniz.'),
        ),
      ]);
    }
    final points = info.pointsBalance > 0 ? ' (${number(info.pointsBalance)} puan)' : '';
    return Form(
      key: _form,
      child: ListView(padding: const EdgeInsets.all(20), children: [
        SectionCard(
          title: 'Silinecekler',
          child: Text('• Adınız, e-postanız, telefonunuz, doğum tarihiniz ve Google bağlantınız\n'
              '• Taslaklarınız, mektup metinleriniz, fotoğraf ve belgeleriniz\n'
              '• Yorumlarınız ve bildirim geçmişiniz\n'
              '• MektupPuan bakiyeniz$points'),
        ),
        const SizedBox(height: 12),
        const SectionCard(
          title: 'Saklanacaklar',
          child: Text('Sipariş ve ödeme kayıtları (gönderen / alıcı adresi, tutar, takip kodu) yasal saklama süresi boyunca tutulur.'),
        ),
        const SizedBox(height: 16),
        Text('Bu işlem geri alınamaz.',
            style: TextStyle(color: Theme.of(context).colorScheme.error, fontWeight: FontWeight.w700)),
        const SizedBox(height: 10),
        TextFormField(
          controller: _confirm,
          obscureText: info.hasPassword,
          autofillHints: info.hasPassword ? const [AutofillHints.password] : null,
          decoration: InputDecoration(
              labelText: info.hasPassword ? 'Şifreniz' : 'Onaylamak için SİL yazın',
              helperStyle: TextStyle(color: Brand.muted)),
          validator: (v) => (v ?? '').trim().isEmpty ? (info.hasPassword ? 'Şifrenizi girin.' : 'SİL yazın.') : null,
        ),
        const SizedBox(height: 16),
        FilledButton(
          style: FilledButton.styleFrom(backgroundColor: Theme.of(context).colorScheme.error),
          onPressed: _busy ? null : () => _delete(info),
          child: _busy
              ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
              : const Text('Hesabımı Kalıcı Olarak Sil', textAlign: TextAlign.center),
        ),
      ]),
    );
  }
}
