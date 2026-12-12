import 'package:flutter/material.dart';

import '../api/models.dart';
import '../state/session.dart';
import '../ui/common.dart';
import '../ui/theme.dart';
import 'site_menu.dart';

/// Gönderi takibi (giriş gerektirir): PTT takip numarasıyla üyenin kendi mektubunun durumu.
class TrackingScreen extends StatefulWidget {
  const TrackingScreen({super.key, this.standalone = false, this.initialCode});
  final bool standalone;

  /// Verilirse (ör. "yola çıktı" bildiriminden açıldığında) kod yazılı gelir ve hemen sorgulanır.
  final String? initialCode;

  @override
  State<TrackingScreen> createState() => _TrackingScreenState();
}

class _TrackingScreenState extends State<TrackingScreen> {
  final _code = TextEditingController();
  Tracking? _result;
  String? _error;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    final code = widget.initialCode?.trim();
    if (code != null && code.isNotEmpty) {
      _code.text = code;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _search();
      });
    }
  }

  @override
  void dispose() {
    _code.dispose();
    super.dispose();
  }

  Future<void> _search() async {
    FocusScope.of(context).unfocus();
    final code = _code.text.trim();
    if (code.isEmpty) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final r = await AppScope.read(context).api.track(code);
      setState(() => _result = r);
    } catch (e) {
      setState(() {
        _result = null;
        _error = errorText(e);
      });
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final r = _result;
    return Scaffold(
      // Giriş ekranından açıldığında geri okuyla, menüden açıldığında web'deki gibi logolu üst çubuk ve ☰ menü.
      appBar: widget.standalone ? SiteAppBar(title: const Text('Gönderi Takibi')) : SiteAppBar.brand(actions: const [SiteMenuButton()]),
      body: ListView(padding: const EdgeInsets.fromLTRB(16, 20, 16, 16), children: [
        // Web'deki takip sayfası: başlık, yanında "Sorgula" butonu olan tek satırlık alan.
        if (!widget.standalone) const PageHeading('Gönderi Takibi', padding: EdgeInsets.only(bottom: 14)),
        Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Expanded(
            child: TextField(
              controller: _code,
              textCapitalization: TextCapitalization.characters,
              textInputAction: TextInputAction.search,
              onSubmitted: (_) => _search(),
              decoration: const InputDecoration(hintText: 'Ör. RR123456789TR'),
            ),
          ),
          const SizedBox(width: 8),
          FilledButton(
            style: FilledButton.styleFrom(minimumSize: const Size(0, 50), padding: const EdgeInsets.symmetric(horizontal: 18)),
            onPressed: _busy ? null : _search,
            child: _busy
                ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
                : const Text('Sorgula'),
          ),
        ]),
        const SizedBox(height: 8),
        Text('Takip numarası mektup postaya verildiğinde SMS / e-posta ile gönderilir.',
            style: TextStyle(color: Brand.muted, fontSize: 13)),
        if (_error != null) ...[
          const SizedBox(height: 16),
          EmptyView(icon: Icons.search_off, title: 'Bulunamadı', message: _error),
        ],
        if (r != null) ...[
          const SizedBox(height: 16),
          SectionCard(
            title: r.trackingCode,
            trailing: StatusChip(status: r.status, label: r.statusLabel),
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              InfoRow('Alıcı', r.recipientInitials),
              InfoRow('Şehir', r.city),
              const SizedBox(height: 12),
              Timeline(items: [
                for (final h in r.history.reversed) (title: h.statusLabel, note: h.note, at: h.at, status: h.status),
              ]),
            ]),
          ),
        ],
      ]),
    );
  }
}
