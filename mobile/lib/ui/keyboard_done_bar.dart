import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';

/// iOS klavyesinde "klavyeyi kapat" tuşu yoktur ve çok satırlı alanlarda (mektup, adres) Enter yeni satır açar;
/// klavye açıkken alttaki "Devam et" gibi butonlar klavyenin altında kalır. Klavye açıkken hemen üstünde
/// "Bitti" çubuğu gösterilir. Ekranlar çubuğun üstüne kadar küçülsün diye alt boşluğa çubuğun yüksekliği eklenir.
class KeyboardDoneBar extends StatelessWidget {
  const KeyboardDoneBar({super.key, required this.child});

  final Widget child;
  static const double height = 44;

  @override
  Widget build(BuildContext context) {
    final mq = MediaQuery.of(context);
    final keyboard = mq.viewInsets.bottom;
    if (defaultTargetPlatform != TargetPlatform.iOS || keyboard <= 0) return child;
    final dark = Theme.of(context).brightness == Brightness.dark;
    return Stack(children: [
      MediaQuery(
        data: mq.copyWith(viewInsets: mq.viewInsets.copyWith(bottom: keyboard + height)),
        child: child,
      ),
      Positioned(
        left: 0,
        right: 0,
        bottom: keyboard,
        height: height,
        child: Material(
          color: dark ? const Color(0xFF2C2C2E) : const Color(0xFFF2F2F4),
          child: DecoratedBox(
            decoration: BoxDecoration(
                border: Border(top: BorderSide(color: dark ? const Color(0xFF3A3A3C) : const Color(0xFFD1D1D6)))),
            child: Align(
              alignment: Alignment.centerRight,
              child: TextButton.icon(
                onPressed: () => FocusManager.instance.primaryFocus?.unfocus(),
                icon: const Icon(Icons.keyboard_hide_outlined, size: 20),
                label: const Text('Bitti', style: TextStyle(fontWeight: FontWeight.w600, fontSize: 16)),
              ),
            ),
          ),
        ),
      ),
    ]);
  }
}
