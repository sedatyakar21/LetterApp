import 'package:flutter/material.dart';

import '../../api/models.dart';

/// Ödemeye geçmeden önce sipariş onaylarını sorar (Yönetim → Sipariş Onayları: ortak + alıcı türüne özel maddeler).
/// Hepsi işaretlenince işaretlenen kimlikleri, vazgeçilirse null döner. Sorulacak madde yoksa hemen boş liste döner.
Future<List<String>?> askOrderConfirmations(BuildContext context, List<OrderConfirmationInfo> items) async {
  if (items.isEmpty) return const [];
  return showDialog<List<String>>(
    context: context,
    builder: (_) => _ConfirmationsDialog(items: items),
  );
}

class _ConfirmationsDialog extends StatefulWidget {
  const _ConfirmationsDialog({required this.items});
  final List<OrderConfirmationInfo> items;

  @override
  State<_ConfirmationsDialog> createState() => _ConfirmationsDialogState();
}

class _ConfirmationsDialogState extends State<_ConfirmationsDialog> {
  final _checked = <String>{};

  @override
  Widget build(BuildContext context) {
    final all = _checked.length == widget.items.length;
    return AlertDialog(
      title: const Text('Siparişinizi onaylayın'),
      contentPadding: const EdgeInsets.fromLTRB(12, 16, 12, 0),
      content: SingleChildScrollView(
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 12),
            child: Text('Ödemeye geçmeden önce lütfen aşağıdaki maddeleri okuyup işaretleyin.',
                style: Theme.of(context).textTheme.bodySmall),
          ),
          const SizedBox(height: 8),
          for (final c in widget.items)
            CheckboxListTile(
              value: _checked.contains(c.id),
              onChanged: (v) => setState(() => v == true ? _checked.add(c.id) : _checked.remove(c.id)),
              controlAffinity: ListTileControlAffinity.leading,
              contentPadding: EdgeInsets.zero,
              dense: true,
              title: Text(c.text, style: const TextStyle(fontSize: 13.5)),
            ),
          // Kolaylık: maddeleri birlikte işaretler / kaldırır (maddeler görünür kalır; baştan işaretli gelmez).
          const Divider(height: 8),
          CheckboxListTile(
            value: all,
            onChanged: (v) => setState(() {
              _checked.clear();
              if (v == true) _checked.addAll(widget.items.map((c) => c.id));
            }),
            controlAffinity: ListTileControlAffinity.leading,
            contentPadding: EdgeInsets.zero,
            dense: true,
            title: const Text('Tüm maddeleri okudum, hepsini işaretle',
                style: TextStyle(fontSize: 13.5, fontWeight: FontWeight.w600)),
          ),
        ]),
      ),
      actions: [
        TextButton(onPressed: () => Navigator.pop(context), child: const Text('Kontrol et')),
        FilledButton(
          onPressed: all ? () => Navigator.pop(context, widget.items.map((c) => c.id).toList()) : null,
          child: const Text('Onayla ve devam et'),
        ),
      ],
    );
  }
}
