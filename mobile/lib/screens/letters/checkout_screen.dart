import 'package:flutter/material.dart';

import '../../state/session.dart';
import '../../ui/common.dart';
import '../../ui/theme.dart';
import 'order_confirmations.dart';
import 'payment_step.dart';

/// Mektup ekranından açılan ödeme (ör. havaleden vazgeçip başka yöntemle ödeme): Mektup Yaz'ın Kontrol → Ödeme
/// adımıyla aynı ekran ([PaymentStep]; yöntem seçimi, havale hesap bilgileri, kupon, puan ve gömülü kart formu).
/// Önce sipariş onayları sorulur; vazgeçilirse ekran kapanır. Sipariş oluşunca (ödeme veya havale) true döner.
class CheckoutScreen extends StatefulWidget {
  const CheckoutScreen({super.key, required this.letterId, required this.recipientType, this.alreadyConfirmed = false});
  final String letterId;

  /// Alıcı türü: ödemeden önce sorulacak sipariş onaylarını seçmek için.
  final String recipientType;

  /// Onaylar bu sipariş için zaten işaretlendi (havaleden vazgeçip başka yöntemle ödeme; mektup değişmedi):
  /// yeniden sorulmaz, sunucu kayıtlı onayı kullanır.
  final bool alreadyConfirmed;

  @override
  State<CheckoutScreen> createState() => _CheckoutScreenState();
}

class _CheckoutScreenState extends State<CheckoutScreen> {
  final _paymentKey = GlobalKey<PaymentStepState>();
  List<String>? _confirmations;
  late bool _ready = widget.alreadyConfirmed;

  @override
  void initState() {
    super.initState();
    if (!_ready) WidgetsBinding.instance.addPostFrameCallback((_) => _askConfirmations());
  }

  Future<void> _askConfirmations() async {
    final items = AppScope.read(context).settings!.confirmationsFor(widget.recipientType);
    final accepted = await askOrderConfirmations(context, items);
    if (!mounted) return;
    if (accepted == null) {
      Navigator.of(context).pop(false);
      return;
    }
    setState(() {
      _confirmations = accepted;
      _ready = true;
    });
  }

  /// Geri çıkarken açık ödeme denemesi kapatılır (sorulur; mektup yeniden düzenlenebilir olur).
  Future<void> _back() async {
    if (!(await _paymentKey.currentState?.leave() ?? true)) return;
    if (mounted) Navigator.of(context).pop(false);
  }

  Future<void> _finish({required String title, required String message,
      IconData icon = Icons.mark_email_read_outlined, String button = 'Harika'}) async {
    final session = AppScope.read(context);
    session.lettersChanged();
    session.refreshMe().catchError((_) {});
    await showDialog<void>(
      context: context,
      barrierDismissible: false,
      builder: (c) => AlertDialog(
        icon: Icon(icon, size: 48, color: Brand.success),
        title: Text(title),
        content: Text(message),
        actions: [FilledButton(onPressed: () => Navigator.pop(c), child: Text(button))],
      ),
    );
    if (mounted) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) {
    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) _back();
      },
      child: Scaffold(
        appBar: SiteAppBar(title: const Text('Ödeme')),
        body: SafeArea(
          child: !_ready
              ? const SizedBox.shrink()
              : ListView(
                  padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
                  keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
                  children: [
                    PaymentStep(
                      key: _paymentKey,
                      letterId: widget.letterId,
                      confirmations: _confirmations, // null: onaylar zaten kayıtlı
                      onPaid: (free) => _finish(
                        title: 'Siparişiniz alındı!',
                        message: free
                            ? 'Ödemeniz MektupPuan / kampanya indirimiyle tamamlandı. Mektubunuz ilk iş gününde basılıp postaya verilecek.'
                            : 'Ödemeniz alındı. Mektubunuz ilk iş gününde basılıp postaya verilecek.',
                      ),
                      onBankTransferOrdered: () => _finish(
                        title: 'Siparişiniz oluşturuldu',
                        message: 'Havale / EFT hesabımıza geçtiğinde ödemeniz onaylanır ve mektubunuz basıma alınır. '
                            'Hesap bilgileri ve açıklamaya yazacağınız sipariş numarası mektup ekranında.',
                        icon: Icons.account_balance_outlined,
                        button: 'Hesap bilgilerini göster',
                      ),
                    ),
                  ],
                ),
        ),
      ),
    );
  }
}
